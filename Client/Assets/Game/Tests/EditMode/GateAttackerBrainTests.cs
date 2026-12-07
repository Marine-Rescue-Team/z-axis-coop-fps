using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class GateAttackerBrainTests
    {
        // 배불뚝이의 임시 수치: 도끼 20, 2초마다, 도착 1.5초 뒤부터.
        private const int AxeDamage = 20;
        private const float AxeInterval = 2f;
        private const float AxeRange = 1.5f;
        private const float ArrivalDelay = 1.5f;
        private const float InRange = 1f;
        private const float OutOfRange = 5f;

        // 0.5는 2진수로 정확해서 지연과 간격이 오차 없이 0에 닿는다.
        private const float Step = 0.5f;

        private UnitRegistry registry;
        private Unit potbelly;
        private Attack axe;
        private GateAttackerBrain brain;
        private Gate gate;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            potbelly = registry.Create(TestDefinitions.Mob(), Team.Enemy, Vector3.Zero);
            axe = new Attack(potbelly, AxeDefinition());
            brain = new GateAttackerBrain(potbelly, axe, new GateAttackerSettings(ArrivalDelay));
            gate = new Gate(Team.Player, 1000);
        }

        private static AttackDefinition AxeDefinition()
        {
            return new AttackDefinition(AxeDamage, AxeInterval, AxeRange, magazineSize: 0, reloadTime: 0f);
        }

        private int GateDamageTaken => gate.MaxDurability - gate.CurrentDurability;

        /// <summary>Step 간격으로 seconds만큼 사거리 안에서 Tick한다. 공격한 횟수를 돌려준다.</summary>
        private int TickInRange(float seconds)
        {
            var attacks = 0;
            var steps = (int)(seconds / Step);
            for (var i = 0; i < steps; i++)
            {
                if (brain.Tick(Step, InRange, gate).Attacked)
                {
                    attacks++;
                }
            }

            return attacks;
        }

        // ---- 생성과 설정 ----

        [Test]
        public void Settings_DefaultArrivalDelay_Is1Point5()
        {
            Assert.That(new GateAttackerSettings().ArrivalDelay, Is.EqualTo(1.5f));
        }

        [TestCase(-0.1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void Settings_InvalidArrivalDelay_Throws(float arrivalDelay)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new GateAttackerSettings(arrivalDelay));
        }

        [Test]
        public void Settings_ZeroArrivalDelay_IsAllowed()
        {
            Assert.That(new GateAttackerSettings(0f).ArrivalDelay, Is.Zero);
        }

        [Test]
        public void Constructor_NullArguments_Throw()
        {
            var settings = new GateAttackerSettings();
            Assert.Throws<ArgumentNullException>(() => new GateAttackerBrain(null, axe, settings));
            Assert.Throws<ArgumentNullException>(() => new GateAttackerBrain(potbelly, null, settings));
            Assert.Throws<ArgumentNullException>(() => new GateAttackerBrain(potbelly, axe, null));
        }

        [Test]
        public void Constructor_AttackOfAnotherUnit_Throws()
        {
            var other = registry.Create(TestDefinitions.Mob(), Team.Enemy, Vector3.Zero);
            var otherAxe = new Attack(other, AxeDefinition());

            Assert.Throws<ArgumentException>(
                () => new GateAttackerBrain(potbelly, otherAxe, new GateAttackerSettings()));
        }

        // ---- 이동 ----

        [Test]
        public void OutOfRange_MovesAndDoesNotAttack()
        {
            for (var i = 0; i < 20; i++)
            {
                var decision = brain.Tick(Step, OutOfRange, gate);

                Assert.That(decision.ShouldMove, Is.True);
                Assert.That(decision.Attacked, Is.False);
            }

            Assert.That(brain.IsInRange, Is.False);
            Assert.That(GateDamageTaken, Is.Zero);
        }

        [Test]
        public void InRange_StopsMoving()
        {
            var decision = brain.Tick(Step, InRange, gate);

            Assert.That(decision.ShouldMove, Is.False);
            Assert.That(brain.IsInRange, Is.True);
        }

        [Test]
        public void ExactlyAtRange_CountsAsInRange()
        {
            Assert.That(brain.Tick(Step, AxeRange, gate).ShouldMove, Is.False);
        }

        [Test]
        public void NaNDistance_CountsAsOutOfRange()
        {
            var decision = brain.Tick(Step, float.NaN, gate);

            Assert.That(decision.ShouldMove, Is.True);
            Assert.That(brain.IsInRange, Is.False);
        }

        // ---- 도착 지연과 공격 간격 ----

        [Test]
        public void BeforeArrivalDelay_DoesNotAttack()
        {
            // 들어온 Tick은 0초. 그 뒤 1.0초(두 번)까지는 지연 중이다.
            Assert.That(brain.Tick(Step, InRange, gate).Attacked, Is.False);
            Assert.That(brain.Tick(Step, InRange, gate).Attacked, Is.False);
            Assert.That(brain.Tick(Step, InRange, gate).Attacked, Is.False);

            Assert.That(brain.ArrivalDelayRemaining, Is.EqualTo(0.5f));
            Assert.That(GateDamageTaken, Is.Zero);
        }

        [Test]
        public void AfterArrivalDelay_AttacksOnce_ThenEveryFireInterval()
        {
            brain.Tick(Step, InRange, gate); // 0초: 도착
            Assert.That(TickInRange(1.0f), Is.Zero); // 1.0초까지 공격 없음

            Assert.That(brain.Tick(Step, InRange, gate).Attacked, Is.True); // 1.5초: 첫 공격
            Assert.That(GateDamageTaken, Is.EqualTo(AxeDamage));

            Assert.That(TickInRange(1.5f), Is.Zero); // 3.0초까지 다음 공격 없음
            Assert.That(brain.Tick(Step, InRange, gate).Attacked, Is.True); // 3.5초: 두 번째
            Assert.That(GateDamageTaken, Is.EqualTo(AxeDamage * 2));

            Assert.That(TickInRange(2f), Is.EqualTo(1)); // 5.5초: 세 번째
            Assert.That(GateDamageTaken, Is.EqualTo(AxeDamage * 3));
        }

        [Test]
        public void ZeroArrivalDelay_AttacksOnArrivalTick()
        {
            brain = new GateAttackerBrain(potbelly, axe, new GateAttackerSettings(0f));

            Assert.That(brain.Tick(Step, InRange, gate).Attacked, Is.True);
        }

        [Test]
        public void PushedOutAndBack_RestartsArrivalDelay()
        {
            brain.Tick(Step, InRange, gate);
            TickInRange(1.0f); // 0.5초 남음

            var pushed = brain.Tick(Step, OutOfRange, gate);
            Assert.That(pushed.ShouldMove, Is.True);
            Assert.That(brain.IsInRange, Is.False);

            brain.Tick(Step, InRange, gate); // 다시 도착: 처음부터 1.5초
            Assert.That(brain.ArrivalDelayRemaining, Is.EqualTo(ArrivalDelay));
            Assert.That(TickInRange(1.0f), Is.Zero);
            Assert.That(brain.Tick(Step, InRange, gate).Attacked, Is.True);
        }

        [Test]
        public void PushedOutAfterAttacking_WaitsDelayAgainBeforeNextAttack()
        {
            brain.Tick(Step, InRange, gate);
            TickInRange(1.5f); // 1.5초에 첫 공격
            Assert.That(GateDamageTaken, Is.EqualTo(AxeDamage));

            // 2초 넘게 밀려나 있어서 발사 간격은 이미 지났지만, 돌아오면 도착 지연을 다시 기다린다.
            for (var i = 0; i < 6; i++)
            {
                brain.Tick(Step, OutOfRange, gate);
            }

            brain.Tick(Step, InRange, gate);
            Assert.That(TickInRange(1.0f), Is.Zero);
            Assert.That(brain.Tick(Step, InRange, gate).Attacked, Is.True);
            Assert.That(GateDamageTaken, Is.EqualTo(AxeDamage * 2));
        }

        // ---- 멈춤 조건 ----

        [Test]
        public void OwnerDowned_DoesNothing()
        {
            brain.Tick(Step, InRange, gate);
            potbelly.TakeDamage(new DamageInfo(potbelly.CurrentHealth, DamageKind.NormalAttack));

            for (var i = 0; i < 20; i++)
            {
                var decision = brain.Tick(Step, i % 2 == 0 ? InRange : OutOfRange, gate);
                Assert.That(decision.ShouldMove, Is.False);
                Assert.That(decision.Attacked, Is.False);
            }

            Assert.That(GateDamageTaken, Is.Zero);
        }

        [Test]
        public void OwnerDownedButNotRemoved_DoesNothing()
        {
            potbelly = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
            axe = new Attack(potbelly, AxeDefinition());
            brain = new GateAttackerBrain(potbelly, axe, new GateAttackerSettings(0f));
            potbelly.TakeDamage(new DamageInfo(potbelly.CurrentHealth, DamageKind.NormalAttack));
            Assert.That(potbelly.IsRemoved, Is.False);

            var decision = brain.Tick(Step, InRange, gate);

            Assert.That(decision.Attacked, Is.False);
            Assert.That(decision.ShouldMove, Is.False);
            Assert.That(GateDamageTaken, Is.Zero);
        }

        [Test]
        public void OwnerDowned_LeavesRange()
        {
            brain.Tick(Step, InRange, gate);
            Assert.That(brain.IsInRange, Is.True);
            potbelly.TakeDamage(new DamageInfo(potbelly.CurrentHealth, DamageKind.NormalAttack));

            brain.Tick(Step, InRange, gate);

            Assert.That(brain.IsInRange, Is.False);
            Assert.That(brain.ArrivalDelayRemaining, Is.Zero);
        }

        [Test]
        public void OwnerRevived_WaitsArrivalDelayAgain()
        {
            potbelly = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
            axe = new Attack(potbelly, AxeDefinition());
            brain = new GateAttackerBrain(potbelly, axe, new GateAttackerSettings(ArrivalDelay));
            brain.Tick(Step, InRange, gate);
            TickInRange(1.0f); // 0.5초 남음

            potbelly.TakeDamage(new DamageInfo(potbelly.CurrentHealth, DamageKind.NormalAttack));
            brain.Tick(Step, InRange, gate);
            Assert.That(registry.Revive(potbelly), Is.True);

            // 부활한 Tick이 다시 도착한 Tick이다. 쓰러지기 전의 남은 지연을 이어 쓰지 않는다.
            Assert.That(brain.Tick(Step, InRange, gate).Attacked, Is.False);
            Assert.That(brain.ArrivalDelayRemaining, Is.EqualTo(ArrivalDelay));
            Assert.That(TickInRange(1.0f), Is.Zero);
            Assert.That(brain.Tick(Step, InRange, gate).Attacked, Is.True);
        }

        [Test]
        public void OwnerRemoved_DoesNothing()
        {
            potbelly.Remove();

            var decision = brain.Tick(Step, OutOfRange, gate);

            Assert.That(decision.ShouldMove, Is.False);
            Assert.That(decision.Attacked, Is.False);
        }

        [Test]
        public void GateDestroyed_StopsAndDoesNotAttack()
        {
            gate.TakeDamage(new DamageInfo(gate.MaxDurability, DamageKind.NormalAttack));
            Assert.That(gate.IsDestroyed, Is.True);
            var attacked = 0;
            brain.Attacked += (_, _, _) => attacked++;

            for (var i = 0; i < 20; i++)
            {
                var decision = brain.Tick(Step, InRange, gate);
                Assert.That(decision.ShouldMove, Is.False);
                Assert.That(decision.Attacked, Is.False);
            }

            Assert.That(attacked, Is.Zero);
        }

        [Test]
        public void GateDestroyedByAttack_NoFurtherAttacks()
        {
            gate = new Gate(Team.Player, AxeDamage);
            brain = new GateAttackerBrain(potbelly, axe, new GateAttackerSettings(0f));
            Assert.That(brain.Tick(Step, InRange, gate).Attacked, Is.True);
            Assert.That(gate.IsDestroyed, Is.True);

            Assert.That(TickInRange(10f), Is.Zero);
        }

        [Test]
        public void GateOfOwnTeam_IsNotATarget()
        {
            var ownGate = new Gate(Team.Enemy, 1000);
            brain = new GateAttackerBrain(potbelly, axe, new GateAttackerSettings(0f));
            var attacked = 0;
            brain.Attacked += (_, _, _) => attacked++;

            for (var i = 0; i < 10; i++)
            {
                var decision = brain.Tick(Step, i % 2 == 0 ? InRange : OutOfRange, ownGate);
                Assert.That(decision.ShouldMove, Is.False);
                Assert.That(decision.Attacked, Is.False);
            }

            Assert.That(brain.IsInRange, Is.False);
            Assert.That(ownGate.CurrentDurability, Is.EqualTo(ownGate.MaxDurability));
            Assert.That(attacked, Is.Zero);
        }

        [Test]
        public void HitNotApplied_DoesNotCountAsAttack()
        {
            // 두뇌의 검사는 통과하고 ApplyHit에서는 피해를 받을 수 없다고 답하는 대상.
            var target = new ScriptedTarget(Team.Player, allowedChecks: 1);
            brain = new GateAttackerBrain(potbelly, axe, new GateAttackerSettings(0f));
            var attacked = 0;
            brain.Attacked += (_, _, _) => attacked++;

            var decision = brain.Tick(Step, InRange, target);

            Assert.That(decision.Attacked, Is.False);
            Assert.That(decision.ShouldMove, Is.False);
            Assert.That(attacked, Is.Zero);
            Assert.That(target.DamageTaken, Is.Zero);
        }

        [Test]
        public void TickFromAttackedListener_DoesNothing()
        {
            brain = new GateAttackerBrain(potbelly, axe, new GateAttackerSettings(0f));
            var nested = new List<GateAttackerDecision>();
            brain.Attacked += (b, _, _) =>
            {
                // 긴 시간을 넘겨 발사 간격을 지나도, 사거리 밖이라고 해도 중첩 Tick은 아무 일도 하지 않는다.
                nested.Add(b.Tick(1000f, InRange, gate));
                nested.Add(b.Tick(Step, OutOfRange, gate));
            };

            var decision = brain.Tick(Step, InRange, gate);

            Assert.That(decision.Attacked, Is.True);
            Assert.That(nested, Has.Count.EqualTo(2));
            foreach (var inner in nested)
            {
                Assert.That(inner.ShouldMove, Is.False);
                Assert.That(inner.Attacked, Is.False);
            }

            Assert.That(GateDamageTaken, Is.EqualTo(AxeDamage));
            Assert.That(brain.IsInRange, Is.True);

            // 실행 중 표시는 풀려 있어 다음 Tick은 평소대로 돈다.
            Assert.That(brain.Tick(Step, OutOfRange, gate).ShouldMove, Is.True);
        }

        [Test]
        public void NoGate_StopsAndDoesNotAttack()
        {
            var decision = brain.Tick(Step, InRange, null);

            Assert.That(decision.ShouldMove, Is.False);
            Assert.That(decision.Attacked, Is.False);
        }

        // ---- 시간 값 ----

        [Test]
        public void ZeroOrNaNDeltaTime_DoesNotAdvanceDelayOrAttack()
        {
            brain.Tick(Step, InRange, gate);

            for (var i = 0; i < 10; i++)
            {
                Assert.That(brain.Tick(0f, InRange, gate).Attacked, Is.False);
                Assert.That(brain.Tick(float.NaN, InRange, gate).Attacked, Is.False);
                Assert.That(brain.Tick(-1f, InRange, gate).Attacked, Is.False);
            }

            Assert.That(brain.ArrivalDelayRemaining, Is.EqualTo(ArrivalDelay));
            Assert.That(GateDamageTaken, Is.Zero);
        }

        [Test]
        public void ZeroOrNaNDeltaTime_StillDecidesMovement()
        {
            Assert.That(brain.Tick(0f, OutOfRange, gate).ShouldMove, Is.True);
            Assert.That(brain.Tick(float.NaN, OutOfRange, gate).ShouldMove, Is.True);
            Assert.That(brain.Tick(0f, InRange, gate).ShouldMove, Is.False);
        }

        [Test]
        public void LargeDeltaTime_AttacksAtMostOncePerTick()
        {
            brain.Tick(Step, InRange, gate);

            Assert.That(brain.Tick(1000f, InRange, gate).Attacked, Is.True);
            Assert.That(brain.Tick(1000f, InRange, gate).Attacked, Is.True);
            Assert.That(brain.Tick(float.PositiveInfinity, InRange, gate).Attacked, Is.True);

            Assert.That(GateDamageTaken, Is.EqualTo(AxeDamage * 3));
            Assert.That(brain.ArrivalDelayRemaining, Is.Zero);
        }

        // ---- 대상과 피해 정보 ----

        [Test]
        public void Attack_DamageInfo_IsAmountNormalAttackAndOwner()
        {
            var received = new List<DamageInfo>();
            gate.Damaged += (_, damage) => received.Add(damage);
            brain = new GateAttackerBrain(potbelly, axe, new GateAttackerSettings(0f));

            brain.Tick(Step, InRange, gate);

            Assert.That(received.Count, Is.EqualTo(1));
            Assert.That(received[0].Amount, Is.EqualTo(AxeDamage));
            Assert.That(received[0].Kind, Is.EqualTo(DamageKind.NormalAttack));
            Assert.That(received[0].Attacker, Is.SameAs(potbelly));
        }

        [Test]
        public void Attacked_Event_RaisedAfterDamageWithGateAndResult()
        {
            brain = new GateAttackerBrain(potbelly, axe, new GateAttackerSettings(0f));
            GateAttackerBrain raisedBrain = null;
            IDamageable raisedTarget = null;
            var raisedResult = AttackHitResult.OutOfRange;
            var durabilityAtEvent = -1;
            brain.Attacked += (b, target, result) =>
            {
                raisedBrain = b;
                raisedTarget = target;
                raisedResult = result;
                durabilityAtEvent = gate.CurrentDurability;
            };

            brain.Tick(Step, InRange, gate);

            Assert.That(raisedBrain, Is.SameAs(brain));
            Assert.That(raisedTarget, Is.SameAs(gate));
            Assert.That(raisedResult, Is.EqualTo(AttackHitResult.Applied));
            Assert.That(durabilityAtEvent, Is.EqualTo(gate.MaxDurability - AxeDamage));
        }

        [Test]
        public void PlayerUnitGivenAsGate_IsNeverDamaged()
        {
            var player = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var damaged = 0;
            player.Damaged += (_, _) => damaged++;
            brain = new GateAttackerBrain(potbelly, axe, new GateAttackerSettings(0f));

            for (var i = 0; i < 20; i++)
            {
                var decision = brain.Tick(Step, InRange, player);
                Assert.That(decision.Attacked, Is.False);
                Assert.That(decision.ShouldMove, Is.False);
            }

            Assert.That(damaged, Is.Zero);
            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth));
        }

        [Test]
        public void AttackingGate_NearbyPlayersTakeNoDamage()
        {
            var player = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var hurt = 0;
            registry.UnitDamaged += (unit, _) =>
            {
                if (unit.Team == Team.Player)
                {
                    hurt++;
                }
            };

            brain.Tick(Step, InRange, gate);
            var attacks = TickInRange(10f);

            Assert.That(attacks, Is.GreaterThan(0));
            Assert.That(hurt, Is.Zero);
            Assert.That(player.CurrentHealth, Is.EqualTo(player.MaxHealth));
        }

        /// <summary>CanBeDamaged가 처음 allowedChecks번만 true인 대상. 받은 피해를 더해 둔다.</summary>
        private sealed class ScriptedTarget : IDamageable
        {
            private int allowedChecks;

            public ScriptedTarget(Team team, int allowedChecks)
            {
                Team = team;
                this.allowedChecks = allowedChecks;
            }

            public Team Team { get; }

            public int DamageTaken { get; private set; }

            public bool CanBeDamaged => allowedChecks-- > 0;

            public void TakeDamage(DamageInfo damage)
            {
                DamageTaken += damage.Amount;
            }
        }
    }
}
