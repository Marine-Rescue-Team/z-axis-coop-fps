using System.Numerics;
using Game.Core;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>기절(#356)이 복제 유닛에 전해지고, 기절한 동안 쏘거나 스킬을 쓰지 못하는지.</summary>
    public class UnitStunSyncTests
    {
        private static readonly UnitDefinition Definition =
            new UnitDefinition(100, false, false, 0f, RevivePointRule.DownedPosition, 1f);

        [Test]
        public void Stun_ReachesReplica_AndEndsThere()
        {
            var registry = new UnitRegistry();
            var unit = registry.Create(Definition, Team.Player, Vector3.Zero);
            var sent = unit.CaptureSnapshot();
            var replica = Unit.CreateReplica(Definition, Team.Player, Vector3.Zero, sent);

            unit.Stun(2f);
            Assert.That(unit.CaptureSnapshot().EqualsExceptTime(sent), Is.False);
            sent = unit.CaptureSnapshot();
            replica.ApplySnapshot(sent);
            Assert.That(replica.StunRemaining, Is.EqualTo(2f));

            registry.Tick(0.5f);
            replica.TickReplica(0.5f);
            Assert.That(unit.CaptureSnapshot().EqualsExceptTime(sent), Is.True);
            Assert.That(replica.StunRemaining, Is.EqualTo(1.5f));

            // 늦게 온 값으로 늘어나지 않고, 서버에 더 적게 남았으면 줄어든다.
            replica.ApplySnapshot(sent);
            Assert.That(replica.StunRemaining, Is.EqualTo(1.5f));
            registry.Tick(1f);
            replica.ApplySnapshot(unit.CaptureSnapshot());
            Assert.That(replica.StunRemaining, Is.EqualTo(0.5f));

            replica.TickReplica(0.5f);
            Assert.That(replica.IsStunned, Is.False);
        }

        // 앞의 기절이 끝난 뒤 더 짧은 기절이 걸려도 새로 보낸다.
        [Test]
        public void ShorterStunAfterFirstEnded_IsSentAgain()
        {
            var registry = new UnitRegistry();
            var unit = registry.Create(Definition, Team.Player, Vector3.Zero);
            unit.Stun(2f);
            var sent = unit.CaptureSnapshot();
            registry.Tick(3f);
            unit.Stun(1f);

            Assert.That(unit.CaptureSnapshot().EqualsExceptTime(sent), Is.False);
        }

        [Test]
        public void Downed_ClearsReplicaStun()
        {
            var unit = new UnitRegistry().Create(Definition, Team.Player, Vector3.Zero);
            unit.Stun(2f);
            var replica = Unit.CreateReplica(Definition, Team.Player, Vector3.Zero, unit.CaptureSnapshot());
            unit.TakeDamage(new DamageInfo(100, DamageKind.Skill));
            replica.ApplySnapshot(unit.CaptureSnapshot());

            Assert.That(replica.IsStunned, Is.False);
        }

        [Test]
        public void Stunned_CannotFireOrReload_ThenCan()
        {
            var registry = new UnitRegistry();
            var unit = registry.Create(Definition, Team.Player, Vector3.Zero);
            var attack = new Attack(unit, new AttackDefinition(10, 0.1f, 50f, 5, 1f));
            Assert.That(attack.TryFire(), Is.True);
            attack.Tick(1f);
            unit.Stun(1f);
            Assert.That(attack.TryFire() || attack.StartReload(), Is.False);

            registry.Tick(1f);
            Assert.That(attack.TryFire(), Is.True);
        }
    }
}
