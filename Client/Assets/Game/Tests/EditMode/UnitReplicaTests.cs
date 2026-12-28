using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    // 받은 값으로만 움직이는 복제 유닛(#194): 이벤트의 순서와 조건, 스스로 상태를 바꾸지 않음, 진짜 유닛과의 왕복.
    public class UnitReplicaTests
    {
        private static readonly Vector3 Direction = Vector3.UnitX;

        private readonly List<string> log = new List<string>();

        [SetUp]
        public void SetUp()
        {
            log.Clear();
        }

        private static UnitSnapshot Alive(int health, float invincible = 0f, bool removed = false)
        {
            return new UnitSnapshot(health, 100, UnitLifeState.Alive, invincible, removed: removed);
        }

        private static UnitSnapshot Downed(Vector3 direction = default, bool removed = false)
        {
            return new UnitSnapshot(0, 100, UnitLifeState.Downed, 0f, direction, removed);
        }

        private Unit NewReplica(UnitSnapshot initial, Team team = Team.Player)
        {
            var unit = Unit.CreateReplica(TestDefinitions.InvinciblePlayer(), team, new Vector3(1f, 2f, 3f), initial);
            Listen(unit, log);
            return unit;
        }

        // 이벤트마다 그 순간 듣는 쪽이 보는 상태를 함께 적는다.
        private static void Listen(Unit unit, List<string> to)
        {
            string Now() => $"{unit.State} {unit.CurrentHealth} {unit.IsInvincible} {unit.DownedDirection} {unit.IsRemoved}";
            unit.Damaged += (_, damage) => to.Add($"Damaged {damage.Amount} {damage.Direction} {Now()}");
            unit.Downed += _ => to.Add("Downed " + Now());
            unit.Revived += _ => to.Add("Revived " + Now());
            unit.Removed += _ => to.Add("Removed " + Now());
        }

        private string[] EventNames()
        {
            var names = log.ConvertAll(entry => entry.Split(' ')[0]).ToArray();
            log.Clear();
            return names;
        }

        [Test]
        public void Create_TakesInitialStateSilently()
        {
            var alive = NewReplica(new UnitSnapshot(40, 250, UnitLifeState.Alive, 2f));
            Assert.That(alive.IsReplica, Is.True);
            Assert.That(alive.CurrentHealth, Is.EqualTo(40));
            Assert.That(alive.MaxHealth, Is.EqualTo(250), "최대 체력은 정의가 아니라 받은 값이다");
            Assert.That(alive.InvincibleRemaining, Is.EqualTo(2f));
            Assert.That(alive.Position, Is.EqualTo(new Vector3(1f, 2f, 3f)));

            var downed = NewReplica(Downed(Direction));
            Assert.That(downed.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(downed.DownedDirection, Is.EqualTo(Direction));
            Assert.That(log, Is.Empty);
        }

        [Test]
        public void Create_RejectsNullDefinitionAndEnvironment()
        {
            Assert.Throws<ArgumentNullException>(() => Unit.CreateReplica(null, Team.Player, Vector3.Zero, Alive(100)));
            Assert.Throws<ArgumentException>(() =>
                Unit.CreateReplica(TestDefinitions.Player(), Team.Environment, Vector3.Zero, Alive(100)));
        }

        [Test]
        public void Damage_RaisesDamagedOnlyWhenHealthDrops()
        {
            var unit = NewReplica(Alive(100));

            unit.ApplySnapshot(Alive(70));
            Assert.That(log, Has.Count.EqualTo(1));
            Assert.That(log[0], Does.StartWith("Damaged 30 "));
            log.Clear();

            unit.ApplySnapshot(Alive(70));
            Assert.That(log, Is.Empty, "같은 값은 알리지 않는다");
            unit.ApplySnapshot(Alive(90));
            Assert.That(log, Is.Empty, "늘어난 체력은 알리지 않는다");
            Assert.That(unit.CurrentHealth, Is.EqualTo(90));
        }

        [Test]
        public void Downed_RaisesDamagedThenDowned_WithFinalStateVisible()
        {
            var unit = NewReplica(Alive(20));
            unit.Position = new Vector3(9f, 0f, 0f);
            var effectEnded = false;
            unit.AddEffect(() => effectEnded = true);
            var endedAtDowned = false;
            unit.Downed += _ => endedAtDowned = effectEnded;

            unit.ApplySnapshot(Downed(Direction));

            Assert.That(log, Is.EqualTo(new[]
            {
                $"Damaged 20 {Direction} Downed 0 False {Direction} False", $"Downed Downed 0 False {Direction} False",
            }));
            Assert.That(unit.DownedPosition, Is.EqualTo(new Vector3(9f, 0f, 0f)));
            Assert.That(endedAtDowned, Is.True, "Downed를 듣는 쪽은 효과가 끝난 상태를 본다");
            log.Clear();
            unit.ApplySnapshot(Downed(Direction));
            Assert.That(log, Is.Empty);
        }

        [Test]
        public void Revived_KeepsPosition_AndInvincibilityRunsOutLocally()
        {
            var unit = NewReplica(Downed());
            unit.Position = new Vector3(5f, 0f, 5f);

            unit.ApplySnapshot(Alive(50, 3f));

            Assert.That(EventNames(), Is.EqualTo(new[] { "Revived" }));
            Assert.That(unit.Position, Is.EqualTo(new Vector3(5f, 0f, 5f)), "위치는 위치 동기화가 정한다");
            Assert.That(unit.CanBeDamaged, Is.False);
            unit.TickReplica(float.NaN);
            unit.TickReplica(-1f);
            unit.TickReplica(2f);
            Assert.That(unit.InvincibleRemaining, Is.EqualTo(1f).Within(1e-5f));
            unit.TickReplica(1f);
            Assert.That(unit.IsInvincible, Is.False);
            Assert.That(unit.CanBeDamaged, Is.True);
            Assert.That(log, Is.Empty);
        }

        [Test]
        public void Removed_IsRaisedLast_AndNothingAppliesAfterwards()
        {
            var unit = NewReplica(Alive(20), Team.Enemy);

            unit.ApplySnapshot(Downed(Direction, removed: true));
            Assert.That(EventNames(), Is.EqualTo(new[] { "Damaged", "Downed", "Removed" }));

            unit.ApplySnapshot(Alive(100));
            unit.ApplySnapshot(Downed(removed: true));
            Assert.That(log, Is.Empty);
            Assert.That(unit.CurrentHealth, Is.Zero);
            Assert.That(unit.CanBeDamaged, Is.False);
        }

        [Test]
        public void DefinitionRemoveOnDowned_DoesNotRemoveUntilReceived()
        {
            var unit = Unit.CreateReplica(TestDefinitions.Mob(), Team.Enemy, Vector3.Zero, Alive(10));
            Listen(unit, log);

            unit.ApplySnapshot(Downed());
            Assert.That(unit.IsRemoved, Is.False);
            unit.ApplySnapshot(Downed(removed: true));
            Assert.That(EventNames(), Is.EqualTo(new[] { "Damaged", "Downed", "Removed" }));
        }

        [Test]
        public void ItsOwnRules_ChangeNothing()
        {
            var unit = NewReplica(Alive(50));
            Assert.That(unit.CanBeDamaged, Is.True, "사격 대상으로는 진짜와 같이 보인다");

            unit.TakeDamage(new DamageInfo(500, DamageKind.NormalAttack));
            Assert.That(unit.Stun(2f), Is.False);
            Assert.That(unit.CurrentHealth, Is.EqualTo(50));
            Assert.That(unit.IsStunned, Is.False);

            unit.ApplySnapshot(Downed());
            log.Clear();
            Assert.That(unit.Revive(Vector3.Zero, 100), Is.False);
            Assert.That(unit.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(log, Is.Empty);
        }

        [Test]
        public void RemovedInsideDamaged_DoesNotRaiseDowned()
        {
            var unit = NewReplica(Alive(20));
            unit.Damaged += (source, _) => source.Remove();

            unit.ApplySnapshot(Downed());

            Assert.That(EventNames(), Is.EqualTo(new[] { "Damaged", "Removed" }));
        }

        [Test]
        public void ListenerException_StillFinishesDownedAndRemoved()
        {
            var unit = NewReplica(Alive(20));
            unit.Damaged += (_, _) => throw new InvalidOperationException("듣는 쪽");

            Assert.Throws<InvalidOperationException>(() => unit.ApplySnapshot(Downed(removed: true)));

            Assert.That(EventNames(), Is.EqualTo(new[] { "Damaged", "Downed", "Removed" }));
        }

        [Test]
        public void RealUnit_RejectsSnapshots_AndIgnoresReplicaTime()
        {
            var registry = new UnitRegistry();
            var unit = registry.Create(TestDefinitions.InvinciblePlayer(), Team.Player, Vector3.Zero);
            unit.TakeDamage(new DamageInfo(100, DamageKind.NormalAttack));
            registry.Revive(unit);

            Assert.Throws<InvalidOperationException>(() => unit.ApplySnapshot(Alive(1)));
            unit.TickReplica(1f);
            Assert.That(unit.InvincibleRemaining, Is.EqualTo(TestDefinitions.PlayerReviveInvincibleDuration));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RoundTrip_ReplicaRaisesTheSameEventsWithTheSameState(bool removeOnDowned)
        {
            var registry = new UnitRegistry();
            var definition = removeOnDowned ? TestDefinitions.Mob() : TestDefinitions.InvinciblePlayer();
            var team = removeOnDowned ? Team.Enemy : Team.Player;
            var real = registry.Create(definition, team, Vector3.Zero);
            var realLog = new List<string>();
            Listen(real, realLog);
            var replica = Unit.CreateReplica(definition, team, Vector3.Zero, real.CaptureSnapshot());
            Listen(replica, log);
            var sent = real.CaptureSnapshot();
            var sends = 0;

            void Hit(int amount) => real.TakeDamage(new DamageInfo(amount, DamageKind.Skill, null, Direction));
            void Tick()
            {
                registry.Tick(0.5f);
                replica.TickReplica(0.5f);
            }

            var steps = new List<Action> { () => Hit(30), () => Hit(0), () => Hit(70) };
            for (var i = 0; i < 28; i++)
            {
                steps.Add(Tick);
            }

            steps.AddRange(new Action[] { () => Hit(10), () => Hit(500), () => real.Remove() });
            foreach (var step in steps)
            {
                step();
                var now = real.CaptureSnapshot();
                if (!now.EqualsExceptTime(sent))
                {
                    sent = now;
                    sends++;
                    replica.ApplySnapshot(now);
                }

                Assert.That(replica.CaptureSnapshot().EqualsExceptTime(now), Is.True);
                Assert.That(replica.InvincibleRemaining, Is.EqualTo(real.InvincibleRemaining).Within(1e-4f));
                Assert.That(replica.CanBeDamaged, Is.EqualTo(real.CanBeDamaged));
            }

            // 체력이 줄기만 한 피해의 방향은 보내지 않으므로 방향을 뺀 나머지를 견준다.
            string Trim(string entry) => entry.Replace($"Damaged 30 {Direction}", $"Damaged 30 {Vector3.Zero}")
                .Replace($"Damaged 10 {Direction}", $"Damaged 10 {Vector3.Zero}");
            // 진짜 유닛의 피해량은 요청한 값(500)이고, 복제는 실제로 줄어든 체력이다.
            string TrimAmount(string entry) => Trim(entry).Replace("Damaged 500", "Damaged 40");
            // 바로 빠지는 유닛은 듣는 순간 아직 빠지지 않은 상태로 보이는 것까지 같다.
            Assert.That(log, Is.EqualTo(realLog.ConvertAll(TrimAmount)));
            Assert.That(sends, Is.LessThan(8), "무적 시간이 흐르는 것만으로는 다시 보내지 않는다");
        }
    }
}
