using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>기절(Unit.Stun)과 적 두뇌가 기절을 보는 규칙(#127).</summary>
    public class StunTests
    {
        private const float StunDuration = 2f;

        private UnitRegistry registry;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
        }

        private Unit Enemy(UnitDefinition definition = null)
        {
            return registry.Create(definition ?? TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
        }

        private static void Kill(Unit unit)
        {
            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.NormalAttack));
        }

        // ---- Unit ----

        [Test]
        public void Stun_LastsDurationOfRegistryTicks_EndsExactly()
        {
            var unit = Enemy();
            Assert.IsFalse(unit.IsStunned);

            Assert.IsTrue(unit.Stun(StunDuration));
            Assert.IsTrue(unit.IsStunned);
            Assert.AreEqual(StunDuration, unit.StunRemaining);

            registry.Tick(1.5f);
            Assert.IsTrue(unit.IsStunned);
            registry.Tick(0.5f);
            Assert.IsFalse(unit.IsStunned);
            Assert.AreEqual(0f, unit.StunRemaining);

            registry.Tick(1f);
            Assert.AreEqual(0f, unit.StunRemaining);
        }

        [Test]
        public void Stun_Again_KeepsLongerRemaining()
        {
            var unit = Enemy();
            unit.Stun(StunDuration);
            registry.Tick(1.5f);

            Assert.IsTrue(unit.Stun(0.25f));
            Assert.AreEqual(0.5f, unit.StunRemaining, 1e-6f);

            Assert.IsTrue(unit.Stun(StunDuration));
            Assert.AreEqual(StunDuration, unit.StunRemaining);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void Stun_InvalidDuration_Ignored(float duration)
        {
            var unit = Enemy();

            Assert.IsFalse(unit.Stun(duration));
            Assert.IsFalse(unit.IsStunned);
        }

        [Test]
        public void Downed_EndsStunBeforeEvent_CannotBeStunnedWhileDowned_RevivesUnstunned()
        {
            var unit = Enemy();
            unit.Stun(StunDuration);
            var stunnedAtDowned = true;
            unit.Downed += u => stunnedAtDowned = u.IsStunned;

            Kill(unit);

            Assert.IsFalse(stunnedAtDowned);
            Assert.IsFalse(unit.IsStunned);
            Assert.IsFalse(unit.Stun(StunDuration));

            Assert.IsTrue(unit.Revive(Vector3.Zero, 10));
            Assert.IsFalse(unit.IsStunned);
        }

        [Test]
        public void Removed_EndsStun()
        {
            var unit = Enemy();
            unit.Stun(StunDuration);

            unit.Remove();

            Assert.IsFalse(unit.IsStunned);
            Assert.IsFalse(unit.Stun(StunDuration));
        }

        [Test]
        public void InvalidRegistryTick_DoesNotReduceStun()
        {
            var unit = Enemy();
            unit.Stun(StunDuration);

            registry.Tick(0f);
            registry.Tick(-1f);
            registry.Tick(float.NaN);

            Assert.AreEqual(StunDuration, unit.StunRemaining);
        }

        // ---- 거점 공격 두뇌 (배불뚝이) ----

        [Test]
        public void GateAttacker_Stunned_NoMoveNoAttack_ResumesAfterStun()
        {
            var owner = Enemy(TestDefinitions.Mob());
            var attack = new Attack(owner, new AttackDefinition(20, 2f, 1.5f, magazineSize: 0, reloadTime: 0f));
            var brain = new GateAttackerBrain(owner, attack, new GateAttackerSettings(0f));
            var gate = new Gate(Team.Player, 1000);

            // 사거리 밖에서는 움직이려 하고, 기절하면 멈춘다.
            Assert.IsTrue(brain.Tick(0.5f, 5f, gate).ShouldMove);
            owner.Stun(StunDuration);
            var decision = brain.Tick(0.5f, 5f, gate);
            Assert.IsFalse(decision.ShouldMove);
            Assert.IsFalse(decision.Attacked);

            // 사거리 안이어도 기절한 동안은 공격하지 않는다.
            for (var i = 0; i < 3; i++)
            {
                decision = brain.Tick(0.5f, 1f, gate);
                Assert.IsFalse(decision.ShouldMove);
                Assert.IsFalse(decision.Attacked);
                registry.Tick(0.5f);
            }

            Assert.AreEqual(gate.MaxDurability, gate.CurrentDurability);
            Assert.IsTrue(owner.IsStunned);

            registry.Tick(0.5f);
            Assert.IsFalse(owner.IsStunned);
            Assert.IsTrue(brain.Tick(0.5f, 1f, gate).Attacked);
            Assert.AreEqual(gate.MaxDurability - 20, gate.CurrentDurability);
        }

        // ---- 원거리 견제 두뇌 (키다리) ----

        [Test]
        public void RangedHarasser_Stunned_IdleNoThrow_ResumesAfterStun()
        {
            var owner = Enemy();
            var attack = new Attack(owner, new AttackDefinition(10, 2.5f, 16f, magazineSize: 0, reloadTime: 0f));
            var brain = new RangedHarasserBrain(owner, attack,
                new RangedHarasserSettings(12f, 2f, 0.5f, 2f, 1.5f, 0.2f));
            var thrown = 0;
            brain.Thrown += (_, _, _) => thrown++;
            var far = new Vector3(0f, 0f, 30f);

            owner.Stun(StunDuration);
            for (var i = 0; i < 4; i++)
            {
                var (direction, state) = brain.Tick(0.5f, i % 2 == 0 ? far : new Vector3(0f, 0f, 12f));
                Assert.AreEqual(Vector3.Zero, direction);
                Assert.AreEqual(RangedHarasserState.Idle, state);
                registry.Tick(0.5f);
            }

            Assert.AreEqual(0, thrown);
            Assert.IsFalse(owner.IsStunned);

            var (afterDirection, afterState) = brain.Tick(0.5f, far);
            Assert.AreEqual(RangedHarasserState.Approach, afterState);
            Assert.AreEqual(Vector3.UnitZ, afterDirection);
            brain.Tick(0.5f, new Vector3(0f, 0f, 12f));
            Assert.AreEqual(1, thrown);
        }

        // 서서 겨누던 시간과 가려진 시간은 기절·붙잡힘 동안 흐르지 않고, 풀리면 처음부터 다시 겨눈다.
        [Test]
        public void RangedHarasser_StunnedOrHeld_AimsAgainFromTheStart()
        {
            var owner = Enemy();
            var attack = new Attack(owner, new AttackDefinition(10, 2.5f, 16f, magazineSize: 0, reloadTime: 0f));
            var brain = new RangedHarasserBrain(owner, attack,
                new RangedHarasserSettings(12f, 2f, 0.5f, 2f, 1.5f, 0.2f, aimTime: 0.5f));
            var thrown = 0;
            brain.Thrown += (_, _, _) => thrown++;
            var near = new Vector3(0f, 0f, 12f);

            Assert.AreEqual(RangedHarasserState.Hold, brain.Tick(0.1f, near).State);
            brain.Tick(0.4f, near);
            Assert.AreEqual(0, thrown);

            owner.Stun(StunDuration);
            for (var i = 0; i < 4; i++)
            {
                var (direction, state) = brain.Tick(0.5f, near);
                Assert.AreEqual(Vector3.Zero, direction);
                Assert.AreEqual(RangedHarasserState.Idle, state);
                registry.Tick(0.5f);
            }

            Assert.IsFalse(owner.IsStunned);
            Assert.AreEqual(RangedHarasserState.Hold, brain.Tick(0.1f, near).State);
            brain.Tick(0.4f, near);
            Assert.AreEqual(0, thrown);

            // 붙잡힌 동안도 같다.
            var hold = owner.Hold();
            for (var i = 0; i < 4; i++)
            {
                var (direction, state) = brain.Tick(0.5f, near);
                Assert.AreEqual(Vector3.Zero, direction);
                Assert.AreEqual(RangedHarasserState.Idle, state);
            }

            hold.End();
            Assert.AreEqual(RangedHarasserState.Hold, brain.Tick(0.1f, near).State);
            brain.Tick(0.4f, near);
            Assert.AreEqual(0, thrown);
            brain.Tick(0.1f, near);
            Assert.AreEqual(1, thrown);
        }
    }
}
