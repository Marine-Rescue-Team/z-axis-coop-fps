using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>머리 피해와 거리별 피해 감소(#99), 여러 배율의 반올림 순서, 궁극기 게이지에 세는 피해.</summary>
    public class DamageModifierTests
    {
        private UnitRegistry registry;
        private Unit ember;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            ember = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
        }

        /// <summary>attack이 distance에서 zone을 맞혔을 때 거점(체력 무한)이 받은 피해량.</summary>
        private static int DamageDealt(Attack attack, float distance, HitZone zone)
        {
            var gate = new Gate(Team.Enemy, int.MaxValue);
            var amounts = new List<int>();
            gate.Damaged += (_, info) => amounts.Add(info.Amount);

            Assert.AreEqual(AttackHitResult.Applied, attack.ApplyHit(gate, distance, zone));

            Assert.AreEqual(1, amounts.Count);
            return amounts[0];
        }

        private static AttackDefinition Definition(int damage, float range = 100f, float headshot = 1f,
            DamageFalloff falloff = null)
        {
            return new AttackDefinition(damage, 0.1f, range, 0, 0f, headshotMultiplier: headshot, falloff: falloff);
        }

        private static DamageFalloff RifleFalloff()
        {
            return new DamageFalloff(TestDefinitions.RifleFalloffStart, TestDefinitions.RifleFalloffEnd,
                TestDefinitions.RifleFalloffMin);
        }

        // ---- 정의의 기본값과 인자 검사 ----

        [Test]
        public void Definition_Defaults_NoSpread_HeadOne_NoFalloff()
        {
            var definition = TestDefinitions.Rifle();

            Assert.IsNull(definition.Spread);
            Assert.AreEqual(1f, definition.HeadshotMultiplier);
            Assert.IsNull(definition.Falloff);
        }

        [Test]
        public void Definition_KeepsSpreadHeadAndFalloff()
        {
            var definition = TestDefinitions.RifleWithModifiers();

            Assert.AreEqual(0.15f, definition.Spread.PerShot);
            Assert.AreEqual(1.5f, definition.Spread.Max);
            Assert.AreEqual(0.3f, definition.Spread.RecoveryDelay);
            Assert.AreEqual(3f, definition.Spread.RecoveryRate);
            Assert.AreEqual(1.5f, definition.HeadshotMultiplier);
            Assert.AreEqual(30f, definition.Falloff.StartDistance);
            Assert.AreEqual(60f, definition.Falloff.EndDistance);
            Assert.AreEqual(0.5f, definition.Falloff.MinMultiplier);
        }

        [Test]
        public void Definition_RejectsOutOfRangeHeadshotMultiplier()
        {
            Assert.DoesNotThrow(() => Definition(10, headshot: 0.0001f));
            Assert.DoesNotThrow(() => Definition(10, headshot: 100f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Definition(10, headshot: 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Definition(10, headshot: -1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Definition(10, headshot: 100.5f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Definition(10, headshot: float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => Definition(10, headshot: float.PositiveInfinity));
        }

        [Test]
        public void Falloff_RejectsOutOfRangeValues()
        {
            Assert.DoesNotThrow(() => new DamageFalloff(0f, 0.1f, 1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DamageFalloff(-1f, 60f, 0.5f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DamageFalloff(float.NaN, 60f, 0.5f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DamageFalloff(30f, 30f, 0.5f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DamageFalloff(30f, 20f, 0.5f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DamageFalloff(30f, float.PositiveInfinity, 0.5f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DamageFalloff(30f, 60f, 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DamageFalloff(30f, 60f, 0.00005f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DamageFalloff(30f, 60f, 1.01f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DamageFalloff(30f, 60f, float.NaN));
        }

        // ---- 거리별 피해 감소 곡선 ----

        [TestCase(0f, 1f)]
        [TestCase(29f, 1f)]
        [TestCase(30f, 1f)]
        [TestCase(36f, 0.9f)]
        [TestCase(45f, 0.75f)]
        [TestCase(48f, 0.7f)]
        [TestCase(54f, 0.6f)]
        [TestCase(60f, 0.5f)]
        [TestCase(80f, 0.5f)]
        [TestCase(1000f, 0.5f)]
        public void Falloff_MultiplierAt_FullTo30_LinearTo60_ThenHalf(float distance, float expected)
        {
            Assert.That(RifleFalloff().MultiplierAt(distance), Is.EqualTo(expected).Within(1e-5f));
        }

        [TestCase(29f, 100)]
        [TestCase(30f, 100)]
        [TestCase(45f, 75)]
        [TestCase(60f, 50)]
        [TestCase(80f, 50)]
        public void Falloff_ScalesDamage_KeepsHalfBeyondEndUntilRange(float distance, int expected)
        {
            var attack = new Attack(ember, Definition(100, range: 100f, falloff: RifleFalloff()));

            Assert.AreEqual(expected, DamageDealt(attack, distance, HitZone.Body));
        }

        [TestCase(29f)]
        [TestCase(45f)]
        [TestCase(60f)]
        [TestCase(80f)]
        public void FalloffOff_SameDamageAtAnyDistance(float distance)
        {
            var attack = new Attack(ember, Definition(100, range: 100f));

            Assert.AreEqual(100, DamageDealt(attack, distance, HitZone.Body));
        }

        [Test]
        public void EmberRifle_BeyondRange60_StillOutOfRange()
        {
            var attack = new Attack(ember, TestDefinitions.RifleWithModifiers());
            var enemy = registry.Create(TestDefinitions.Boss(), Team.Enemy, new Vector3(0, 0, 70));

            Assert.AreEqual(AttackHitResult.OutOfRange, attack.ApplyHit(enemy, 60.01f, HitZone.Head));
            Assert.AreEqual(AttackHitResult.Applied, attack.ApplyHit(enemy, 60f, HitZone.Body));
            Assert.AreEqual(TestDefinitions.MaxHealth - 8, enemy.CurrentHealth, "15 × 0.5 = 7.5 → 8");
        }

        // ---- 머리 피해 ----

        [Test]
        public void Head_MultipliesByHeadshotMultiplier_BodyDoesNot()
        {
            var attack = new Attack(ember, Definition(15, headshot: 1.5f));

            Assert.AreEqual(23, DamageDealt(attack, 10f, HitZone.Head), "15 × 1.5 = 22.5 → 23");
            Assert.AreEqual(15, DamageDealt(attack, 10f, HitZone.Body));
        }

        [Test]
        public void ApplyHitWithoutZone_IsBody_SoAreaAttacksGetNoHeadshot()
        {
            var attack = new Attack(ember, Definition(15, headshot: 1.5f));
            var gate = new Gate(Team.Enemy, int.MaxValue);
            var amounts = new List<int>();
            gate.Damaged += (_, info) => amounts.Add(info.Amount);

            attack.ApplyHit(gate, 10f);

            CollectionAssert.AreEqual(new[] { 15 }, amounts);
        }

        [Test]
        public void DefaultHeadshotMultiplier_IsOne_SoHeadEqualsBody()
        {
            var attack = new Attack(ember, Definition(15));

            Assert.AreEqual(15, DamageDealt(attack, 10f, HitZone.Head));
        }

        // ---- 여러 배율: 모두 곱한 뒤 한 번만 반올림 ----

        [TestCase(15, 1f, HitZone.Head, 10f, 23)] // 22.5 → 23
        [TestCase(15, 1.3f, HitZone.Head, 10f, 29)] // 29.25. 배율마다 반올림하면 20 × 1.5 = 30.
        [TestCase(15, 1f, HitZone.Body, 48f, 11)] // 15 × 0.7 = 10.5 → 11
        [TestCase(15, 1f, HitZone.Head, 48f, 16)] // 15.75 → 16
        [TestCase(15, 1.3f, HitZone.Body, 48f, 14)] // 13.65 → 14
        [TestCase(15, 1.3f, HitZone.Body, 60f, 10)] // 9.75 → 10
        [TestCase(15, 1.3f, HitZone.Body, 45f, 15)] // 14.625 → 15
        [TestCase(15, 1.3f, HitZone.Head, 45f, 22)] // 21.9375 → 22
        [TestCase(15, 1.3f, HitZone.Head, 60f, 15)] // 14.625 → 15
        [TestCase(50, 1.3f, HitZone.Head, 54f, 59)] // 50 × 1.3 × 1.5 × 0.6 = 58.5 → 59
        [TestCase(10, 1.3f, HitZone.Head, 10f, 20)] // 19.5 → 20
        [TestCase(1, 1f, HitZone.Body, 60f, 1)] // 0.5 → 1
        [TestCase(1, 0.5f, HitZone.Body, 60f, 1)] // 0.25 → 최소 1
        public void Combined_MultipliesAllThenRoundsOnceHalfUp(int damage, float damageMultiplier, HitZone zone,
            float distance, int expected)
        {
            var attack = new Attack(ember, Definition(damage, headshot: 1.5f, falloff: RifleFalloff()));
            attack.DamageMultiplier = damageMultiplier;

            Assert.AreEqual(expected, DamageDealt(attack, distance, zone));
        }

        [Test]
        public void Combined_DriftedFloatMultipliers_StillHitExactHalf()
        {
            // 폭주를 켰다 끄며 1.3f에서 한 칸 벗어난 배율과 계산한 거리 배율(0.6 근처)이어도 58.5가 정확히 .5로 계산돼 59다.
            var attack = new Attack(ember, Definition(50, headshot: 1.5f, falloff: RifleFalloff()));
            attack.DamageMultiplier = 1.2999998f;

            Assert.AreEqual(59, DamageDealt(attack, 54f, HitZone.Head));
        }

        [Test]
        public void Combined_HugeMultiplier_ClampsToIntMax()
        {
            var attack = new Attack(ember, Definition(10, headshot: 100f, falloff: RifleFalloff()));
            attack.DamageMultiplier = 1e30f;

            Assert.AreEqual(int.MaxValue, DamageDealt(attack, 59f, HitZone.Head));
        }

        [Test]
        public void Combined_TinyDamageMultiplierWithLargeHead_DoesNotOverflow()
        {
            var attack = new Attack(ember, Definition(10, headshot: 100f, falloff: RifleFalloff()));
            attack.DamageMultiplier = 1e-30f;

            Assert.AreEqual(1, DamageDealt(attack, 59f, HitZone.Head));
        }

        // ---- 궁극기 게이지 ----

        [Test]
        public void Gauge_CountsHeadAndFalloffScaledDamage()
        {
            var gauge = new UltimateGauge(registry, ember, 3000);
            var enemy = registry.Create(TestDefinitions.Boss(), Team.Enemy, new Vector3(0, 0, 45));
            var attack = new Attack(ember, TestDefinitions.RifleWithModifiers());

            attack.ApplyHit(enemy, 45f, HitZone.Head); // 15 × 1.5 × 0.75 = 16.875 → 17
            Assert.AreEqual(17, gauge.Current);
            Assert.AreEqual(TestDefinitions.MaxHealth - 17, enemy.CurrentHealth);

            attack.ApplyHit(enemy, 10f, HitZone.Body); // 15
            Assert.AreEqual(32, gauge.Current);
        }

        [Test]
        public void Gauge_CountsOverkillInFull()
        {
            // #28의 결정: 남은 체력보다 큰 피해도 요청한 피해량 그대로 센다.
            var gauge = new UltimateGauge(registry, ember, 3000);
            var enemy = registry.Create(TestDefinitions.Boss(), Team.Enemy, new Vector3(0, 0, 10));
            enemy.TakeDamage(new DamageInfo(TestDefinitions.MaxHealth - 5, DamageKind.TerrainDevice));
            var attack = new Attack(ember, TestDefinitions.RifleWithModifiers());

            attack.ApplyHit(enemy, 10f, HitZone.Head);

            Assert.AreEqual(UnitLifeState.Downed, enemy.State);
            Assert.AreEqual(23, gauge.Current);
        }
    }
}
