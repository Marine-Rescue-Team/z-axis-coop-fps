using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>플레이 중 수치 조정(#158): 정의를 바꿔 끼워도 진행 상태는 남고, 새 값이 정해진 때부터 쓰인다.</summary>
    public class EmberKitSetDefinitionTests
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

        // 기본은 TestDefinitions의 엠버 수치. 바꿀 값만 넘긴다.
        private static EmberKitDefinition Definition(int ultimateMax = TestDefinitions.EmberUltimateMax,
            float sharedGap = TestDefinitions.EmberSharedGap, float chargeCooldown = TestDefinitions.ChargeCooldown,
            float chargeDuration = TestDefinitions.ChargeDuration, float chargeSpeed = TestDefinitions.ChargeSpeed,
            float pushDistance = TestDefinitions.PushDistance,
            float frenzyDamageMultiplier = TestDefinitions.FrenzyDamageMultiplier,
            float frenzyFireRateMultiplier = TestDefinitions.FrenzyFireRateMultiplier,
            float hornCallMoveSpeedMultiplier = TestDefinitions.HornCallMoveSpeedMultiplier,
            float hornCallReloadSpeedMultiplier = TestDefinitions.HornCallReloadSpeedMultiplier,
            float crateHitPause = TestDefinitions.ChargeCrateHitPause)
        {
            return new EmberKitDefinition(ultimateMax, sharedGap,
                new AbilityDefinition(chargeCooldown, chargeDuration), chargeSpeed, TestDefinitions.ChargeHitRadius,
                pushDistance, TestDefinitions.PushDuration, TestDefinitions.ChargeDamage,
                new AbilityDefinition(TestDefinitions.FrenzyCooldown, TestDefinitions.FrenzyDuration),
                frenzyDamageMultiplier, frenzyFireRateMultiplier, false,
                new AbilityDefinition(TestDefinitions.HornCallCooldown, TestDefinitions.HornCallDuration),
                hornCallMoveSpeedMultiplier, hornCallReloadSpeedMultiplier, TestDefinitions.HornCallRadius,
                chargeCrateHitPause: crateHitPause);
        }

        private EmberKit Kit(EmberKitDefinition definition = null)
        {
            var kit = new EmberKit(registry, emberUnit, TestDefinitions.Rifle(), definition ?? Definition(),
                () => heroes);
            heroes.Add(kit.Hero);
            kit.ChargePushed += (target, displacement) => pushes.Add((target, displacement));
            return kit;
        }

        private Unit Enemy(Vector3 position)
        {
            return registry.Create(TestDefinitions.Boss(), Team.Enemy, position);
        }

        // 돌진이 끝날 때까지 dt씩 흘려 그동안의 돌진 이동 합을 돌려준다.
        private static float RunCharge(EmberKit kit, float dt)
        {
            var distance = 0f;
            for (var i = 0; i < 10000 && kit.IsCharging; i++)
            {
                kit.Tick(dt);
                distance += kit.ChargeStep.Length();
            }

            return distance;
        }

        private static void FillGauge(EmberKit kit)
        {
            var gauge = kit.Hero.Gauge;
            gauge.Charge(new DamageInfo(gauge.Max, DamageKind.NormalAttack, kit.Hero.Unit));
        }

        [Test]
        public void SetDefinition_Null_Throws()
        {
            var kit = Kit();
            Assert.Throws<ArgumentNullException>(() => kit.SetDefinition(null));
            Assert.Throws<ArgumentNullException>(() => kit.Hero.Attack.SetDefinition(null));
        }

        [Test]
        public void SetDefinition_NextCharge_UsesNewSpeedAndDuration()
        {
            var kit = Kit();
            var changed = Definition(chargeSpeed: 10f, chargeDuration: 0.5f);

            kit.SetDefinition(changed);

            Assert.AreSame(changed, kit.Definition);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            Assert.AreEqual(10f * 0.5f, RunCharge(kit, 0.05f), 1e-4f);
        }

        [Test]
        public void SetDefinition_DuringCharge_KeepsRemainingDuration_AndUsesNewSpeedForTheRest()
        {
            var kit = Kit();
            var ability = kit.Hero.Abilities.Get(AbilitySlot.Skill1);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.1f);
            var remaining = ability.ActiveRemaining;

            Assert.DoesNotThrow(() => kit.SetDefinition(Definition(chargeSpeed: 10f, chargeDuration: 2f)));

            Assert.IsTrue(kit.IsCharging);
            Assert.AreEqual(remaining, ability.ActiveRemaining);
            Assert.AreEqual(10f * remaining, RunCharge(kit, 0.05f), 1e-4f);
            Assert.IsFalse(kit.IsCharging);
        }

        [Test]
        public void SetDefinition_DuringCharge_KeepsCarriedEnemy_AndPushesByNewDistance()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0f, 0f, 1f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.1f);
            CollectionAssert.AreEqual(new[] { enemy }, kit.Carried);
            var health = enemy.CurrentHealth;

            kit.SetDefinition(Definition(pushDistance: 6f));

            CollectionAssert.AreEqual(new[] { enemy }, kit.Carried);
            Assert.IsTrue(enemy.IsHeld);
            Assert.AreEqual(health, enemy.CurrentHealth);
            RunCharge(kit, 0.05f);
            kit.FinishCarry();
            Assert.AreEqual(1, pushes.Count);
            Assert.AreSame(enemy, pushes[0].target);
            Assert.AreEqual(6f, pushes[0].displacement.Length(), 1e-4f);
        }

        [Test]
        public void SetDefinition_CrateHitPause_ShortensNextChargeByNewPause()
        {
            var kit = Kit();
            kit.SetDefinition(Definition(crateHitPause: 0.1f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);
            var moved = kit.ChargeStep.Length();

            // 이 Tick의 이동 끝에서 닿았다. 멈춤 0.1초는 다음 Tick들에서 빠진다.
            Assert.IsTrue(kit.Breaker.TryBreak(new Destructible(50), moved));
            var total = moved + RunCharge(kit, 0.05f);

            Assert.AreEqual(TestDefinitions.ChargeSpeed * (TestDefinitions.ChargeDuration - 0.1f), total, 1e-4f);
        }

        [Test]
        public void SetDefinition_BetweenTickAndBreak_DoesNotCorruptTheStep()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.1f);

            kit.SetDefinition(Definition(chargeSpeed: 5f, crateHitPause: 0.02f));
            Assert.IsTrue(kit.Breaker.TryBreak(new Destructible(50), 0.5f));

            // 이 Tick은 20m/s로 2m를 셈했다. 0.5m에서 닿아 0.02초 멈추고, 남은 0.055초는 같은 속도로 간다.
            Assert.AreEqual(0.5f + 0.055f * TestDefinitions.ChargeSpeed, kit.ChargeStep.Length(), 1e-4f);
            Assert.DoesNotThrow(() => RunCharge(kit, 0.05f));
        }

        [Test]
        public void SetDefinition_Cooldown_ClampsRemaining_AndNextUseCountsNewValue()
        {
            var kit = Kit();
            var ability = kit.Hero.Abilities.Get(AbilitySlot.Skill1);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            RunCharge(kit, 0.05f);
            kit.Tick(1f);
            Assert.AreEqual(TestDefinitions.ChargeCooldown - 1f, ability.CooldownRemaining, 1e-4f);

            // 늘리면 세던 시간은 그대로다.
            kit.SetDefinition(Definition(chargeCooldown: 20f));
            Assert.AreEqual(TestDefinitions.ChargeCooldown - 1f, ability.CooldownRemaining, 1e-4f);
            Assert.IsFalse(ability.IsReady);

            // 남은 시간보다 짧게 줄이면 새 값까지만 남는다.
            kit.SetDefinition(Definition(chargeCooldown: 2f));
            Assert.AreEqual(2f, ability.CooldownRemaining);

            kit.Tick(2f);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            RunCharge(kit, 0.05f);
            Assert.AreEqual(2f, ability.CooldownRemaining);
        }

        [Test]
        public void SetDefinition_WhileActive_CooldownIsNewFullValue()
        {
            var kit = Kit();
            var ability = kit.Hero.Abilities.Get(AbilitySlot.Skill1);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            kit.SetDefinition(Definition(chargeCooldown: 3f));

            Assert.IsTrue(ability.IsActive);
            Assert.AreEqual(3f, ability.CooldownRemaining);
            RunCharge(kit, 0.05f);
            Assert.AreEqual(3f, ability.CooldownRemaining);
        }

        [Test]
        public void SetDefinition_KeepsHealthGaugeAndActiveEffects()
        {
            var kit = Kit();
            emberUnit.TakeDamage(new DamageInfo(40, DamageKind.NormalAttack));
            kit.Hero.Gauge.Charge(new DamageInfo(123, DamageKind.NormalAttack, emberUnit));
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            kit.Tick(1f);
            var hornCall = kit.Hero.Abilities.Get(AbilitySlot.Skill2);
            var hornCallRemaining = hornCall.ActiveRemaining;
            var gauge = kit.Hero.Gauge.Current;

            kit.SetDefinition(Definition(chargeSpeed: 30f, pushDistance: 1f));

            Assert.AreEqual(TestDefinitions.MaxHealth - 40, emberUnit.CurrentHealth);
            Assert.AreEqual(gauge, kit.Hero.Gauge.Current);
            Assert.IsTrue(hornCall.IsActive);
            Assert.AreEqual(hornCallRemaining, hornCall.ActiveRemaining);
            CollectionAssert.AreEqual(new[] { kit.Hero }, kit.HornCallTargets);
            Assert.AreEqual(TestDefinitions.HornCallMoveSpeedMultiplier, kit.Hero.MoveSpeedMultiplier);
        }

        [Test]
        public void SetDefinition_DuringFrenzy_RevertsByAppliedMultipliers_NextFrenzyUsesNew()
        {
            var kit = Kit();
            var attack = kit.Hero.Attack;
            FillGauge(kit);
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Ultimate));
            Assert.AreEqual(TestDefinitions.FrenzyDamageMultiplier, attack.DamageMultiplier);

            kit.SetDefinition(Definition(frenzyDamageMultiplier: 2f, frenzyFireRateMultiplier: 3f));

            // 켜져 있는 폭주는 켤 때의 배율 그대로고, 끝나면 정확히 1로 돌아온다.
            Assert.AreEqual(TestDefinitions.FrenzyDamageMultiplier, attack.DamageMultiplier);
            kit.Tick(TestDefinitions.FrenzyDuration);
            Assert.AreEqual(1f, attack.DamageMultiplier);
            Assert.AreEqual(1f, attack.FireRateMultiplier);
            Assert.AreEqual(0, attack.AmmoFreeCount);

            FillGauge(kit);
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Ultimate));
            Assert.AreEqual(2f, attack.DamageMultiplier);
            Assert.AreEqual(3f, attack.FireRateMultiplier);
        }

        [Test]
        public void SetDefinition_DuringHornCall_RevertsByAppliedMultipliers()
        {
            var kit = Kit();
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));

            kit.SetDefinition(Definition(hornCallMoveSpeedMultiplier: 2f, hornCallReloadSpeedMultiplier: 4f));
            kit.Tick(TestDefinitions.HornCallDuration);

            Assert.AreEqual(1f, kit.Hero.MoveSpeedMultiplier);
            Assert.AreEqual(1f, kit.Hero.Attack.ReloadSpeedMultiplier);
        }

        [Test]
        public void SetDefinition_UltimateMaxAndSharedGap()
        {
            var kit = Kit(Definition(sharedGap: 1f));
            var gauge = kit.Hero.Gauge;
            gauge.Charge(new DamageInfo(500, DamageKind.NormalAttack, emberUnit));
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            Assert.AreEqual(1f, kit.Hero.Abilities.SharedGapRemaining);

            kit.SetDefinition(Definition(ultimateMax: 1000, sharedGap: 0.25f));
            Assert.AreEqual(500, gauge.Current);
            Assert.AreEqual(1000, gauge.Max);
            Assert.AreEqual(0.25f, kit.Hero.Abilities.SharedGap);
            Assert.AreEqual(0.25f, kit.Hero.Abilities.SharedGapRemaining);

            // 지금 값보다 낮추면 가득 찬 것이 된다.
            kit.SetDefinition(Definition(ultimateMax: 300));
            Assert.AreEqual(300, gauge.Current);
            Assert.IsTrue(gauge.IsFull);
        }

        [Test]
        public void AttackSetDefinition_KeepsProgress_ClampsAmmo_UsesNewDamage()
        {
            var kit = Kit();
            var attack = kit.Hero.Attack;
            var enemy = Enemy(new Vector3(0f, 0f, 5f));
            Assert.IsTrue(attack.TryFire());
            Assert.AreEqual(TestDefinitions.RifleMagazineSize - 1, attack.Ammo);

            // 탄창을 늘리면 남은 탄은 그대로, 피해는 다음 명중부터 새 값.
            attack.SetDefinition(new AttackDefinition(40, 0.5f, 60f, 50, 1f));
            Assert.AreEqual(TestDefinitions.RifleMagazineSize - 1, attack.Ammo);
            Assert.AreEqual(AttackHitResult.Applied, attack.ApplyHit(enemy, 5f));
            Assert.AreEqual(TestDefinitions.MaxHealth - 40, enemy.CurrentHealth);

            // 탄창을 남은 탄보다 줄이면 탄창 크기까지만 남는다.
            attack.SetDefinition(new AttackDefinition(40, 0.5f, 60f, 10, 1f));
            Assert.AreEqual(10, attack.Ammo);
        }

        [Test]
        public void AttackSetDefinition_DuringReload_KeepsReloading_AndFillsNewMagazine()
        {
            var kit = Kit();
            var attack = kit.Hero.Attack;
            Assert.IsTrue(attack.TryFire());
            Assert.IsTrue(attack.StartReload());
            attack.Tick(0.5f);

            attack.SetDefinition(new AttackDefinition(15, 0.125f, 60f, 45, 1f));

            // 남은 재장전 1.5초는 새 재장전 시간 1초까지만 남는다.
            Assert.IsTrue(attack.IsReloading);
            attack.Tick(1f);
            Assert.IsFalse(attack.IsReloading);
            Assert.AreEqual(45, attack.Ammo);
        }
    }
}
