using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class EmberKitTests
    {
        private UnitRegistry registry;
        private Unit emberUnit;
        private Unit enemy;
        private List<Hero> heroes;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            emberUnit = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            enemy = registry.Create(TestDefinitions.Boss(), Team.Enemy, new Vector3(0, 0, 10));
            heroes = new List<Hero>();
        }

        private EmberKit Kit(float sharedGap = TestDefinitions.EmberSharedGap, bool frenzyChargesGauge = false,
            float frenzyCooldown = TestDefinitions.FrenzyCooldown)
        {
            var kit = new EmberKit(registry, emberUnit, TestDefinitions.Rifle(),
                TestDefinitions.EmberKit(sharedGap, frenzyChargesGauge, frenzyCooldown: frenzyCooldown),
                () => heroes);
            heroes.Add(kit.Hero);
            return kit;
        }

        /// <summary>스킬 없는 아군 캐릭터를 만들어 후보 목록에 넣는다.</summary>
        private Hero Ally(Vector3 position, Team team = Team.Player)
        {
            var unit = registry.Create(TestDefinitions.Player(), team, position);
            var gauge = new UltimateGauge(registry, unit, 1);
            var hero = new Hero(unit, new Attack(unit, TestDefinitions.Rifle()), gauge,
                new AbilitySet(unit, gauge, null, null, null, 0f));
            heroes.Add(hero);
            return hero;
        }

        private static void FillGauge(Hero hero)
        {
            hero.Gauge.Charge(new DamageInfo(hero.Gauge.Max, DamageKind.NormalAttack, hero.Unit));
        }

        private static void Kill(Unit unit)
        {
            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.NormalAttack));
        }

        private static void UseFrenzy(EmberKit kit)
        {
            FillGauge(kit.Hero);
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Ultimate));
        }

        private static void AssertBaseMultipliers(Hero hero)
        {
            // 곱했다가 나눈 뒤 정확히 1로 돌아와야 한다. 오차 없이 비교한다.
            Assert.AreEqual(1f, hero.Attack.DamageMultiplier);
            Assert.AreEqual(1f, hero.Attack.FireRateMultiplier);
            Assert.AreEqual(1f, hero.Attack.ReloadSpeedMultiplier);
            Assert.AreEqual(1f, hero.MoveSpeedMultiplier);
        }

        // ---- 생성과 인자 검사 ----

        [Test]
        public void Constructor_BuildsEmberHero()
        {
            var kit = Kit();
            var hero = kit.Hero;

            Assert.AreEqual(emberUnit, hero.Unit);
            Assert.AreEqual(emberUnit, hero.Attack.Owner);
            Assert.AreEqual(TestDefinitions.RifleDamage, hero.Attack.Definition.Damage);
            Assert.AreEqual(TestDefinitions.EmberUltimateMax, hero.Gauge.Max);
            Assert.AreEqual(0, hero.Gauge.Current);
            Assert.AreEqual(TestDefinitions.ChargeDuration,
                hero.Abilities.Get(AbilitySlot.Skill1).Definition.Duration);
            Assert.AreEqual(TestDefinitions.HornCallDuration,
                hero.Abilities.Get(AbilitySlot.Skill2).Definition.Duration);
            Assert.AreEqual(TestDefinitions.FrenzyDuration,
                hero.Abilities.Get(AbilitySlot.Ultimate).Definition.Duration);
            Assert.AreEqual(TestDefinitions.EmberSharedGap, hero.Abilities.SharedGap);
            AssertBaseMultipliers(hero);
        }

        [Test]
        public void Constructor_InvalidArguments_Throw()
        {
            var rifle = TestDefinitions.Rifle();
            var definition = TestDefinitions.EmberKit();
            Func<IEnumerable<Hero>> none = () => heroes;

            Assert.Throws<ArgumentNullException>(() => new EmberKit(null, emberUnit, rifle, definition, none));
            Assert.Throws<ArgumentNullException>(() => new EmberKit(registry, null, rifle, definition, none));
            Assert.Throws<ArgumentNullException>(() => new EmberKit(registry, emberUnit, null, definition, none));
            Assert.Throws<ArgumentNullException>(() => new EmberKit(registry, emberUnit, rifle, null, none));
            Assert.Throws<ArgumentNullException>(() => new EmberKit(registry, emberUnit, rifle, definition, null));
        }

        [Test]
        public void Definition_InvalidArguments_Throw()
        {
            var ability = new AbilityDefinition(1f, 1f);

            EmberKitDefinition Make(int max = 1, float gap = 0f, AbilityDefinition charge = null,
                float chargeSpeed = 1f, float hitRadius = 0f, float pushDistance = 0f, float pushDuration = 0f,
                int chargeDamage = 0, AbilityDefinition frenzy = null, float frenzyDamage = 1f,
                float frenzyFireRate = 1f, AbilityDefinition hornCall = null, float hornMove = 1f,
                float hornReload = 1f, float radius = 0f, float wallStopAngle = 45f, float pushMaxAngle = 30f,
                int pushBlockedDamage = 10, float pushBlockedStun = 2f)
            {
                return new EmberKitDefinition(max, gap, charge ?? ability, chargeSpeed, hitRadius, pushDistance,
                    pushDuration, chargeDamage, frenzy ?? ability, frenzyDamage, frenzyFireRate, false,
                    hornCall ?? ability, hornMove, hornReload, radius, wallStopAngle, pushMaxAngle, pushBlockedDamage,
                    pushBlockedStun);
            }

            Assert.DoesNotThrow(() => Make(pushMaxAngle: 0f, pushBlockedDamage: 0, pushBlockedStun: 0f));
            Assert.DoesNotThrow(() => Make(pushMaxAngle: 90f));
            foreach (var bad in new[] { -1f, 90.5f, float.NaN, float.PositiveInfinity })
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => Make(pushMaxAngle: bad), "pushMaxAngle " + bad);
            }

            Assert.Throws<ArgumentOutOfRangeException>(() => Make(pushBlockedDamage: -1));
            foreach (var bad in new[] { -1f, float.NaN, float.PositiveInfinity })
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => Make(pushBlockedStun: bad), "pushBlockedStun " + bad);
            }

            // 새 인자를 주지 않으면 임시 기본값(30도, 10, 2초)이다.
            var defaults = new EmberKitDefinition(1, 0f, ability, 1f, 0f, 0f, 0f, 0, ability, 1f, 1f, false, ability,
                1f, 1f, 0f);
            Assert.AreEqual(30f, defaults.PushMaxAngle);
            Assert.AreEqual(10, defaults.PushBlockedDamage);
            Assert.AreEqual(2f, defaults.PushBlockedStunDuration);
            Assert.AreEqual(0.8f, defaults.CarrySideFactor);
            Assert.AreEqual(0.1f, defaults.CarrySmoothTime);
            Assert.AreEqual(0.03f, defaults.ChargeCrateHitPause);
            Assert.AreEqual(0f, new EmberKitDefinition(1, 0f, ability, 1f, 0f, 0f, 0f, 0, ability, 1f, 1f, false,
                ability, 1f, 1f, 0f, chargeCrateHitPause: 0f).ChargeCrateHitPause);
            Assert.DoesNotThrow(() => new EmberKitDefinition(1, 0f, ability, 1f, 0f, 0f, 0f, 0, ability, 1f, 1f, false,
                ability, 1f, 1f, 0f, carrySideFactor: 0f, carrySmoothTime: 0f));
            foreach (var bad in new[] { -1f, float.NaN, float.PositiveInfinity })
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => new EmberKitDefinition(1, 0f, ability, 1f, 0f, 0f,
                    0f, 0, ability, 1f, 1f, false, ability, 1f, 1f, 0f, carrySideFactor: bad), "carrySideFactor " + bad);
                Assert.Throws<ArgumentOutOfRangeException>(() => new EmberKitDefinition(1, 0f, ability, 1f, 0f, 0f,
                    0f, 0, ability, 1f, 1f, false, ability, 1f, 1f, 0f, carrySmoothTime: bad), "carrySmoothTime " + bad);
                Assert.Throws<ArgumentOutOfRangeException>(() => new EmberKitDefinition(1, 0f, ability, 1f, 0f, 0f,
                    0f, 0, ability, 1f, 1f, false, ability, 1f, 1f, 0f, chargeCrateHitPause: bad),
                    "chargeCrateHitPause " + bad);
            }

            Assert.DoesNotThrow(() => Make());
            Assert.DoesNotThrow(() => Make(wallStopAngle: 0f));
            Assert.DoesNotThrow(() => Make(wallStopAngle: 90f));
            foreach (var bad in new[] { -1f, 90.5f, float.NaN, float.PositiveInfinity })
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => Make(wallStopAngle: bad), "wallStopAngle " + bad);
            }
            Assert.Throws<ArgumentOutOfRangeException>(() => Make(max: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => Make(chargeDamage: -1));
            Assert.Throws<ArgumentNullException>(() => new EmberKitDefinition(1, 0f, null, 1f, 0f, 0f, 0f, 0,
                ability, 1f, 1f, false, ability, 1f, 1f, 0f));
            Assert.Throws<ArgumentNullException>(() => new EmberKitDefinition(1, 0f, ability, 1f, 0f, 0f, 0f, 0,
                null, 1f, 1f, false, ability, 1f, 1f, 0f));
            Assert.Throws<ArgumentNullException>(() => new EmberKitDefinition(1, 0f, ability, 1f, 0f, 0f, 0f, 0,
                ability, 1f, 1f, false, null, 1f, 1f, 0f));

            foreach (var bad in new[] { -1f, float.NaN, float.PositiveInfinity })
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => Make(gap: bad), "gap " + bad);
                Assert.Throws<ArgumentOutOfRangeException>(() => Make(hitRadius: bad), "hitRadius " + bad);
                Assert.Throws<ArgumentOutOfRangeException>(() => Make(pushDistance: bad), "pushDistance " + bad);
                Assert.Throws<ArgumentOutOfRangeException>(() => Make(pushDuration: bad), "pushDuration " + bad);
                Assert.Throws<ArgumentOutOfRangeException>(() => Make(radius: bad), "radius " + bad);
            }

            foreach (var bad in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => Make(chargeSpeed: bad), "chargeSpeed " + bad);
                Assert.Throws<ArgumentOutOfRangeException>(() => Make(frenzyDamage: bad), "frenzyDamage " + bad);
                Assert.Throws<ArgumentOutOfRangeException>(() => Make(frenzyFireRate: bad), "frenzyFireRate " + bad);
                Assert.Throws<ArgumentOutOfRangeException>(() => Make(hornMove: bad), "hornMove " + bad);
                Assert.Throws<ArgumentOutOfRangeException>(() => Make(hornReload: bad), "hornReload " + bad);
            }
        }

        [Test]
        public void Hero_MismatchedParts_Throw()
        {
            var a = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var b = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var attackA = new Attack(a, TestDefinitions.Rifle());
            var attackB = new Attack(b, TestDefinitions.Rifle());
            var gaugeA = new UltimateGauge(registry, a, 1);
            var gaugeA2 = new UltimateGauge(registry, a, 1);
            var gaugeB = new UltimateGauge(registry, b, 1);
            var setA = new AbilitySet(a, gaugeA, null, null, null, 0f);
            var setA2 = new AbilitySet(a, gaugeA2, null, null, null, 0f);
            var setB = new AbilitySet(b, gaugeB, null, null, null, 0f);

            Assert.DoesNotThrow(() => new Hero(a, attackA, gaugeA, setA));
            Assert.Throws<ArgumentNullException>(() => new Hero(null, attackA, gaugeA, setA));
            Assert.Throws<ArgumentNullException>(() => new Hero(a, null, gaugeA, setA));
            Assert.Throws<ArgumentNullException>(() => new Hero(a, attackA, null, setA));
            Assert.Throws<ArgumentNullException>(() => new Hero(a, attackA, gaugeA, null));
            Assert.Throws<ArgumentException>(() => new Hero(a, attackB, gaugeA, setA));
            Assert.Throws<ArgumentException>(() => new Hero(a, attackA, gaugeB, setA));
            Assert.Throws<ArgumentException>(() => new Hero(a, attackA, gaugeA, setB));
            Assert.Throws<ArgumentException>(() => new Hero(a, attackA, gaugeA, setA2));
        }

        [Test]
        public void Hero_MoveSpeedMultiplier_DefaultsToOneAndRejectsInvalid()
        {
            var hero = Ally(Vector3.Zero);

            Assert.AreEqual(1f, hero.MoveSpeedMultiplier);
            hero.MoveSpeedMultiplier = 1.3f;
            Assert.AreEqual(1.3f, hero.MoveSpeedMultiplier);
            foreach (var bad in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => hero.MoveSpeedMultiplier = bad, "value " + bad);
            }

            Assert.AreEqual(1.3f, hero.MoveSpeedMultiplier);
        }

        // ---- 게이지 ----

        [Test]
        public void Gauge_ChargesFromEmberRifleHits()
        {
            var kit = Kit();
            var attack = kit.Hero.Attack;

            Assert.IsTrue(attack.TryFire());
            Assert.AreEqual(AttackHitResult.Applied, attack.ApplyHit(enemy, 10f));

            Assert.AreEqual(TestDefinitions.RifleDamage, kit.Hero.Gauge.Current);
        }

        // ---- 붉은 코 폭주 ----

        [Test]
        public void Frenzy_NotFull_CannotBeUsed()
        {
            var kit = Kit();
            kit.Hero.Gauge.Charge(new DamageInfo(TestDefinitions.EmberUltimateMax - 1, DamageKind.NormalAttack,
                emberUnit));

            Assert.IsFalse(kit.Hero.Abilities.TryUse(AbilitySlot.Ultimate));
            AssertBaseMultipliers(kit.Hero);
        }

        [Test]
        public void Frenzy_RaisesDamageAndFireRateUntilItEnds()
        {
            var kit = Kit();
            var attack = kit.Hero.Attack;

            UseFrenzy(kit);

            Assert.AreEqual(0, kit.Hero.Gauge.Current);
            Assert.AreEqual(TestDefinitions.FrenzyDamageMultiplier, attack.DamageMultiplier);
            Assert.AreEqual(TestDefinitions.FrenzyFireRateMultiplier, attack.FireRateMultiplier);
            Assert.AreEqual(1f, attack.ReloadSpeedMultiplier);
            Assert.AreEqual(1f, kit.Hero.MoveSpeedMultiplier);

            // 실제 피해도 오른다: 15 × 1.3 = 19.5 → 20.
            Assert.IsTrue(attack.TryFire());
            attack.ApplyHit(enemy, 10f);
            Assert.AreEqual(TestDefinitions.MaxHealth - 20, enemy.CurrentHealth);

            kit.Tick(TestDefinitions.FrenzyDuration - 0.5f);
            Assert.AreEqual(TestDefinitions.FrenzyDamageMultiplier, attack.DamageMultiplier);

            kit.Tick(0.5f);
            AssertBaseMultipliers(kit.Hero);
        }

        [Test]
        public void Frenzy_DoesNotAffectAllies()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(1, 0, 0));

            UseFrenzy(kit);

            AssertBaseMultipliers(ally);
        }

        [Test]
        public void Frenzy_GaugeDoesNotChargeDuringIt_ByDefault()
        {
            var kit = Kit();
            var attack = kit.Hero.Attack;
            UseFrenzy(kit);

            Assert.IsTrue(attack.TryFire());
            attack.ApplyHit(enemy, 10f);
            Assert.AreEqual(0, kit.Hero.Gauge.Current);
            Assert.IsTrue(kit.Hero.Gauge.ChargeBlocked);

            kit.Tick(TestDefinitions.FrenzyDuration);
            Assert.IsFalse(kit.Hero.Gauge.ChargeBlocked);

            attack.Tick(attack.Definition.FireInterval);
            Assert.IsTrue(attack.TryFire());
            attack.ApplyHit(enemy, 10f);
            Assert.AreEqual(TestDefinitions.RifleDamage, kit.Hero.Gauge.Current);
        }

        // ---- 궁극기 게이지 자동 충전 (#126) ----

        [Test]
        public void Tick_AutoChargesFivePerSecond_UpToEmberMax()
        {
            var kit = Kit();
            var gauge = kit.Hero.Gauge;

            for (var i = 0; i < 600; i++)
            {
                kit.Tick(1f / 60f);
            }

            Assert.AreEqual(50, gauge.Current);

            // 엠버 최대치 4300은 860초.
            kit.Tick(TestDefinitions.EmberUltimateMax / 5f);
            Assert.AreEqual(TestDefinitions.EmberUltimateMax, gauge.Current);
            Assert.IsTrue(kit.Hero.Abilities.CanUse(AbilitySlot.Ultimate));
        }

        [Test]
        public void Frenzy_NoAutoChargeDuringIt_RestartsFromZeroAfter()
        {
            var kit = Kit();
            var gauge = kit.Hero.Gauge;
            UseFrenzy(kit);
            Assert.AreEqual(0, gauge.Current);

            // 폭주 8초를 60fps로 흘린다. 효과 중에는 차지 않는다.
            var frames = (int)Math.Round(TestDefinitions.FrenzyDuration * 60f);
            for (var i = 0; i < frames - 1; i++)
            {
                kit.Tick(1f / 60f);
                Assert.AreEqual(0, gauge.Current);
            }

            Assert.IsTrue(kit.Hero.Abilities.Get(AbilitySlot.Ultimate).IsActive);
            kit.Tick(1f / 30f); // 이 Tick 안에서 폭주가 끝난다
            Assert.IsFalse(kit.Hero.Abilities.Get(AbilitySlot.Ultimate).IsActive);
            Assert.AreEqual(0, gauge.Current);

            // 끝난 뒤에는 0부터 초당 5.
            for (var i = 0; i < 60; i++)
            {
                kit.Tick(1f / 60f);
            }

            Assert.AreEqual(5, gauge.Current);
        }

        [Test]
        public void Frenzy_EndedByDowned_NoAutoChargeUntilRevive()
        {
            var kit = Kit();
            var gauge = kit.Hero.Gauge;
            UseFrenzy(kit);
            kit.Tick(1f);

            Kill(emberUnit);
            Assert.IsFalse(gauge.ChargeBlocked);
            kit.Tick(5f);
            Assert.AreEqual(0, gauge.Current);

            registry.Tick(TestDefinitions.PlayerReviveDelay);
            Assert.AreEqual(UnitLifeState.Alive, emberUnit.State);
            kit.Tick(1f);
            Assert.AreEqual(5, gauge.Current);
        }

        [Test]
        public void Downed_NoAutoCharge_ReviveKeepsValue()
        {
            var kit = Kit();
            var gauge = kit.Hero.Gauge;
            kit.Tick(4f);
            Assert.AreEqual(20, gauge.Current);

            Kill(emberUnit);
            kit.Tick(5f);
            Assert.AreEqual(20, gauge.Current);

            registry.Tick(TestDefinitions.PlayerReviveDelay);
            Assert.AreEqual(20, gauge.Current);
            kit.Tick(1f);
            Assert.AreEqual(25, gauge.Current);
        }

        [Test]
        public void ChargeSkillDamage_AddsOnlyAutoCharge()
        {
            var kit = Kit();
            var gauge = kit.Hero.Gauge;
            enemy.Position = new Vector3(0, 0, 0.5f);

            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.2f);

            Assert.AreEqual(TestDefinitions.MaxHealth - TestDefinitions.ChargeDamage, enemy.CurrentHealth);
            Assert.AreEqual(1, gauge.Current);
        }

        [Test]
        public void Frenzy_GaugeChargesDuringIt_WhenFrenzyChargesGauge()
        {
            var kit = Kit(frenzyChargesGauge: true);
            var attack = kit.Hero.Attack;
            UseFrenzy(kit);

            Assert.IsFalse(kit.Hero.Gauge.ChargeBlocked);
            Assert.IsTrue(attack.TryFire());
            attack.ApplyHit(enemy, 10f);
            Assert.AreEqual(20, kit.Hero.Gauge.Current);
        }

        [Test]
        public void Frenzy_DamageIsTwenty_AndBackToFifteen_AcrossRepeatedUses()
        {
            var kit = Kit();
            var attack = kit.Hero.Attack;
            var gate = new Gate(Team.Enemy, 1000000);
            var amounts = new List<int>();
            gate.Damaged += (_, damage) => amounts.Add(damage.Amount);

            for (var i = 0; i < 20; i++)
            {
                attack.ApplyHit(gate, 10f);
                UseFrenzy(kit);
                attack.ApplyHit(gate, 10f);
                kit.Tick(TestDefinitions.FrenzyDuration);
            }

            attack.ApplyHit(gate, 10f);

            Assert.AreEqual(41, amounts.Count);
            for (var i = 0; i < amounts.Count; i++)
            {
                Assert.AreEqual(i % 2 == 0 ? TestDefinitions.RifleDamage : 20, amounts[i], "hit " + i);
            }
        }

        [Test]
        public void Frenzy_FiringDoesNotUseAmmo_UntilItEnds()
        {
            var kit = Kit();
            var attack = kit.Hero.Attack;
            Assert.IsTrue(attack.TryFire());
            Assert.AreEqual(TestDefinitions.RifleMagazineSize - 1, attack.Ammo);

            UseFrenzy(kit);
            Assert.AreEqual(1, attack.AmmoFreeCount);
            var shots = 0;
            for (var i = 0; i < 100; i++)
            {
                kit.Tick(0.05f);
                attack.Tick(0.05f);
                if (attack.TryFire())
                {
                    shots++;
                }
            }

            // 5초 동안 탄창(30발)보다 많이 쏴도 탄은 그대로다.
            Assert.That(shots, Is.GreaterThan(TestDefinitions.RifleMagazineSize));
            Assert.AreEqual(TestDefinitions.RifleMagazineSize - 1, attack.Ammo);
            Assert.IsFalse(attack.IsReloading);

            kit.Tick(TestDefinitions.FrenzyDuration);
            Assert.AreEqual(0, attack.AmmoFreeCount);
            attack.Tick(attack.Definition.FireInterval);
            Assert.IsTrue(attack.TryFire());
            Assert.AreEqual(TestDefinitions.RifleMagazineSize - 2, attack.Ammo);
        }

        [Test]
        public void Frenzy_StartedWithEmptyMagazine_FiresAtOnce_AndNeedsReloadAfter()
        {
            var kit = Kit();
            var attack = kit.Hero.Attack;
            while (attack.Ammo > 0)
            {
                attack.Tick(attack.Definition.FireInterval);
                Assert.IsTrue(attack.TryFire());
            }

            UseFrenzy(kit);

            // 빈 탄창이어도 바로 쏘고, 간격 중에 눌러도 재장전을 시작하지 않는다.
            attack.Tick(attack.Definition.FireInterval);
            Assert.IsTrue(attack.TryFire());
            Assert.IsFalse(attack.TryFire());
            Assert.IsFalse(attack.IsReloading);
            Assert.AreEqual(0, attack.Ammo);

            // 끝나면 다시 탄을 쓰므로, 빈 탄창으로 쏘려 하면 재장전을 시작한다.
            kit.Tick(TestDefinitions.FrenzyDuration);
            attack.Tick(attack.Definition.FireInterval);
            Assert.IsFalse(attack.TryFire());
            Assert.IsTrue(attack.IsReloading);
        }

        [Test]
        public void Frenzy_StartedWhileReloading_FiresAfterReloadWithoutUsingAmmo()
        {
            var kit = Kit();
            var attack = kit.Hero.Attack;
            Assert.IsTrue(attack.TryFire());
            Assert.IsTrue(attack.StartReload());

            UseFrenzy(kit);

            // 재장전은 끊기지 않고, 끝날 때까지는 쏘지 못한다.
            attack.Tick(attack.Definition.FireInterval);
            Assert.IsTrue(attack.IsReloading);
            Assert.IsFalse(attack.TryFire());

            attack.Tick(TestDefinitions.RifleReloadTime);
            Assert.IsFalse(attack.IsReloading);
            Assert.IsTrue(attack.TryFire());
            Assert.AreEqual(TestDefinitions.RifleMagazineSize, attack.Ammo);
        }

        // ---- 방울 호령 ----

        [Test]
        public void HornCall_RaisesMoveAndReloadOfTargets()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(5, 0, 0));

            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));

            foreach (var hero in new[] { kit.Hero, ally })
            {
                Assert.AreEqual(TestDefinitions.HornCallMoveSpeedMultiplier, hero.MoveSpeedMultiplier);
                Assert.AreEqual(TestDefinitions.HornCallReloadSpeedMultiplier, hero.Attack.ReloadSpeedMultiplier);
                Assert.AreEqual(1f, hero.Attack.DamageMultiplier);
                Assert.AreEqual(1f, hero.Attack.FireRateMultiplier);
            }

            Assert.AreEqual(0, kit.Hero.Gauge.Current);
        }

        [Test]
        public void HornCall_ShortensReload()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(5, 0, 0));
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            Assert.IsTrue(ally.Attack.TryFire());

            Assert.IsTrue(ally.Attack.StartReload());
            ally.Attack.Tick(TestDefinitions.RifleReloadTime / TestDefinitions.HornCallReloadSpeedMultiplier + 0.01f);

            Assert.IsFalse(ally.Attack.IsReloading);
        }

        [Test]
        public void HornCall_UsedDuringReload_SpeedsUpRemainingReload()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(5, 0, 0));
            Assert.IsTrue(ally.Attack.TryFire());
            Assert.IsTrue(ally.Attack.StartReload());

            // 재장전 2초 중 1초를 기본 속도로 진행한 뒤 방울 호령. 남은 1초는 1 / 1.3초(약 0.77초)에 끝난다.
            ally.Attack.Tick(1f);
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            var remaining = 1f / TestDefinitions.HornCallReloadSpeedMultiplier;

            ally.Attack.Tick(remaining - 0.01f);
            Assert.IsTrue(ally.Attack.IsReloading);

            ally.Attack.Tick(0.02f);
            Assert.IsFalse(ally.Attack.IsReloading);
            Assert.AreEqual(TestDefinitions.RifleMagazineSize, ally.Attack.Ammo);
        }

        [Test]
        public void HornCall_EndsDuringReload_RemainderAtNormalSpeed()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(5, 0, 0));
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));

            // 효과가 0.5초 남았을 때 재장전을 시작한다.
            kit.Tick(TestDefinitions.HornCallDuration - 0.5f);
            Assert.IsTrue(ally.Attack.TryFire());
            Assert.IsTrue(ally.Attack.StartReload());

            // 0.5초를 1.3배로 진행하면 기본 시간 0.65초가 줄어 1.35초가 남는다. 그 사이 효과가 끝난다.
            ally.Attack.Tick(0.5f);
            kit.Tick(0.5f);
            Assert.AreEqual(1f, ally.Attack.ReloadSpeedMultiplier);
            Assert.IsTrue(ally.Attack.IsReloading);

            var remaining = TestDefinitions.RifleReloadTime - 0.5f * TestDefinitions.HornCallReloadSpeedMultiplier;
            ally.Attack.Tick(remaining - 0.01f);
            Assert.IsTrue(ally.Attack.IsReloading);

            ally.Attack.Tick(0.02f);
            Assert.IsFalse(ally.Attack.IsReloading);
            Assert.AreEqual(TestDefinitions.RifleMagazineSize, ally.Attack.Ammo);
        }

        [Test]
        public void HornCall_TargetsAliveSameTeamHeroesInRadiusIncludingEmber()
        {
            var kit = Kit();
            var inside = Ally(new Vector3(TestDefinitions.HornCallRadius, 0, 0));
            var outside = Ally(new Vector3(TestDefinitions.HornCallRadius + 0.1f, 0, 0));
            var downed = Ally(new Vector3(1, 0, 0));
            var removed = Ally(new Vector3(1, 0, 0));
            var enemyHero = Ally(new Vector3(1, 0, 0), Team.Enemy);
            Kill(downed.Unit);
            removed.Unit.Remove();

            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));

            CollectionAssert.AreEquivalent(new[] { kit.Hero, inside }, kit.HornCallTargets);
            Assert.AreEqual(TestDefinitions.HornCallMoveSpeedMultiplier, inside.MoveSpeedMultiplier);
            foreach (var hero in new[] { outside, downed, removed, enemyHero })
            {
                AssertBaseMultipliers(hero);
            }
        }

        [Test]
        public void HornCall_EmberMissingFromCandidates_StillTargetsEmberOnce()
        {
            var kit = new EmberKit(registry, emberUnit, TestDefinitions.Rifle(), TestDefinitions.EmberKit(),
                () => heroes);
            var ally = Ally(new Vector3(1, 0, 0));

            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));

            CollectionAssert.AreEquivalent(new[] { kit.Hero, ally }, kit.HornCallTargets);
            Assert.AreEqual(TestDefinitions.HornCallMoveSpeedMultiplier, kit.Hero.MoveSpeedMultiplier);
        }

        [Test]
        public void HornCall_Ends_RestoresOnlyStartTargets()
        {
            var kit = Kit();
            var near = Ally(new Vector3(5, 0, 0));
            var far = Ally(new Vector3(50, 0, 0));
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));

            // 도중에 가까운 아군은 멀어지고 쓰러지며, 먼 아군은 다가온다. 대상은 쓸 때 정한 그대로다.
            near.Unit.Position = new Vector3(100, 0, 0);
            Kill(near.Unit);
            far.Unit.Position = new Vector3(1, 0, 0);
            var lateAlly = Ally(new Vector3(1, 0, 0));
            far.MoveSpeedMultiplier = 2f;

            kit.Tick(TestDefinitions.HornCallDuration);

            AssertBaseMultipliers(kit.Hero);
            AssertBaseMultipliers(near);
            AssertBaseMultipliers(lateAlly);
            Assert.AreEqual(2f, far.MoveSpeedMultiplier);
            Assert.AreEqual(1f, far.Attack.ReloadSpeedMultiplier);
            Assert.AreEqual(0, kit.HornCallTargets.Count);
        }

        [Test]
        public void HornCall_ReadyCooldownAfterEffectEnds()
        {
            var kit = Kit();
            var abilities = kit.Hero.Abilities;
            var hornCall = abilities.Get(AbilitySlot.Skill2);
            Assert.IsTrue(abilities.TryUse(AbilitySlot.Skill2));

            // 효과가 켜져 있는 6초 동안은 재사용 대기가 흐르지 않는다.
            kit.Tick(TestDefinitions.HornCallDuration - 1f);
            Assert.IsTrue(hornCall.IsActive);
            Assert.AreEqual(TestDefinitions.HornCallCooldown, hornCall.CooldownRemaining);

            kit.Tick(1f);
            Assert.IsFalse(hornCall.IsActive);
            Assert.AreEqual(TestDefinitions.HornCallCooldown, hornCall.CooldownRemaining);
            Assert.IsFalse(abilities.TryUse(AbilitySlot.Skill2));

            // 끝난 순간부터 14초. 쓴 순간부터 셌다면 여기서(쓴 지 19초) 이미 쓸 수 있었다.
            kit.Tick(TestDefinitions.HornCallCooldown - 1f);
            Assert.IsFalse(abilities.TryUse(AbilitySlot.Skill2));

            kit.Tick(1f);
            Assert.AreEqual(0f, hornCall.CooldownRemaining);
            Assert.IsTrue(abilities.TryUse(AbilitySlot.Skill2));
        }

        [Test]
        public void HornCall_EmberDowned_StaysActive_CooldownStartsWhenEffectEnds()
        {
            var kit = Kit();
            var hornCall = kit.Hero.Abilities.Get(AbilitySlot.Skill2);
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            kit.Tick(1f);

            Kill(emberUnit);
            Assert.IsTrue(hornCall.IsActive);
            Assert.AreEqual(TestDefinitions.HornCallCooldown, hornCall.CooldownRemaining);

            // 쓴 뒤 6초에 끝나고, 그때부터 14초를 센다.
            kit.Tick(TestDefinitions.HornCallDuration - 1f);
            Assert.IsFalse(hornCall.IsActive);
            Assert.AreEqual(TestDefinitions.HornCallCooldown, hornCall.CooldownRemaining);

            Revive(emberUnit);
            kit.Tick(TestDefinitions.HornCallCooldown - 1f);
            Assert.IsFalse(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            kit.Tick(1f);
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
        }

        [Test]
        public void EmberDowned_CannotUseSkills()
        {
            var kit = Kit();
            FillGauge(kit.Hero);
            Kill(emberUnit);

            Assert.IsFalse(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            Assert.IsFalse(kit.Hero.Abilities.TryUse(AbilitySlot.Ultimate));
            AssertBaseMultipliers(kit.Hero);
            Assert.AreEqual(TestDefinitions.EmberUltimateMax, kit.Hero.Gauge.Current);
        }

        [Test]
        public void SharedGap_BlocksFrenzyRightAfterHornCall()
        {
            var kit = Kit(sharedGap: 0.5f);
            var abilities = kit.Hero.Abilities;
            FillGauge(kit.Hero);
            Assert.IsTrue(abilities.TryUse(AbilitySlot.Skill2));

            Assert.IsFalse(abilities.TryUse(AbilitySlot.Ultimate));
            Assert.AreEqual(1f, kit.Hero.Attack.DamageMultiplier);

            kit.Tick(0.5f);
            Assert.IsTrue(abilities.TryUse(AbilitySlot.Ultimate));
        }

        // ---- 쓰러짐과 효과 (기획서: 쓰러지면 본인에게 걸려 있던 효과는 모두 사라짐) ----

        private void Revive(Unit unit)
        {
            Assert.IsTrue(registry.Revive(unit));
        }

        /// <summary>엠버 무기의 피해가 기본(15)이고 발사 간격이 기본(FireInterval)인지 쏴서 확인한다.</summary>
        private void AssertBaseWeapon(Attack attack)
        {
            var gate = new Gate(Team.Enemy, 1000000);
            var amounts = new List<int>();
            gate.Damaged += (_, damage) => amounts.Add(damage.Amount);

            attack.Tick(10f);
            Assert.IsTrue(attack.TryFire());
            attack.ApplyHit(gate, 10f);
            CollectionAssert.AreEqual(new[] { TestDefinitions.RifleDamage }, amounts);

            // 폭주 연사(간격 / 1.5)만큼 지나도 아직 못 쏘고, 기본 간격이 지나야 쏜다.
            attack.Tick(TestDefinitions.RifleFireInterval / TestDefinitions.FrenzyFireRateMultiplier);
            Assert.IsFalse(attack.TryFire());
            attack.Tick(TestDefinitions.RifleFireInterval);
            Assert.IsTrue(attack.TryFire());
        }

        [Test]
        public void Frenzy_EmberDowned_EndsAtOnce()
        {
            var kit = Kit();
            var frenzy = kit.Hero.Abilities.Get(AbilitySlot.Ultimate);
            UseFrenzy(kit);
            var ended = 0;
            frenzy.Ended += _ => ended++;

            Kill(emberUnit);

            Assert.IsFalse(frenzy.IsActive);
            Assert.AreEqual(0f, frenzy.ActiveRemaining);
            Assert.AreEqual(1, ended);
            AssertBaseMultipliers(kit.Hero);
            Assert.AreEqual(0, kit.Hero.Attack.AmmoFreeCount);
            Assert.IsFalse(kit.Hero.Gauge.ChargeBlocked);
            Assert.AreEqual(0, kit.Hero.Gauge.Current);
            Assert.AreEqual(0, emberUnit.EffectCount);

            // 남은 지속 시간이 지나도 다시 끝나지 않는다.
            kit.Tick(TestDefinitions.FrenzyDuration);
            Assert.AreEqual(1, ended);
            AssertBaseMultipliers(kit.Hero);
            Assert.AreEqual(0, kit.Hero.Attack.AmmoFreeCount);
        }

        [Test]
        public void Frenzy_EmberDowned_GaugeValueKept()
        {
            var kit = Kit(frenzyChargesGauge: true);
            var attack = kit.Hero.Attack;
            UseFrenzy(kit);
            Assert.IsTrue(attack.TryFire());
            attack.ApplyHit(enemy, 10f);
            Assert.AreEqual(20, kit.Hero.Gauge.Current);

            Kill(emberUnit);
            Assert.AreEqual(20, kit.Hero.Gauge.Current);

            Revive(emberUnit);
            Assert.AreEqual(20, kit.Hero.Gauge.Current);
            Assert.IsFalse(kit.Hero.Gauge.ChargeBlocked);
        }

        [Test]
        public void Frenzy_DownedThenRevivedMidDuration_WeaponIsBase_AndExpiryDoesNotDivideAgain()
        {
            var kit = Kit();
            UseFrenzy(kit);
            kit.Tick(1f);

            Kill(emberUnit);
            kit.Tick(1f);
            Revive(emberUnit);

            // 부활해도 폭주는 돌아오지 않는다.
            Assert.IsFalse(kit.Hero.Abilities.Get(AbilitySlot.Ultimate).IsActive);
            AssertBaseMultipliers(kit.Hero);
            Assert.AreEqual(0, kit.Hero.Attack.AmmoFreeCount);

            // 원래 지속 시간이 끝날 때를 지나도 배율은 1 그대로다.
            kit.Tick(TestDefinitions.FrenzyDuration);
            AssertBaseMultipliers(kit.Hero);
            Assert.AreEqual(0, kit.Hero.Attack.AmmoFreeCount);
            AssertBaseWeapon(kit.Hero.Attack);

            // 탄도 다시 쓴다.
            Assert.AreEqual(TestDefinitions.RifleMagazineSize - 2, kit.Hero.Attack.Ammo);
        }

        [Test]
        public void Frenzy_EmberDowned_CooldownStartsFromThatMoment()
        {
            var kit = Kit(frenzyCooldown: 20f);
            var frenzy = kit.Hero.Abilities.Get(AbilitySlot.Ultimate);
            UseFrenzy(kit);
            kit.Tick(3f);
            Assert.IsTrue(frenzy.IsActive);
            Assert.AreEqual(20f, frenzy.CooldownRemaining);

            Kill(emberUnit);
            Assert.IsFalse(frenzy.IsActive);
            Assert.AreEqual(20f, frenzy.CooldownRemaining);

            kit.Tick(7f);
            Assert.AreEqual(13f, frenzy.CooldownRemaining);

            kit.Tick(13f);
            Assert.AreEqual(0f, frenzy.CooldownRemaining);
            Assert.IsTrue(frenzy.IsReady);
        }

        [Test]
        public void Frenzy_EndsByDuration_CooldownStartsAtEnd()
        {
            var kit = Kit(frenzyCooldown: 20f);
            var frenzy = kit.Hero.Abilities.Get(AbilitySlot.Ultimate);
            UseFrenzy(kit);

            kit.Tick(TestDefinitions.FrenzyDuration);
            Assert.IsFalse(frenzy.IsActive);
            Assert.AreEqual(20f, frenzy.CooldownRemaining);

            kit.Tick(19f);
            FillGauge(kit.Hero);
            Assert.IsFalse(kit.Hero.Abilities.TryUse(AbilitySlot.Ultimate));
            kit.Tick(1f);
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Ultimate));
        }

        [Test]
        public void Frenzy_EmberRemoved_EndsAtOnce()
        {
            var kit = Kit();
            var frenzy = kit.Hero.Abilities.Get(AbilitySlot.Ultimate);
            UseFrenzy(kit);

            emberUnit.Remove();

            Assert.IsFalse(frenzy.IsActive);
            AssertBaseMultipliers(kit.Hero);
            Assert.AreEqual(0, kit.Hero.Attack.AmmoFreeCount);
            Assert.IsFalse(kit.Hero.Gauge.ChargeBlocked);

            kit.Tick(TestDefinitions.FrenzyDuration);
            AssertBaseMultipliers(kit.Hero);
            Assert.AreEqual(0, kit.Hero.Attack.AmmoFreeCount);
        }

        [Test]
        public void Frenzy_UsedAgainAfterRevive_WorksNormally()
        {
            var kit = Kit();
            UseFrenzy(kit);
            Kill(emberUnit);
            Revive(emberUnit);

            UseFrenzy(kit);
            Assert.AreEqual(TestDefinitions.FrenzyDamageMultiplier, kit.Hero.Attack.DamageMultiplier);
            Assert.AreEqual(TestDefinitions.FrenzyFireRateMultiplier, kit.Hero.Attack.FireRateMultiplier);
            Assert.AreEqual(1, kit.Hero.Attack.AmmoFreeCount);
            Assert.IsTrue(kit.Hero.Gauge.ChargeBlocked);

            kit.Tick(TestDefinitions.FrenzyDuration);
            AssertBaseMultipliers(kit.Hero);
            Assert.AreEqual(0, kit.Hero.Attack.AmmoFreeCount);
            Assert.IsFalse(kit.Hero.Gauge.ChargeBlocked);
        }

        private static void AssertHornCallBuffed(Hero hero)
        {
            Assert.AreEqual(TestDefinitions.HornCallMoveSpeedMultiplier, hero.MoveSpeedMultiplier);
            Assert.AreEqual(TestDefinitions.HornCallReloadSpeedMultiplier, hero.Attack.ReloadSpeedMultiplier);
        }

        [Test]
        public void HornCall_EmberDowned_EndsOnlyEmbersBuff()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(5, 0, 0));
            var hornCall = kit.Hero.Abilities.Get(AbilitySlot.Skill2);
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            kit.Tick(1f);
            var cooldown = hornCall.CooldownRemaining;

            Kill(emberUnit);

            AssertBaseMultipliers(kit.Hero);
            AssertHornCallBuffed(ally);
            CollectionAssert.AreEqual(new[] { ally }, kit.HornCallTargets);
            Assert.IsTrue(hornCall.IsActive);
            Assert.AreEqual(cooldown, hornCall.CooldownRemaining);

            // 지속이 끝나면 아군만 되돌리고, 엠버는 다시 나누지 않는다.
            kit.Tick(TestDefinitions.HornCallDuration - 1f);
            Assert.IsFalse(hornCall.IsActive);
            AssertBaseMultipliers(kit.Hero);
            AssertBaseMultipliers(ally);
            Assert.AreEqual(0, kit.HornCallTargets.Count);
        }

        [Test]
        public void HornCall_AllyDowned_EndsOnlyThatAllysBuff()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(5, 0, 0));
            var other = Ally(new Vector3(-5, 0, 0));
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));

            Kill(ally.Unit);

            AssertBaseMultipliers(ally);
            AssertHornCallBuffed(kit.Hero);
            AssertHornCallBuffed(other);
            CollectionAssert.AreEquivalent(new[] { kit.Hero, other }, kit.HornCallTargets);

            // 지속 중에 부활해도 효과는 돌아오지 않고, 끝날 때 다시 나누지 않는다.
            Revive(ally.Unit);
            AssertBaseMultipliers(ally);

            kit.Tick(TestDefinitions.HornCallDuration);
            AssertBaseMultipliers(kit.Hero);
            AssertBaseMultipliers(ally);
            AssertBaseMultipliers(other);
            Assert.AreEqual(0, kit.HornCallTargets.Count);
        }

        [Test]
        public void HornCall_EmberRevivedMidDuration_BuffNotRestored_AndEndDoesNotDivideAgain()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(5, 0, 0));
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));

            Kill(emberUnit);
            kit.Tick(1f);
            Revive(emberUnit);

            AssertBaseMultipliers(kit.Hero);
            AssertHornCallBuffed(ally);
            CollectionAssert.DoesNotContain(kit.HornCallTargets, kit.Hero);

            kit.Tick(TestDefinitions.HornCallDuration);
            AssertBaseMultipliers(kit.Hero);
            AssertBaseMultipliers(ally);

            // 부활한 뒤 재장전은 기본 시간이 걸린다.
            var attack = kit.Hero.Attack;
            Assert.IsTrue(attack.TryFire());
            Assert.IsTrue(attack.StartReload());
            attack.Tick(TestDefinitions.RifleReloadTime / TestDefinitions.HornCallReloadSpeedMultiplier + 0.01f);
            Assert.IsTrue(attack.IsReloading);
            attack.Tick(TestDefinitions.RifleReloadTime);
            Assert.IsFalse(attack.IsReloading);
        }

        [Test]
        public void HornCall_TargetRemoved_EndsOnlyThatTargetsBuff()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(5, 0, 0));
            var other = Ally(new Vector3(-5, 0, 0));
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));

            ally.Unit.Remove();

            AssertBaseMultipliers(ally);
            AssertHornCallBuffed(kit.Hero);
            AssertHornCallBuffed(other);
            CollectionAssert.AreEquivalent(new[] { kit.Hero, other }, kit.HornCallTargets);

            kit.Tick(TestDefinitions.HornCallDuration);
            AssertBaseMultipliers(kit.Hero);
            AssertBaseMultipliers(ally);
            AssertBaseMultipliers(other);
        }

        // 빠지면 쓴 사람의 Kit이 더 흐르지 않으므로 아군에게 건 효과도 그 순간 끝난다(#295). 뒤에 Tick해도 다시 나누지 않는다.
        [Test]
        public void HornCall_EmberRemoved_EndsBuffOnEveryone()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(5, 0, 0));
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));

            emberUnit.Remove();

            AssertBaseMultipliers(kit.Hero);
            AssertBaseMultipliers(ally);

            kit.Tick(TestDefinitions.HornCallDuration);
            AssertBaseMultipliers(kit.Hero);
            AssertBaseMultipliers(ally);
        }

        [Test]
        public void HornCall_UsedAgainAfterRevive_WorksNormally()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(5, 0, 0));
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            Kill(emberUnit);
            Kill(ally.Unit);
            Revive(emberUnit);
            Revive(ally.Unit);
            ally.Unit.Position = new Vector3(5, 0, 0);
            emberUnit.Position = Vector3.Zero;

            kit.Tick(TestDefinitions.HornCallDuration);
            kit.Tick(TestDefinitions.HornCallCooldown);
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            AssertHornCallBuffed(kit.Hero);
            AssertHornCallBuffed(ally);

            kit.Tick(TestDefinitions.HornCallDuration);
            AssertBaseMultipliers(kit.Hero);
            AssertBaseMultipliers(ally);
        }

        [Test]
        public void EmberDowned_DuringFrenzyAndHornCall_AllOwnEffectsGone_ChargeCooldownKept()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(5, 0, 0));
            var abilities = kit.Hero.Abilities;
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(TestDefinitions.ChargeDuration);
            Assert.IsTrue(abilities.TryUse(AbilitySlot.Skill2));
            UseFrenzy(kit);
            var chargeCooldown = abilities.Get(AbilitySlot.Skill1).CooldownRemaining;
            var hornCooldown = abilities.Get(AbilitySlot.Skill2).CooldownRemaining;

            Kill(emberUnit);

            AssertBaseMultipliers(kit.Hero);
            Assert.AreEqual(0, kit.Hero.Attack.AmmoFreeCount);
            Assert.IsFalse(kit.Hero.Gauge.ChargeBlocked);
            AssertHornCallBuffed(ally);
            Assert.AreEqual(chargeCooldown, abilities.Get(AbilitySlot.Skill1).CooldownRemaining);
            Assert.AreEqual(hornCooldown, abilities.Get(AbilitySlot.Skill2).CooldownRemaining);

            Revive(emberUnit);
            kit.Tick(TestDefinitions.FrenzyDuration);
            AssertBaseMultipliers(kit.Hero);
            AssertBaseMultipliers(ally);
            Assert.AreEqual(0, kit.Hero.Attack.AmmoFreeCount);
            AssertBaseWeapon(kit.Hero.Attack);
        }

        [Test]
        public void EmberDowned_FrenzyEndedListenerThrows_DownedStillRaised_AllEffectsEnded()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(5, 0, 0));
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            UseFrenzy(kit);
            kit.Hero.Abilities.Get(AbilitySlot.Ultimate).Ended += _ => throw new InvalidOperationException("listener");
            var downed = 0;
            var registryDowned = 0;
            emberUnit.Downed += _ => downed++;
            registry.UnitDowned += unit => registryDowned += unit == emberUnit ? 1 : 0;

            var thrown = Assert.Throws<InvalidOperationException>(() => Kill(emberUnit));

            Assert.AreEqual("listener", thrown.Message);
            Assert.AreEqual(1, downed);
            Assert.AreEqual(1, registryDowned);
            Assert.AreEqual(0, emberUnit.EffectCount);
            AssertBaseMultipliers(kit.Hero);
            Assert.AreEqual(0, kit.Hero.Attack.AmmoFreeCount);
            Assert.IsFalse(kit.Hero.Gauge.ChargeBlocked);
            AssertHornCallBuffed(ally);

            // 자동 부활도 예약됐다.
            registry.Tick(TestDefinitions.PlayerReviveDelay);
            Assert.AreEqual(UnitLifeState.Alive, emberUnit.State);
            AssertBaseMultipliers(kit.Hero);
        }

        [Test]
        public void EmberRemoved_FrenzyEndedListenerThrows_RemovedStillRaised_AllEffectsEnded()
        {
            var kit = Kit();
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            UseFrenzy(kit);
            kit.Hero.Abilities.Get(AbilitySlot.Ultimate).Ended += _ => throw new InvalidOperationException("listener");
            var removed = 0;
            emberUnit.Removed += _ => removed++;

            Assert.Throws<InvalidOperationException>(() => emberUnit.Remove());

            Assert.IsTrue(emberUnit.IsRemoved);
            Assert.AreEqual(1, removed);
            Assert.AreEqual(0, emberUnit.EffectCount);
            AssertBaseMultipliers(kit.Hero);
            Assert.AreEqual(0, kit.Hero.Attack.AmmoFreeCount);
            Assert.IsFalse(kit.Hero.Gauge.ChargeBlocked);
        }

        // ---- 배율이 정확히 1로 돌아오는지 ----

        [Test]
        public void Multipliers_OverlappingFrenzyAndHornCall_ReturnExactlyToOne()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(5, 0, 0));
            var abilities = kit.Hero.Abilities;

            // 호령 → 폭주 → 호령 끝 → 폭주 끝.
            Assert.IsTrue(abilities.TryUse(AbilitySlot.Skill2));
            UseFrenzy(kit);
            kit.Tick(TestDefinitions.HornCallDuration);
            Assert.AreEqual(TestDefinitions.FrenzyDamageMultiplier, kit.Hero.Attack.DamageMultiplier);
            kit.Tick(TestDefinitions.FrenzyDuration);
            AssertBaseMultipliers(kit.Hero);
            AssertBaseMultipliers(ally);

            // 폭주 → 호령 → 폭주 끝 → 호령 끝.
            kit.Tick(TestDefinitions.HornCallCooldown);
            UseFrenzy(kit);
            kit.Tick(TestDefinitions.FrenzyDuration - 2f);
            Assert.IsTrue(abilities.TryUse(AbilitySlot.Skill2));
            kit.Tick(2f);
            Assert.AreEqual(TestDefinitions.HornCallMoveSpeedMultiplier, kit.Hero.MoveSpeedMultiplier);
            kit.Tick(TestDefinitions.HornCallDuration);
            AssertBaseMultipliers(kit.Hero);
            AssertBaseMultipliers(ally);
        }

        [Test]
        public void Multipliers_RepeatedUseOnSameTargets_ReturnExactlyToOne()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(5, 0, 0));
            var abilities = kit.Hero.Abilities;

            for (var i = 0; i < 20; i++)
            {
                Assert.IsTrue(abilities.TryUse(AbilitySlot.Skill2), "horn call " + i);
                UseFrenzy(kit);
                kit.Tick(TestDefinitions.FrenzyDuration);
                kit.Tick(TestDefinitions.HornCallCooldown);
                AssertBaseMultipliers(kit.Hero);
                AssertBaseMultipliers(ally);
            }
        }
    }
}
