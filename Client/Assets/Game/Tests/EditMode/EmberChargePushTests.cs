using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>뿔 들이받기의 밀어내기 방향과 막혔을 때의 추가 피해·기절(#127). 밀어내기는 돌진이 끝날 때 올라온다.</summary>
    public class EmberChargePushTests
    {
        private const float Radius = TestDefinitions.ChargeHitRadius;
        private const float MaxAngle = TestDefinitions.PushMaxAngle;

        private UnitRegistry registry;
        private Unit emberUnit;
        private List<(Unit target, Vector3 displacement)> pushes;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            emberUnit = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            pushes = new List<(Unit, Vector3)>();
        }

        private EmberKit Kit(EmberKitDefinition definition = null)
        {
            var kit = new EmberKit(registry, emberUnit, TestDefinitions.Rifle(),
                definition ?? TestDefinitions.EmberKit(), () => new List<Hero>());
            kit.ChargePushed += (target, displacement) => pushes.Add((target, displacement));
            return kit;
        }

        private Unit Enemy(Vector3 position)
        {
            return registry.Create(TestDefinitions.Boss(), Team.Enemy, position);
        }

        // 돌진을 끝까지 보내고 끌고 가던 적을 놓는다(바깥 계층이 하듯 FinishCarry). 밀어내기는 이때 올라온다.
        private static void EndCharge(EmberKit kit)
        {
            kit.Tick(TestDefinitions.ChargeDuration);
            Assert.IsFalse(kit.IsCharging);
            kit.FinishCarry();
        }

        // 한 번 닿게 하고 돌진을 끝낸다.
        private static void TouchAndEnd(EmberKit kit)
        {
            kit.Tick(0.05f);
            EndCharge(kit);
        }

        // 수평 각도(도). 앞 forward에서 오른쪽 right로 기운 만큼 +.
        private static float SignedAngle(Vector3 forward, Vector3 right, Vector3 direction)
        {
            return (float)(Math.Atan2(Vector3.Dot(direction, right), Vector3.Dot(direction, forward)) * 180.0 / Math.PI);
        }

        private static void AssertVector(Vector3 expected, Vector3 actual, float tolerance = 1e-5f)
        {
            Assert.AreEqual(expected.X, actual.X, tolerance, "X");
            Assert.AreEqual(expected.Y, actual.Y, tolerance, "Y");
            Assert.AreEqual(expected.Z, actual.Z, tolerance, "Z");
        }

        // ---- 세기: 오래 끌려온 적일수록 약하게 (#159) ----

        private const float MinScale = TestDefinitions.PushMinScale;

        [TestCase(0f, 1f)]
        [TestCase(0.1f, 0.825f)]
        [TestCase(0.2f, 0.65f)]
        [TestCase(0.4f, 0.3f)]
        [TestCase(1f, 0.3f)]
        [TestCase(-1f, 1f)]
        public void ScaleRule_ShrinksLinearlyWithCarriedTime(float carriedTime, float expected)
        {
            Assert.AreEqual(expected, ChargePushRule.Scale(carriedTime, 0.4f, MinScale), 1e-5f);
        }

        [Test]
        public void ScaleRule_MinScaleOne_ZeroDuration_OrNaN_IsFull()
        {
            Assert.AreEqual(1f, ChargePushRule.Scale(0.4f, 0.4f, 1f));
            Assert.AreEqual(1f, ChargePushRule.Scale(0.4f, 0f, MinScale));
            Assert.AreEqual(1f, ChargePushRule.Scale(float.NaN, 0.4f, MinScale));
            Assert.AreEqual(1f, ChargePushRule.Scale(0.4f, 0.4f, float.NaN));
            Assert.AreEqual(0f, ChargePushRule.Scale(0.4f, 0.4f, -1f), "minScale은 0~1로 자른다");
            Assert.AreEqual(1f, ChargePushRule.Scale(0.4f, 0.4f, 2f));
        }

        // 돌진을 before초 보낸 뒤 적을 판정 반경 안에 놓아 붙잡히게 하고, 끝까지 보낸다. 붙잡힌 때는 before다.
        private Unit CarryFrom(EmberKit kit, float before)
        {
            var enemy = Enemy(new Vector3(0, 0, 100));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            if (before > 0f)
            {
                kit.Tick(before);
            }

            enemy.Position = new Vector3(0, 0, 1);
            kit.Tick(0.001f);
            CollectionAssert.Contains(kit.Carried, enemy);
            EndCharge(kit);
            return enemy;
        }

        [Test]
        public void Scale_CarriedFromStart_IsMinScale()
        {
            var kit = Kit(TestDefinitions.EmberKit(pushMinScale: MinScale));

            var enemy = CarryFrom(kit, 0f);

            Assert.AreEqual(MinScale, kit.PushScaleOf(enemy), 1e-4f);
            AssertVector(Vector3.UnitZ * (TestDefinitions.PushDistance * MinScale), pushes[0].displacement, 1e-3f);
        }

        [Test]
        public void Scale_TouchedAtTheEnd_IsAlmostFull()
        {
            var kit = Kit(TestDefinitions.EmberKit(pushMinScale: MinScale));

            // 0.399초에 붙잡혀 0.001초 끌려갔다: r = 0.0025.
            var enemy = CarryFrom(kit, TestDefinitions.ChargeDuration - 0.001f);

            Assert.AreEqual(1f - (1f - MinScale) * 0.0025f, kit.PushScaleOf(enemy), 1e-4f);
            Assert.AreEqual(TestDefinitions.PushDistance, pushes[0].displacement.Length(), 0.01f);
        }

        [TestCase(0.1f)]
        [TestCase(0.2f)]
        [TestCase(0.3f)]
        public void Scale_CarriedPartOfTheCharge_IsLinear(float before)
        {
            var kit = Kit(TestDefinitions.EmberKit(pushMinScale: MinScale));

            var enemy = CarryFrom(kit, before);

            var r = (TestDefinitions.ChargeDuration - before) / TestDefinitions.ChargeDuration;
            var expected = 1f + (MinScale - 1f) * r;
            Assert.AreEqual(expected, kit.PushScaleOf(enemy), 1e-4f);
            Assert.AreEqual(TestDefinitions.PushDistance * expected, pushes[0].displacement.Length(), 1e-3f);
        }

        // 기본(1)이면 끌려간 시간과 상관없이 전과 똑같이 PushDistance 그대로다.
        [TestCase(0f)]
        [TestCase(0.2f)]
        public void Scale_MinScaleOne_AlwaysFullDistance(float before)
        {
            var kit = Kit();

            var enemy = CarryFrom(kit, before);

            Assert.AreEqual(1f, kit.PushScaleOf(enemy));
            AssertVector(Vector3.UnitZ * TestDefinitions.PushDistance, pushes[0].displacement);
        }

        // 서로 다른 때 붙잡힌 둘은 세기가 다르다. 늦게 붙잡힌 쪽이 더 세다.
        [Test]
        public void Scale_TwoTargetsCarriedAtDifferentTimes_LaterIsStronger()
        {
            var kit = Kit(TestDefinitions.EmberKit(pushMinScale: MinScale));
            var early = Enemy(new Vector3(0, 0, 1));
            var late = Enemy(new Vector3(0, 0, 100));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.2f);
            late.Position = new Vector3(0, 0, 1.2f);
            kit.Tick(0.001f);
            EndCharge(kit);

            Assert.AreEqual(MinScale, kit.PushScaleOf(early), 1e-4f);
            Assert.AreEqual(0.65f, kit.PushScaleOf(late), 1e-4f);
            Assert.AreEqual(2, pushes.Count);
        }

        // 벽에 막혀 돌진이 일찍 끝나도 끌려간 시간은 설정한 지속 시간으로 나눈다: 0.1초 끌려갔으면 r = 0.25.
        [Test]
        public void Scale_ChargeStoppedEarlyAtWall_RatioIsAgainstChargeDuration()
        {
            var kit = Kit(TestDefinitions.EmberKit(pushMinScale: MinScale));
            var enemy = Enemy(new Vector3(0, 0, 1));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.1f);
            Assert.IsTrue(kit.TryStopAtWall(-Vector3.UnitZ));
            kit.Tick(0.5f);

            Assert.AreEqual(1, pushes.Count);
            Assert.AreEqual(0.825f, kit.PushScaleOf(enemy), 1e-4f);
            Assert.AreEqual(TestDefinitions.PushDistance * 0.825f, pushes[0].displacement.Length(), 1e-3f);
        }

        // 다음 돌진은 처음부터 다시 센다. 이번 돌진이 밀지 않은 대상의 세기는 1.
        [Test]
        public void Scale_NextCharge_StartsOver()
        {
            var kit = Kit(TestDefinitions.EmberKit(pushMinScale: MinScale));
            var enemy = CarryFrom(kit, 0f);
            Assert.AreEqual(MinScale, kit.PushScaleOf(enemy), 1e-4f);
            pushes.Clear();
            enemy.Position = new Vector3(0, 0, 100);
            kit.Tick(TestDefinitions.ChargeCooldown);

            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            Assert.AreEqual(1f, kit.PushScaleOf(enemy), "새 돌진이 시작되면 지운다");
            kit.Tick(0.3f);
            enemy.Position = new Vector3(0, 0, 1);
            kit.Tick(0.001f);
            EndCharge(kit);

            Assert.AreEqual(0.825f, kit.PushScaleOf(enemy), 1e-3f);
            Assert.AreEqual(1f, kit.PushScaleOf(null));
        }

        [Test]
        public void Definition_PushMinScale_DefaultsToOne_RejectsOutOfRange()
        {
            Assert.AreEqual(1f, TestDefinitions.EmberKit().PushMinScale);
            Assert.AreEqual(0f, TestDefinitions.EmberKit(pushMinScale: 0f).PushMinScale);
            foreach (var bad in new[] { -0.1f, 1.1f, float.NaN, float.PositiveInfinity })
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => TestDefinitions.EmberKit(pushMinScale: bad),
                    "pushMinScale " + bad);
            }
        }

        // ---- 방향 공식 (ChargePushRule) ----

        [Test]
        public void Rule_OnCenterline_PushesStraightAhead()
        {
            var direction = ChargePushRule.Direction(Vector3.Zero, Vector3.UnitZ, new Vector3(0, 0, 0.7f), Radius,
                MaxAngle);

            AssertVector(Vector3.UnitZ, direction);
        }

        [TestCase(1f, 30f, TestName = "Rule_RightEdge_Exactly30Right")]
        [TestCase(-1f, -30f, TestName = "Rule_LeftEdge_Exactly30Left")]
        [TestCase(0.5f, 16.102f, TestName = "Rule_HalfwayRight_PartialAngle")]
        [TestCase(3f, 30f, TestName = "Rule_BeyondRadiusRight_ClampedTo30")]
        [TestCase(-3f, -30f, TestName = "Rule_BeyondRadiusLeft_ClampedTo30")]
        public void Rule_SideOffset_LeansByProportion(float offsetInRadii, float expectedAngle)
        {
            // +Z로 돌진할 때 오른쪽은 +X. 앞뒤(Z) 위치는 방향에 영향이 없다.
            var target = new Vector3(offsetInRadii * Radius, 0f, -0.4f);

            var direction = ChargePushRule.Direction(Vector3.Zero, Vector3.UnitZ, target, Radius, MaxAngle);

            Assert.AreEqual(1f, direction.Length(), 1e-5f);
            Assert.AreEqual(0f, direction.Y);
            Assert.Greater(direction.Z, 0f, "항상 앞 성분이 있다");
            Assert.AreEqual(expectedAngle, SignedAngle(Vector3.UnitZ, Vector3.UnitX, direction), 1e-3f);
        }

        [Test]
        public void Rule_UsesChargeStartLineAndAnyDirection()
        {
            // 시작점 (10,0,10)에서 +X로 돌진. 오른쪽은 -Z. 중심선 z=10에서 오른쪽(-Z)으로 판정 반경만큼 떨어진 적.
            var start = new Vector3(10f, 5f, 10f);
            var target = new Vector3(14f, 0f, 10f - Radius);

            var direction = ChargePushRule.Direction(start, new Vector3(3f, 2f, 0f), target, Radius, MaxAngle);

            Assert.AreEqual(30f, SignedAngle(Vector3.UnitX, -Vector3.UnitZ, direction), 1e-3f);
        }

        [Test]
        public void Rule_MaxAngle90_SideOnly_CenterStillForward()
        {
            AssertVector(Vector3.UnitX, ChargePushRule.Direction(Vector3.Zero, Vector3.UnitZ, new Vector3(1f, 0, 0),
                Radius, 90f), 1e-4f);
            AssertVector(-Vector3.UnitX, ChargePushRule.Direction(Vector3.Zero, Vector3.UnitZ,
                new Vector3(-0.1f, 0, 0), Radius, 90f), 1e-4f);
            AssertVector(Vector3.UnitZ, ChargePushRule.Direction(Vector3.Zero, Vector3.UnitZ, new Vector3(0, 0, 1f),
                Radius, 90f));
        }

        [Test]
        public void Rule_MaxAngle0OrZeroRadius_AlwaysForward()
        {
            AssertVector(Vector3.UnitZ, ChargePushRule.Direction(Vector3.Zero, Vector3.UnitZ, new Vector3(1f, 0, 0),
                Radius, 0f));
            AssertVector(Vector3.UnitZ, ChargePushRule.Direction(Vector3.Zero, Vector3.UnitZ, new Vector3(1f, 0, 0),
                0f, MaxAngle));
        }

        // ---- 돌진에서 ----

        [Test]
        public void Charge_PushDistanceIsTwoAndHalfMeters_AtAnySideOffset()
        {
            var kit = Kit();
            Enemy(new Vector3(0, 0, 1));
            Enemy(new Vector3(0.6f, 0, 0.5f));
            Enemy(new Vector3(-1.2f, 0, 0.3f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            TouchAndEnd(kit);

            Assert.AreEqual(3, pushes.Count);
            foreach (var push in pushes)
            {
                Assert.AreEqual(2.5f, push.displacement.Length(), 1e-5f);
                Assert.AreEqual(TestDefinitions.PushDistance, push.displacement.Length(), 1e-5f);
            }
        }

        [Test]
        public void Charge_CenterFront_Forward_LeftAndRight_DiagonalAtMaxAngle()
        {
            var kit = Kit();
            var center = Enemy(new Vector3(0, 0, 1));
            var left = Enemy(new Vector3(-Radius, 0, 0));
            var right = Enemy(new Vector3(Radius * 0.99f, 0, 0.1f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            TouchAndEnd(kit);

            Assert.AreEqual(3, pushes.Count);
            var byTarget = new Dictionary<Unit, Vector3>();
            foreach (var push in pushes)
            {
                byTarget.Add(push.target, push.displacement);
            }

            AssertVector(Vector3.UnitZ * TestDefinitions.PushDistance, byTarget[center]);
            Assert.AreEqual(-30f, SignedAngle(Vector3.UnitZ, Vector3.UnitX, byTarget[left]), 1e-3f);
            Assert.AreEqual(29.75f, SignedAngle(Vector3.UnitZ, Vector3.UnitX, byTarget[right]), 0.1f);
        }

        [Test]
        public void Charge_UsesChargeStartNotCurrentEmberPosition()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            AssertVector(Vector3.Zero, kit.ChargeStart);

            // 엠버가 돌진 중 옆으로 밀려 (1.5, 0, 5)에 있고, 적은 엠버 바로 앞(엠버 기준으로는 중심선 위)에 있다.
            // 시작점의 중심선(x=0)에서는 판정 반경만큼 오른쪽이라 최대 각도의 대각선으로 밀려야 한다.
            emberUnit.Position = new Vector3(Radius, 0, 5f);
            Enemy(new Vector3(Radius, 0, 5.5f));
            TouchAndEnd(kit);

            Assert.AreEqual(1, pushes.Count);
            Assert.AreEqual(30f, SignedAngle(Vector3.UnitZ, Vector3.UnitX, pushes[0].displacement), 1e-3f);
            AssertVector(Vector3.Zero, kit.ChargeStart);
        }

        [Test]
        public void ChargeStart_IsEmberPositionAtEachChargeStart()
        {
            var kit = Kit(TestDefinitions.EmberKit());
            emberUnit.Position = new Vector3(3, 0, 4);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitX));
            AssertVector(new Vector3(3, 0, 4), kit.ChargeStart);

            kit.Tick(TestDefinitions.ChargeDuration);
            kit.Tick(TestDefinitions.ChargeCooldown);
            emberUnit.Position = new Vector3(-2, 1, 7);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitX));
            AssertVector(new Vector3(-2, 1, 7), kit.ChargeStart);
        }

        [Test]
        public void Charge_SameEnemyHitOncePerCharge()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0.5f, 0, 1));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            for (var i = 0; i < 4; i++)
            {
                kit.Tick(0.05f);
            }

            Assert.AreEqual(0, pushes.Count, "끝나기 전에는 밀지 않는다");
            EndCharge(kit);
            Assert.AreEqual(1, pushes.Count);
            Assert.AreEqual(enemy, pushes[0].target);
        }

        // ---- 막힘: 추가 피해, 기절, 상자 ----

        [Test]
        public void PushBlocked_ByWall_ExtraDamageAndStunOnce()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0, 0, 1));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            TouchAndEnd(kit);
            var afterCharge = enemy.CurrentHealth;
            // 게이지는 매초 자동으로 차므로(#126) 막힘 피해가 게이지를 채우지 않는지만 본다.
            var gaugeBefore = kit.Hero.Gauge.Current;
            var kinds = new List<DamageKind>();
            registry.UnitDamaged += (_, damage) =>
            {
                kinds.Add(damage.Kind);
                Assert.AreEqual(emberUnit, damage.Attacker);
            };

            Assert.IsTrue(kit.TryPushBlocked(enemy, null));

            Assert.AreEqual(afterCharge - TestDefinitions.PushBlockedDamage, enemy.CurrentHealth);
            CollectionAssert.AreEqual(new[] { DamageKind.Skill }, kinds);
            Assert.IsTrue(enemy.IsStunned);
            Assert.AreEqual(TestDefinitions.PushBlockedStunDuration, enemy.StunRemaining);
            Assert.AreEqual(gaugeBefore, kit.Hero.Gauge.Current);

            // 같은 밀어내기에서 다시 막혀도 다시 주지 않는다.
            registry.Tick(0.5f);
            Assert.IsFalse(kit.TryPushBlocked(enemy, null));
            Assert.AreEqual(afterCharge - TestDefinitions.PushBlockedDamage, enemy.CurrentHealth);
            Assert.AreEqual(TestDefinitions.PushBlockedStunDuration - 0.5f, enemy.StunRemaining, 1e-6f);
        }

        [Test]
        public void PushBlocked_ByCrate_CrateBreaks()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0, 0, 1));
            var crate = new Destructible(10000);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            TouchAndEnd(kit);

            Assert.IsTrue(kit.TryPushBlocked(enemy, crate));

            Assert.IsTrue(crate.IsBroken);
            Assert.IsTrue(enemy.IsStunned);
        }

        // 이미 한 번 막힌(추가 피해와 기절을 받은) 적이 또 상자에 막혀도 그 상자는 부서진다. 추가 피해와 기절만 한 번이다.
        [Test]
        public void PushBlocked_AlreadyBlockedTarget_CrateStillBreaks_NoSecondDamageOrStun()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0, 0, 1));
            var first = new Destructible(10000);
            var second = new Destructible(10000);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            TouchAndEnd(kit);
            Assert.IsTrue(kit.TryPushBlocked(enemy, first));
            var health = enemy.CurrentHealth;
            var stun = enemy.StunRemaining;

            Assert.IsFalse(kit.TryPushBlocked(enemy, second), "추가 피해와 기절은 주지 않았다");

            Assert.IsTrue(second.IsBroken, "상자는 늘 부서진다");
            Assert.AreEqual(health, enemy.CurrentHealth);
            Assert.AreEqual(stun, enemy.StunRemaining);
        }

        [Test]
        public void PushBlocked_TargetNotPushedThisCharge_DoesNothing()
        {
            var kit = Kit();
            var pushed = Enemy(new Vector3(0, 0, 1));
            var other = Enemy(new Vector3(0, 0, 20));
            var crate = new Destructible(50);

            // 돌진 전에는 민 대상이 없다.
            Assert.IsFalse(kit.TryPushBlocked(pushed, null));

            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            TouchAndEnd(kit);
            var health = other.CurrentHealth;

            Assert.IsFalse(kit.TryPushBlocked(other, crate));

            Assert.AreEqual(health, other.CurrentHealth);
            Assert.IsFalse(other.IsStunned);
            Assert.IsFalse(crate.IsBroken);
            Assert.Throws<ArgumentNullException>(() => kit.TryPushBlocked(null, null));
        }

        [Test]
        public void PushBlocked_DownedOrRemovedTarget_DoesNothing()
        {
            var kit = Kit();
            var downed = Enemy(new Vector3(0, 0, 1));
            var removed = Enemy(new Vector3(0.3f, 0, 1));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            TouchAndEnd(kit);
            downed.TakeDamage(new DamageInfo(downed.CurrentHealth, DamageKind.NormalAttack));
            removed.Remove();
            var crate = new Destructible(50);

            Assert.IsFalse(kit.TryPushBlocked(downed, crate));
            Assert.IsFalse(kit.TryPushBlocked(removed, crate));

            Assert.IsFalse(crate.IsBroken);
            Assert.IsFalse(downed.IsStunned);
        }

        [Test]
        public void PushBlocked_DamageDownsTarget_NoStun()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0, 0, 1));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            TouchAndEnd(kit);
            enemy.TakeDamage(new DamageInfo(enemy.CurrentHealth - 1, DamageKind.NormalAttack));

            Assert.IsTrue(kit.TryPushBlocked(enemy, null));

            Assert.AreEqual(UnitLifeState.Downed, enemy.State);
            Assert.IsFalse(enemy.IsStunned);
        }

        [Test]
        public void PushBlocked_ZeroDamageAndZeroStun_FromDefinition()
        {
            var definition = new EmberKitDefinition(TestDefinitions.EmberUltimateMax, 0f,
                new AbilityDefinition(TestDefinitions.ChargeCooldown, TestDefinitions.ChargeDuration),
                TestDefinitions.ChargeSpeed, Radius, TestDefinitions.PushDistance, TestDefinitions.PushDuration, 0,
                new AbilityDefinition(0f, 8f), 1.3f, 1.5f, false, new AbilityDefinition(14f, 6f), 1.2f, 1.3f, 10f,
                45f, MaxAngle, 0, 0f);
            var kit = Kit(definition);
            var enemy = Enemy(new Vector3(0, 0, 1));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            TouchAndEnd(kit);

            Assert.IsTrue(kit.TryPushBlocked(enemy, null));

            Assert.AreEqual(TestDefinitions.MaxHealth, enemy.CurrentHealth);
            Assert.IsFalse(enemy.IsStunned);
        }

        [Test]
        public void PushBlocked_NextCharge_CanStunAgain()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0, 0, 1));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            TouchAndEnd(kit);
            Assert.IsTrue(kit.TryPushBlocked(enemy, null));
            registry.Tick(TestDefinitions.PushBlockedStunDuration);
            Assert.IsFalse(enemy.IsStunned);

            kit.Tick(TestDefinitions.ChargeCooldown);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            TouchAndEnd(kit);

            Assert.AreEqual(2, pushes.Count);
            Assert.IsTrue(kit.TryPushBlocked(enemy, null));
            Assert.IsTrue(enemy.IsStunned);
        }

        [Test]
        public void PushBlocked_EmberDownedMeanwhile_StillApplies()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0, 0, 1));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            TouchAndEnd(kit);
            emberUnit.TakeDamage(new DamageInfo(emberUnit.CurrentHealth, DamageKind.NormalAttack));

            Assert.IsTrue(kit.TryPushBlocked(enemy, null));
            Assert.IsTrue(enemy.IsStunned);
        }
    }
}
