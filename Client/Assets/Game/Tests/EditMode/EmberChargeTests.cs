using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>뿔 들이받기(스킬 1).</summary>
    public class EmberChargeTests
    {
        private UnitRegistry registry;
        private Unit emberUnit;
        private List<Hero> heroes;
        private List<(Unit target, Vector3 displacement)> pushes;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            emberUnit = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            heroes = new List<Hero>();
            pushes = new List<(Unit, Vector3)>();
        }

        private EmberKit Kit(float sharedGap = TestDefinitions.EmberSharedGap,
            int chargeDamage = TestDefinitions.ChargeDamage)
        {
            var kit = new EmberKit(registry, emberUnit, TestDefinitions.Rifle(),
                TestDefinitions.EmberKit(sharedGap, chargeDamage: chargeDamage), () => heroes);
            heroes.Add(kit.Hero);
            kit.ChargePushed += (target, displacement) => pushes.Add((target, displacement));
            return kit;
        }

        private Unit Enemy(Vector3 position)
        {
            return registry.Create(TestDefinitions.Boss(), Team.Enemy, position);
        }

        private static void Kill(Unit unit)
        {
            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.NormalAttack));
        }

        private static float ChargeCooldownRemaining(EmberKit kit)
        {
            return kit.Hero.Abilities.Get(AbilitySlot.Skill1).CooldownRemaining;
        }

        private static void AssertVector(Vector3 expected, Vector3 actual)
        {
            Assert.AreEqual(expected.X, actual.X, 1e-5f, "X");
            Assert.AreEqual(expected.Y, actual.Y, 1e-5f, "Y");
            Assert.AreEqual(expected.Z, actual.Z, 1e-5f, "Z");
        }

        // ---- 쓰기 ----

        [Test]
        public void TryCharge_FixesNormalizedHorizontalDirection()
        {
            var kit = Kit();
            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(1f, kit.EffectiveMoveSpeedMultiplier);

            Assert.IsTrue(kit.TryCharge(new Vector3(3, 5, 4)));

            Assert.IsTrue(kit.IsCharging);
            AssertVector(new Vector3(0.6f, 0f, 0.8f), kit.ChargeDirection);
            Assert.AreEqual(0f, kit.EffectiveMoveSpeedMultiplier);
            Assert.AreEqual(TestDefinitions.ChargeCooldown, ChargeCooldownRemaining(kit));

            // 돌진 중에 다른 방향으로 다시 써도 바뀌지 않는다.
            Assert.IsFalse(kit.TryCharge(new Vector3(-1, 0, 0)));
            AssertVector(new Vector3(0.6f, 0f, 0.8f), kit.ChargeDirection);
        }

        [Test]
        public void TryCharge_ZeroVerticalOrNaNDirection_IsRejectedWithoutCooldown()
        {
            var kit = Kit();

            Assert.IsFalse(kit.TryCharge(Vector3.Zero));
            Assert.IsFalse(kit.TryCharge(new Vector3(0, 5, 0)));
            Assert.IsFalse(kit.TryCharge(new Vector3(float.NaN, 0, 1)));
            Assert.IsFalse(kit.TryCharge(new Vector3(float.PositiveInfinity, 0, 0)));

            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(0f, ChargeCooldownRemaining(kit));
            Assert.IsTrue(kit.TryCharge(new Vector3(1, 0, 0)));
        }

        [Test]
        public void TryCharge_EndsAfterDurationAndWaitsForCooldown()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(TestDefinitions.ChargeDuration);
            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(1f, kit.EffectiveMoveSpeedMultiplier);

            kit.Tick(6f);
            Assert.IsFalse(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(2f);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
        }

        [Test]
        public void TryCharge_Rejected_KeepsLastDirection_DirectTryUseUsesIt()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitX));
            kit.Tick(TestDefinitions.ChargeDuration);

            Assert.IsFalse(kit.TryCharge(Vector3.UnitZ));
            AssertVector(Vector3.UnitX, kit.ChargeDirection);

            kit.Tick(TestDefinitions.ChargeCooldown);
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill1));
            AssertVector(Vector3.UnitX, kit.ChargeDirection);
        }

        [Test]
        public void SharedGap_BlocksChargeRightAfterHornCall()
        {
            var kit = Kit(sharedGap: 0.5f);
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));

            Assert.IsFalse(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.5f);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
        }

        [Test]
        public void EmberDowned_CannotCharge()
        {
            var kit = Kit();
            Kill(emberUnit);

            Assert.IsFalse(kit.TryCharge(Vector3.UnitZ));
            Assert.AreEqual(0f, ChargeCooldownRemaining(kit));
        }

        // ---- 돌진 이동량 ----

        [TestCase(1f / 30f)]
        [TestCase(1f / 60f)]
        [TestCase(1f / 144f)]
        [TestCase(0.007f)]
        [TestCase(0.15f)]
        public void ChargeStep_SumsToSpeedTimesDurationAtAnyFrameRate(float frameTime)
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(new Vector3(1, 0, 1)));

            var total = Vector3.Zero;
            for (var i = 0; i < 10000 && kit.IsCharging; i++)
            {
                kit.Tick(frameTime);
                total += kit.ChargeStep;
            }

            Assert.IsFalse(kit.IsCharging);
            var expected = TestDefinitions.ChargeSpeed * TestDefinitions.ChargeDuration;
            Assert.AreEqual(expected, total.Length(), 1e-4f);
            AssertVector(kit.ChargeDirection * expected, total);

            // 끝난 뒤에는 움직이지 않는다.
            kit.Tick(frameTime);
            Assert.AreEqual(Vector3.Zero, kit.ChargeStep);
        }

        [Test]
        public void ChargeStep_ZeroWhenNotChargingOrInvalidTick()
        {
            var kit = Kit();
            kit.Tick(0.1f);
            Assert.AreEqual(Vector3.Zero, kit.ChargeStep);

            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.1f);
            AssertVector(new Vector3(0, 0, TestDefinitions.ChargeSpeed * 0.1f), kit.ChargeStep);

            kit.Tick(float.NaN);
            Assert.AreEqual(Vector3.Zero, kit.ChargeStep);
        }

        [Test]
        public void ChargeStep_ZeroWhenDownedBeforeTick()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            Kill(emberUnit);

            kit.Tick(0.1f);

            Assert.AreEqual(Vector3.Zero, kit.ChargeStep);
        }

        [Test]
        public void ChargeStep_ZeroWhenCancelledDuringTick()
        {
            var kit = Kit();
            Enemy(new Vector3(1, 0, 0));
            kit.ChargePushed += (_, _) => Kill(emberUnit);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.1f);

            Assert.AreEqual(1, pushes.Count);
            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(Vector3.Zero, kit.ChargeStep);
        }

        // ---- 판정과 밀어내기 ----

        [Test]
        public void Charge_PushesAliveEnemiesInRadiusOnly()
        {
            var kit = Kit();
            var near = Enemy(new Vector3(1, 0, 0));
            var edge = Enemy(new Vector3(0, 0, TestDefinitions.ChargeHitRadius));
            var far = Enemy(new Vector3(3, 0, 0));
            var downed = Enemy(new Vector3(0.5f, 0, 0));
            var removed = Enemy(new Vector3(0.5f, 0, 0));
            var ally = registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(1, 0, 0));
            Kill(downed);
            removed.Remove();

            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.1f);

            // 옆(+X)에서 닿은 대상도 돌진 방향(+Z)으로 밀린다.
            Assert.AreEqual(2, pushes.Count);
            Assert.AreEqual(near, pushes[0].target);
            AssertVector(new Vector3(0, 0, TestDefinitions.PushDistance), pushes[0].displacement);
            Assert.AreEqual(edge, pushes[1].target);
            AssertVector(new Vector3(0, 0, TestDefinitions.PushDistance), pushes[1].displacement);
            Assert.AreNotEqual(far, pushes[0].target);
            Assert.AreNotEqual(ally, pushes[0].target);
        }

        [Test]
        public void Charge_PushesEachTargetOncePerCharge_NewTargetsAlsoCount()
        {
            var kit = Kit();
            var near = Enemy(new Vector3(1, 0, 0));
            var later = Enemy(new Vector3(0, 0, 10));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.1f);
            kit.Tick(0.1f);
            Assert.AreEqual(1, pushes.Count);

            // 돌진해서 다가간 것처럼 엠버를 옮긴다.
            emberUnit.Position = new Vector3(0, 0, 9);
            kit.Tick(0.1f);
            Assert.AreEqual(2, pushes.Count);
            Assert.AreEqual(later, pushes[1].target);

            // 다음 돌진에서는 다시 밀 수 있다.
            kit.Tick(TestDefinitions.ChargeCooldown);
            emberUnit.Position = Vector3.Zero;
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.1f);
            Assert.AreEqual(3, pushes.Count);
            Assert.AreEqual(near, pushes[2].target);
        }

        [Test]
        public void Charge_PushesAlongChargeDirection_FromAnySide()
        {
            var kit = Kit();
            var front = Enemy(new Vector3(1, 0, 0));
            var behind = Enemy(new Vector3(-1, 0, 0));
            var left = Enemy(new Vector3(0, 0, 1));
            var right = Enemy(new Vector3(0.5f, 0, -1));
            Assert.IsTrue(kit.TryCharge(new Vector3(2, 0, 0)));

            kit.Tick(0.1f);

            Assert.AreEqual(4, pushes.Count);
            CollectionAssert.AreEquivalent(new[] { front, behind, left, right }, pushes.ConvertAll(p => p.target));
            foreach (var push in pushes)
            {
                AssertVector(new Vector3(TestDefinitions.PushDistance, 0, 0), push.displacement);
            }
        }

        [Test]
        public void Charge_OverlappingTarget_PushedAlongChargeDirection()
        {
            var kit = Kit();
            Enemy(new Vector3(0, 1, 0));
            Assert.IsTrue(kit.TryCharge(new Vector3(0, 0, -2)));

            kit.Tick(0.1f);

            Assert.AreEqual(1, pushes.Count);
            AssertVector(new Vector3(0, 0, -TestDefinitions.PushDistance), pushes[0].displacement);
        }

        [Test]
        public void NotCharging_DoesNotPush()
        {
            var kit = Kit();
            Enemy(new Vector3(1, 0, 0));

            kit.Tick(0.1f);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(float.NaN);
            kit.Tick(0f);

            Assert.AreEqual(0, pushes.Count);
        }

        [Test]
        public void ZeroDamage_KeepsHealth()
        {
            var kit = Kit(chargeDamage: 0);
            var enemy = Enemy(new Vector3(1, 0, 0));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.1f);

            Assert.AreEqual(1, pushes.Count);
            Assert.AreEqual(TestDefinitions.MaxHealth, enemy.CurrentHealth);
        }

        [Test]
        public void PositiveDamage_IsSkillDamageAndDoesNotChargeGauge()
        {
            var kit = Kit(chargeDamage: 20);
            var enemy = Enemy(new Vector3(1, 0, 0));
            var kinds = new List<DamageKind>();
            registry.UnitDamaged += (_, damage) =>
            {
                kinds.Add(damage.Kind);
                Assert.AreEqual(emberUnit, damage.Attacker);
            };
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.1f);

            Assert.AreEqual(TestDefinitions.MaxHealth - 20, enemy.CurrentHealth);
            CollectionAssert.AreEqual(new[] { DamageKind.Skill }, kinds);
            Assert.AreEqual(0, kit.Hero.Gauge.Current);
        }

        [Test]
        public void EmberChargeDamage_DoesNotChargeGauge_RifleStillDoes()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(1, 0, 0));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.1f);

            Assert.AreEqual(TestDefinitions.MaxHealth - TestDefinitions.ChargeDamage, enemy.CurrentHealth);
            Assert.AreEqual(0, kit.Hero.Gauge.Current);

            // 같은 엠버의 소총 피해는 찬다(게이지가 살아 있음을 확인).
            Assert.AreEqual(AttackHitResult.Applied, kit.Hero.Attack.ApplyHit(enemy, 1f));
            Assert.AreEqual(TestDefinitions.RifleDamage, kit.Hero.Gauge.Current);
        }

        [Test]
        public void InvincibleEnemy_IsPushedButTakesNoDamage()
        {
            var kit = Kit(chargeDamage: 20);
            var enemy = registry.Create(TestDefinitions.InvinciblePlayer(), Team.Enemy, new Vector3(1, 0, 0));
            Kill(enemy);
            Assert.IsTrue(registry.Revive(enemy));
            enemy.Position = new Vector3(1, 0, 0);
            Assert.IsTrue(enemy.IsInvincible);
            var health = enemy.CurrentHealth;
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.1f);

            Assert.AreEqual(1, pushes.Count);
            Assert.AreEqual(health, enemy.CurrentHealth);
        }

        // ---- 파괴 가능한 물체 ----

        [Test]
        public void EmberKit_IsChargeWithItsBreaker()
        {
            var kit = Kit();
            ICharge charge = kit;

            Assert.IsNotNull(kit.Breaker);
            Assert.AreSame(kit.Breaker, charge.Breaker);
        }

        [Test]
        public void Breaker_DuringCharge_BreaksManyRegardlessOfHealth_GaugeUnchanged()
        {
            var kit = Kit();
            var first = new Destructible(10000);
            var second = new Destructible(50);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.1f);

            Assert.IsTrue(kit.Breaker.TryBreak(first));
            Assert.IsTrue(kit.Breaker.TryBreak(second));
            Assert.IsFalse(kit.Breaker.TryBreak(second));

            Assert.IsTrue(first.IsBroken);
            Assert.IsTrue(second.IsBroken);
            Assert.IsTrue(kit.IsCharging);
            Assert.AreEqual(0, kit.Hero.Gauge.Current);
        }

        [Test]
        public void Breaker_NotCharging_DoesNotBreak()
        {
            var kit = Kit();
            var crate = new Destructible(50);

            Assert.IsFalse(kit.Breaker.TryBreak(crate));

            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(TestDefinitions.ChargeDuration);
            kit.Tick(0.1f);
            Assert.IsFalse(kit.Breaker.TryBreak(crate));
            Assert.IsFalse(crate.IsBroken);
        }

        [Test]
        public void Breaker_LastTickOfCharge_StillBreaksBeforeThatStepMoves()
        {
            var kit = Kit();
            var crate = new Destructible(50);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            // 지속이 이 Tick에 끝나도 남은 이동이 있다. 그 이동을 하기 전에 부술 수 있어야 막히지 않는다.
            kit.Tick(TestDefinitions.ChargeDuration);
            Assert.IsFalse(kit.IsCharging);
            Assert.AreNotEqual(Vector3.Zero, kit.ChargeStep);

            Assert.IsTrue(kit.Breaker.TryBreak(crate));
        }

        [Test]
        public void Breaker_EmberDownedDuringCharge_DoesNotBreak()
        {
            var kit = Kit();
            var crate = new Destructible(50);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            Kill(emberUnit);

            Assert.IsFalse(kit.Breaker.TryBreak(crate));
            Assert.IsFalse(crate.IsBroken);
        }

        // ---- 쓰러짐 ----

        [Test]
        public void EmberDowned_EndsChargeImmediately()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0, 0, 5));
            var ended = 0;
            kit.Hero.Abilities.Get(AbilitySlot.Skill1).Ended += _ => ended++;
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            Kill(emberUnit);

            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(1, ended);
            Assert.AreEqual(kit.Hero.MoveSpeedMultiplier, kit.EffectiveMoveSpeedMultiplier);

            enemy.Position = new Vector3(0, 0, 1);
            kit.Tick(0.1f);
            Assert.AreEqual(0, pushes.Count);
            Assert.AreEqual(1, ended);
        }

        [Test]
        public void EmberDownedDuringHornCall_EffectiveMultiplierReturnsToHornValue()
        {
            var kit = Kit();
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            Kill(emberUnit);

            Assert.AreEqual(TestDefinitions.HornCallMoveSpeedMultiplier, kit.EffectiveMoveSpeedMultiplier);
        }

        [Test]
        public void EmberRemoved_EndsChargeImmediately()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            emberUnit.Remove();

            Assert.IsFalse(kit.IsCharging);
        }

        // ---- 방울 호령과 겹칠 때 ----

        [Test]
        public void HornCallStartedDuringCharge_AfterChargeEffectiveIsHornValue()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            // 공용 간격이 0이라 돌진 중에도 호령을 쓸 수 있다.
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            Assert.AreEqual(0f, kit.EffectiveMoveSpeedMultiplier);
            Assert.AreEqual(TestDefinitions.HornCallMoveSpeedMultiplier, kit.Hero.MoveSpeedMultiplier);

            kit.Tick(TestDefinitions.ChargeDuration);

            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(TestDefinitions.HornCallMoveSpeedMultiplier, kit.EffectiveMoveSpeedMultiplier);

            kit.Tick(TestDefinitions.HornCallDuration);
            Assert.AreEqual(1f, kit.EffectiveMoveSpeedMultiplier);
        }

        [Test]
        public void HornCallEndedDuringCharge_AfterChargeEffectiveIsExactlyOne()
        {
            var kit = Kit();
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            kit.Tick(5f);
            kit.Tick(0.8f);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.3f);
            Assert.IsTrue(kit.IsCharging);
            Assert.IsFalse(kit.Hero.Abilities.Get(AbilitySlot.Skill2).IsActive);
            Assert.AreEqual(0f, kit.EffectiveMoveSpeedMultiplier);
            Assert.AreEqual(1f, kit.Hero.MoveSpeedMultiplier);

            kit.Tick(0.2f);
            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(1f, kit.EffectiveMoveSpeedMultiplier);
        }
    }
}
