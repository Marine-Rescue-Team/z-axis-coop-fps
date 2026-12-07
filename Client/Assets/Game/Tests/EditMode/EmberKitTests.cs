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

        private EmberKit Kit(float sharedGap = TestDefinitions.EmberSharedGap, bool frenzyChargesGauge = false)
        {
            var kit = new EmberKit(registry, emberUnit, TestDefinitions.Rifle(),
                TestDefinitions.EmberKit(sharedGap, frenzyChargesGauge), () => heroes);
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
                float hornReload = 1f, float radius = 0f, float wallStopAngle = 45f)
            {
                return new EmberKitDefinition(max, gap, charge ?? ability, chargeSpeed, hitRadius, pushDistance,
                    pushDuration, chargeDamage, frenzy ?? ability, frenzyDamage, frenzyFireRate, false,
                    hornCall ?? ability, hornMove, hornReload, radius, wallStopAngle);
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
        public void Frenzy_EmberDowned_EffectRunsToEndAndGaugeStays()
        {
            var kit = Kit();
            UseFrenzy(kit);

            Kill(emberUnit);
            Assert.AreEqual(TestDefinitions.FrenzyDamageMultiplier, kit.Hero.Attack.DamageMultiplier);

            kit.Tick(TestDefinitions.FrenzyDuration);
            AssertBaseMultipliers(kit.Hero);
            Assert.IsFalse(kit.Hero.Gauge.ChargeBlocked);
            Assert.AreEqual(0, kit.Hero.Attack.AmmoFreeCount);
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
        public void HornCall_CooldownBlocksReuse()
        {
            var kit = Kit();
            var abilities = kit.Hero.Abilities;
            Assert.IsTrue(abilities.TryUse(AbilitySlot.Skill2));

            kit.Tick(TestDefinitions.HornCallDuration);
            Assert.IsFalse(abilities.TryUse(AbilitySlot.Skill2));

            kit.Tick(TestDefinitions.HornCallCooldown - TestDefinitions.HornCallDuration - 1f);
            Assert.IsFalse(abilities.TryUse(AbilitySlot.Skill2));

            kit.Tick(1f);
            Assert.IsTrue(abilities.TryUse(AbilitySlot.Skill2));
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
                kit.Tick(TestDefinitions.HornCallCooldown);
                AssertBaseMultipliers(kit.Hero);
                AssertBaseMultipliers(ally);
            }
        }
    }
}
