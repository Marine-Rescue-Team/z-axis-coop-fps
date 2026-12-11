using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>
    /// 뿔 들이받기의 끌고 가기(#127): 붙잡힘(Unit.Hold), 자리 규칙(ChargeCarryRule), 이어 닿기, 막힘, 끝날 때의 밀어내기.
    /// 엠버 반지름은 0.4, 적 반지름은 0.4로 둔다(BodyRadius).
    /// </summary>
    public class EmberChargeCarryTests
    {
        private const float EmberRadius = 0.4f;
        private const float EnemyRadius = 0.4f;
        private const float Gap = ChargeCarryRule.BodyGap;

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

        private EmberKit Kit(float sideFactor = 0.8f)
        {
            var definition = new EmberKitDefinition(TestDefinitions.EmberUltimateMax, 0f,
                new AbilityDefinition(TestDefinitions.ChargeCooldown, TestDefinitions.ChargeDuration),
                TestDefinitions.ChargeSpeed, TestDefinitions.ChargeHitRadius, TestDefinitions.PushDistance,
                TestDefinitions.PushDuration, TestDefinitions.ChargeDamage,
                new AbilityDefinition(0f, 8f), 1.3f, 1.5f, false, new AbilityDefinition(14f, 6f), 1.2f, 1.3f, 10f,
                45f, TestDefinitions.PushMaxAngle, TestDefinitions.PushBlockedDamage,
                TestDefinitions.PushBlockedStunDuration, sideFactor, 0.1f);
            var kit = new EmberKit(registry, emberUnit, TestDefinitions.Rifle(), definition, () => new List<Hero>());
            kit.BodyRadius = unit => unit == emberUnit ? EmberRadius : EnemyRadius;
            kit.ChargePushed += (target, displacement) => pushes.Add((target, displacement));
            return kit;
        }

        private Unit Enemy(Vector3 position)
        {
            return registry.Create(TestDefinitions.Boss(), Team.Enemy, position);
        }

        // 끌려가는 적을 이번 이동을 마친 엠버(Position + ChargeStep) 기준 (옆, 앞) 자리에 둔다(돌진 방향 +Z).
        private void CarriedAhead(EmberKit kit, Unit target, float side, float forward)
        {
            var end = emberUnit.Position + kit.ChargeStep;
            target.Position = new Vector3(end.X + side, 0f, end.Z + forward);
        }

        private static void Kill(Unit unit)
        {
            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.NormalAttack));
        }

        private static List<Vector2> Layout(EmberKit kit)
        {
            var offsets = new List<Vector2>();
            kit.GetCarryLayout(offsets);
            return offsets;
        }

        private static List<Unit> Targets(List<(Unit target, Vector3 displacement)> list)
        {
            return list.ConvertAll(p => p.target);
        }

        // ---- 붙잡힘 (Unit.Hold) ----

        [Test]
        public void Hold_IsHeldUntilEnded_CountsEachHold()
        {
            var unit = Enemy(Vector3.Zero);
            var ended = 0;

            var first = unit.Hold(() => ended++);
            var second = unit.Hold();
            Assert.IsTrue(unit.IsHeld);

            first.End();
            Assert.IsTrue(unit.IsHeld, "남은 붙잡음이 있다");
            Assert.AreEqual(1, ended);
            second.End();
            first.End();
            Assert.IsFalse(unit.IsHeld);
            Assert.AreEqual(1, ended);
        }

        [Test]
        public void Hold_EndsOnDownedOrRemoved_CannotHoldDowned()
        {
            var downed = Enemy(Vector3.Zero);
            var removed = Enemy(Vector3.Zero);
            var heldAtDowned = true;
            downed.Downed += u => heldAtDowned = u.IsHeld;
            downed.Hold();
            removed.Hold();

            Kill(downed);
            removed.Remove();

            Assert.IsFalse(heldAtDowned);
            Assert.IsFalse(downed.IsHeld);
            Assert.IsFalse(removed.IsHeld);
            Assert.Throws<InvalidOperationException>(() => downed.Hold());
            Assert.Throws<InvalidOperationException>(() => removed.Hold());
        }

        [Test]
        public void Brains_HeldOwner_NoMoveNoAttack_ResumeWhenReleased()
        {
            var gateOwner = registry.Create(TestDefinitions.Mob(), Team.Enemy, Vector3.Zero);
            var gateBrain = new GateAttackerBrain(gateOwner,
                new Attack(gateOwner, new AttackDefinition(20, 2f, 1.5f, magazineSize: 0, reloadTime: 0f)),
                new GateAttackerSettings(0f));
            var gate = new Gate(Team.Player, 1000);
            var rangedOwner = Enemy(Vector3.Zero);
            var rangedBrain = new RangedHarasserBrain(rangedOwner,
                new Attack(rangedOwner, new AttackDefinition(10, 2.5f, 16f, magazineSize: 0, reloadTime: 0f)),
                new RangedHarasserSettings(12f, 2f, 1f, 0.5f, 2f, 1.5f, 0.2f));
            var thrown = 0;
            rangedBrain.Thrown += (_, _, _) => thrown++;

            var gateHold = gateOwner.Hold();
            var rangedHold = rangedOwner.Hold();
            var decision = gateBrain.Tick(0.5f, 1f, gate);
            Assert.IsFalse(decision.ShouldMove);
            Assert.IsFalse(decision.Attacked);
            Assert.IsFalse(gateBrain.Tick(0.5f, 5f, gate).ShouldMove);
            var (direction, state) = rangedBrain.Tick(0.5f, new Vector3(0f, 0f, 30f));
            Assert.AreEqual(Vector3.Zero, direction);
            Assert.AreEqual(RangedHarasserState.Idle, state);
            rangedBrain.Tick(0.5f, new Vector3(0f, 0f, 12f));
            Assert.AreEqual(0, thrown);
            Assert.AreEqual(gate.MaxDurability, gate.CurrentDurability);

            gateHold.End();
            rangedHold.End();
            Assert.IsTrue(gateBrain.Tick(0.5f, 1f, gate).Attacked);
            rangedBrain.Tick(0.5f, new Vector3(0f, 0f, 12f));
            Assert.AreEqual(1, thrown);
        }

        // ---- 자리 규칙 (ChargeCarryRule) ----

        [Test]
        [TestCase(0f, TestName = "Layout_Single_Front_AtFrontFace")]
        [TestCase(0.5f, TestName = "Layout_Single_InPath_TouchesFrontFace")]
        [TestCase(-1.2f, TestName = "Layout_Single_Side_OnFrontLine")]
        [TestCase(0.79f, TestName = "Layout_Single_PathEdge_NotBehindFrontLine")]
        public void Layout_Single_InPathAtFrontFace_SideOnFrontLine_NeverBehindFrontLine(float side)
        {
            var forwards = new List<float>();

            ChargeCarryRule.Layout(EmberRadius, new[] { side }, new[] { EnemyRadius }, forwards);

            var reach = EmberRadius + EnemyRadius + Gap;
            var expected = Math.Max(EmberRadius, MathF.Sqrt(Math.Max(0f, reach * reach - side * side)));
            Assert.AreEqual(expected, forwards[0], 1e-5f);
            Assert.GreaterOrEqual(forwards[0], EmberRadius);
            if (side == 0f)
            {
                Assert.AreEqual(reach, forwards[0], 1e-5f, "정면은 앞 면에 맞닿는다");
            }
            else if (Math.Abs(side) >= 0.79f)
            {
                Assert.AreEqual(EmberRadius, forwards[0], 1e-5f, "옆은 앞 면 선");
            }
        }

        [Test]
        public void Layout_Validation()
        {
            Assert.Throws<ArgumentNullException>(() => ChargeCarryRule.Layout(0.4f, null, new float[0], new List<float>()));
            Assert.Throws<ArgumentException>(() => ChargeCarryRule.Layout(0.4f, new[] { 0f }, new float[0],
                new List<float>()));
        }

        [Test]
        public void Layout_Overlap_LaterTouchedGoesInFront_InTouchOrder()
        {
            var forwards = new List<float>();

            // 셋 다 정면. 먼저 닿은 적이 앞 면, 다음 적은 그 앞, 그다음은 또 그 앞.
            ChargeCarryRule.Layout(EmberRadius, new[] { 0f, 0f, 0.1f }, new[] { EnemyRadius, 0.65f, 0.3f },
                forwards);

            Assert.AreEqual(EmberRadius + EnemyRadius + Gap, forwards[0], 1e-5f);
            Assert.AreEqual(forwards[0] + EnemyRadius + 0.65f + Gap, forwards[1], 1e-5f);
            var sideGap = 0.1f;
            var distance = 0.65f + 0.3f + Gap;
            Assert.AreEqual(forwards[1] + MathF.Sqrt(distance * distance - sideGap * sideGap), forwards[2], 1e-5f);
        }

        [Test]
        public void Layout_SideBySideNotOverlapping_StayOnFrontLine()
        {
            var forwards = new List<float>();

            ChargeCarryRule.Layout(EmberRadius, new[] { 1f, -1f }, new[] { EnemyRadius, EnemyRadius }, forwards);

            Assert.AreEqual(EmberRadius, forwards[0], 1e-5f);
            Assert.AreEqual(EmberRadius, forwards[1], 1e-5f);
        }

        [Test]
        public void Smooth_ExponentialTowardTarget_ZeroTimeSnaps_InvalidDtStays()
        {
            var current = new Vector2(1f, 0f);
            var target = new Vector2(0.8f, 0.4f);

            var next = ChargeCarryRule.Smooth(current, target, 0.05f, 0.1f);
            var amount = 1f - MathF.Exp(-0.5f);
            Assert.AreEqual(1f + (0.8f - 1f) * amount, next.X, 1e-5f);
            Assert.AreEqual(0.4f * amount, next.Y, 1e-5f);

            Assert.AreEqual(target, ChargeCarryRule.Smooth(current, target, 0.05f, 0f));
            Assert.AreEqual(current, ChargeCarryRule.Smooth(current, target, 0f, 0.1f));
            Assert.AreEqual(current, ChargeCarryRule.Smooth(current, target, float.NaN, 0.1f));
        }

        [Test]
        public void KeepClear_PushesOutRadiallyOnlyWhenTooClose()
        {
            Assert.AreEqual(new Vector2(1f, 1f), ChargeCarryRule.KeepClear(new Vector2(1f, 1f), 0.8f));
            var pushed = ChargeCarryRule.KeepClear(new Vector2(0.6f, 0f), 0.8f);
            Assert.AreEqual(0.8f, pushed.X, 1e-5f);
            Assert.AreEqual(0f, pushed.Y, 1e-5f);
            Assert.AreEqual(new Vector2(0f, 0.8f), ChargeCarryRule.KeepClear(Vector2.Zero, 0.8f));
        }

        [Test]
        public void IsInPath_BodiesOverlapLane()
        {
            Assert.IsTrue(ChargeCarryRule.IsInPath(0.79f, EmberRadius, EnemyRadius));
            Assert.IsTrue(ChargeCarryRule.IsInPath(-0.5f, EmberRadius, EnemyRadius));
            Assert.IsFalse(ChargeCarryRule.IsInPath(0.8f, EmberRadius, EnemyRadius));
            Assert.IsFalse(ChargeCarryRule.IsInPath(-1.2f, EmberRadius, EnemyRadius));
        }

        // ---- 닿기와 끌고 가기 ----

        [Test]
        public void Touch_DamagesOnce_HeldAndCarried_SideScaledByFactor()
        {
            var kit = Kit();
            var front = Enemy(new Vector3(0f, 0f, 1f));
            var side = Enemy(new Vector3(1f, 0f, 0.5f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.05f);
            kit.Tick(0.05f);

            CollectionAssert.AreEqual(new[] { front, side }, kit.Carried);
            Assert.IsTrue(front.IsHeld);
            Assert.IsTrue(side.IsHeld);
            Assert.AreEqual(TestDefinitions.MaxHealth - TestDefinitions.ChargeDamage, front.CurrentHealth);
            Assert.AreEqual(TestDefinitions.MaxHealth - TestDefinitions.ChargeDamage, side.CurrentHealth);
            var layout = Layout(kit);
            Assert.AreEqual(0f, layout[0].X, 1e-5f);
            Assert.AreEqual(EmberRadius + EnemyRadius + Gap, layout[0].Y, 1e-5f);
            Assert.AreEqual(0.8f, layout[1].X, 1e-5f, "옆 간격 1m × 0.8");
            Assert.AreEqual(EmberRadius, layout[1].Y, 1e-5f);
            Assert.AreEqual(0, pushes.Count);
        }

        [Test]
        public void Touch_UsesBodyRadiusFromOutside_DefaultsToZero()
        {
            var kit = Kit(sideFactor: 1f);
            kit.BodyRadius = null;
            Enemy(new Vector3(0f, 0f, 1f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);

            Assert.AreEqual(0f, Layout(kit)[0].X, 1e-5f);
            Assert.AreEqual(Gap, Layout(kit)[0].Y, 1e-5f);
            Assert.Throws<ArgumentNullException>(() => kit.GetCarryLayout(null));
        }

        [Test]
        public void Touch_SideMeasuredFromEmberAtTouch_AnyChargeDirection()
        {
            var kit = Kit();
            emberUnit.Position = new Vector3(5f, 0f, 5f);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitX));

            // +X로 돌진할 때 오른쪽은 -Z. 엠버가 (7,0,5)로 간 뒤 그 1m 앞, 1m 왼쪽(+Z)에 닿는다.
            emberUnit.Position = new Vector3(7f, 0f, 5f);
            Enemy(new Vector3(8f, 0f, 6f));
            kit.Tick(0.05f);

            Assert.AreEqual(-0.8f, Layout(kit)[0].X, 1e-5f);
        }

        [Test]
        public void BehindChargeStart_NotTouched_TemporaryRule()
        {
            var kit = Kit();
            var behind = Enemy(new Vector3(0.5f, 0f, -0.1f));
            var level = Enemy(new Vector3(-1f, 0f, 0f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.05f);

            CollectionAssert.AreEqual(new[] { level }, kit.Carried);
            Assert.AreEqual(TestDefinitions.MaxHealth, behind.CurrentHealth);
            Assert.IsFalse(behind.IsHeld);
            Assert.IsFalse(kit.TryCarry(behind), "이어 닿기로도 닿지 않는다");
        }

        [Test]
        public void TouchDamageDownsTarget_NotCarried()
        {
            var kit = Kit();
            var weak = Enemy(new Vector3(0f, 0f, 1f));
            weak.TakeDamage(new DamageInfo(weak.CurrentHealth - 1, DamageKind.NormalAttack));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.05f);

            Assert.AreEqual(UnitLifeState.Downed, weak.State);
            Assert.AreEqual(0, kit.Carried.Count);
            Assert.IsFalse(weak.IsHeld);
        }

        [Test]
        public void CarriedDownedOrRemoved_LeavesCarried_NotPushedAtEnd()
        {
            var kit = Kit();
            var downed = Enemy(new Vector3(0f, 0f, 1f));
            var removed = Enemy(new Vector3(1f, 0f, 0.5f));
            var stays = Enemy(new Vector3(-1f, 0f, 0.5f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);

            Kill(downed);
            removed.Remove();

            CollectionAssert.AreEqual(new[] { stays }, kit.Carried);
            Assert.AreEqual(1, Layout(kit).Count);
            kit.Tick(TestDefinitions.ChargeDuration);
            kit.FinishCarry();
            CollectionAssert.AreEqual(new[] { stays }, Targets(pushes));
        }

        // ---- 이어 닿기 (TryCarry) ----

        [Test]
        public void TryCarry_UntouchedEnemyBeyondRadius_DamagedOnceAndCarriedInFront()
        {
            var kit = Kit();
            var first = Enemy(new Vector3(0f, 0f, 1f));
            var second = Enemy(new Vector3(0f, 0f, 2.3f));
            var third = Enemy(new Vector3(0.1f, 0f, 3.2f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);
            CollectionAssert.AreEqual(new[] { first }, kit.Carried);

            Assert.IsTrue(kit.TryCarry(second));
            Assert.IsTrue(kit.TryCarry(third));
            Assert.IsFalse(kit.TryCarry(second), "한 번의 돌진에 한 번");

            CollectionAssert.AreEqual(new[] { first, second, third }, kit.Carried);
            Assert.AreEqual(TestDefinitions.MaxHealth - TestDefinitions.ChargeDamage, second.CurrentHealth);
            Assert.AreEqual(TestDefinitions.MaxHealth - TestDefinitions.ChargeDamage, third.CurrentHealth);
            Assert.IsTrue(third.IsHeld);
            var layout = Layout(kit);
            Assert.Less(layout[0].Y, layout[1].Y);
            Assert.Less(layout[1].Y, layout[2].Y);

            // 셋 다 끝까지 끌려가 2.5m씩 밀린다.
            kit.Tick(TestDefinitions.ChargeDuration);
            kit.FinishCarry();
            CollectionAssert.AreEqual(new[] { first, second, third }, Targets(pushes));
        }

        [Test]
        public void TryCarry_AllyDownedNotChargingOrNull_Refused()
        {
            var kit = Kit();
            var ally = registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(0f, 0f, 3f));
            var downed = Enemy(new Vector3(0f, 0f, 3f));
            var later = Enemy(new Vector3(0f, 0f, 3f));
            Kill(downed);

            Assert.IsFalse(kit.TryCarry(later), "돌진 중이 아니다");
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            Assert.IsFalse(kit.TryCarry(ally));
            Assert.IsFalse(kit.TryCarry(downed));
            Assert.IsFalse(kit.TryCarry(emberUnit));
            Assert.Throws<ArgumentNullException>(() => kit.TryCarry(null));
            Assert.AreEqual(0, kit.Carried.Count);
        }

        // ---- 막힘 (TryCarryBlocked) ----

        [Test]
        public void Blocked_OutOfPath_ByWall_OnlyThatEnemyStopsAndStunned_ChargeContinues_NotPushed()
        {
            var kit = Kit();
            var front = Enemy(new Vector3(0f, 0f, 1f));
            var side = Enemy(new Vector3(1.2f, 0f, 0.5f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);
            var health = side.CurrentHealth;

            // 옆 간격 1.2 × 0.8 = 0.96, 엠버의 길(0.8) 밖.
            Assert.IsTrue(kit.TryCarryBlocked(side, null));

            Assert.IsTrue(kit.IsCharging);
            CollectionAssert.AreEqual(new[] { front }, kit.Carried);
            Assert.IsFalse(side.IsHeld);
            Assert.IsTrue(side.IsStunned);
            Assert.AreEqual(health - TestDefinitions.PushBlockedDamage, side.CurrentHealth);
            Assert.IsFalse(kit.TryCarryBlocked(side, null), "이미 놓았다");

            // 벽에 막힌 것은 멈춤이 아니다. 돌진 이동은 그대로다.
            kit.Tick(0.05f);
            Assert.AreEqual(TestDefinitions.ChargeSpeed * 0.05f, kit.ChargeStep.Length(), 1e-5f);

            kit.Tick(TestDefinitions.ChargeDuration);
            kit.FinishCarry();
            CollectionAssert.AreEqual(new[] { front }, Targets(pushes));
            Assert.IsFalse(kit.TryPushBlocked(side, null), "돌진 한 번에 한 번만 기절");
        }

        // 상자(#127): 상자는 부서지고 그 적은 추가 피해와 기절을 받되 계속 끌려간다. 돌진은 잠깐 멈췄다가 이어진다.
        [TestCase(false, TestName = "Blocked_ByCrate_OutOfPath_CrateBreaks_StunnedOnce_StillCarried_ChargePausesThenContinues")]
        [TestCase(true, TestName = "Blocked_ByCrate_InPath_CrateBreaks_StunnedOnce_StillCarried_ChargePausesThenContinues")]
        public void Blocked_ByCrate_CrateBreaks_StunnedOnce_StillCarried_ChargePausesThenContinues(bool inPath)
        {
            var kit = Kit();
            var front = Enemy(new Vector3(0f, 0f, 1f));
            var side = Enemy(new Vector3(1.2f, 0f, 0.5f));
            var crate = new Destructible(10000);
            var ended = 0;
            kit.Hero.Abilities.Get(AbilitySlot.Skill1).Ended += _ => ended++;
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);
            CarriedAhead(kit, front, 0f, 0.93f);
            var hit = inPath ? front : side;
            var other = inPath ? side : front;
            var health = hit.CurrentHealth;
            var step = kit.ChargeStep;

            Assert.IsTrue(kit.TryCarryBlocked(hit, crate));

            Assert.IsTrue(crate.IsBroken);
            Assert.IsTrue(kit.IsCharging);
            Assert.AreEqual(0, ended);
            Assert.AreEqual(step, kit.ChargeStep, "이번 이동은 그대로");
            CollectionAssert.AreEqual(new[] { front, side }, kit.Carried);
            Assert.IsTrue(hit.IsHeld);
            Assert.IsTrue(hit.IsStunned);
            Assert.AreEqual(health - TestDefinitions.PushBlockedDamage, hit.CurrentHealth);
            Assert.IsFalse(other.IsStunned, "닿은 적만");
            Assert.AreEqual(TestDefinitions.MaxHealth - TestDefinitions.ChargeDamage, other.CurrentHealth);

            // 다음 Tick부터 0.03초 멈춘다(돌진 시간은 흐른다).
            kit.Tick(0.02f);
            Assert.AreEqual(Vector3.Zero, kit.ChargeStep);
            kit.Tick(0.02f);
            Assert.AreEqual(TestDefinitions.ChargeSpeed * (0.04f - TestDefinitions.ChargeCrateHitPause),
                kit.ChargeStep.Length(), 1e-4f);

            // 또 상자에 닿으면 그 상자도 부서지고 다시 멈추지만, 추가 피해와 기절은 돌진 한 번에 한 번이다.
            var second = new Destructible(50);
            Assert.IsTrue(kit.TryCarryBlocked(hit, second));
            Assert.IsTrue(second.IsBroken);
            Assert.AreEqual(health - TestDefinitions.PushBlockedDamage, hit.CurrentHealth);
            kit.Tick(0.02f);
            Assert.AreEqual(Vector3.Zero, kit.ChargeStep);

            // 끝까지 끌려가 둘 다 밀린다. 밀리다 벽에 막혀도 이미 기절한 적은 다시 기절하지 않는다.
            kit.Tick(TestDefinitions.ChargeDuration);
            Assert.IsFalse(kit.IsCharging);
            kit.FinishCarry();
            CollectionAssert.AreEqual(new[] { front, side }, Targets(pushes));
            Assert.IsFalse(kit.TryPushBlocked(hit, null), "돌진 한 번에 한 번만 기절");
            Assert.IsTrue(kit.TryPushBlocked(other, null));
        }

        // 끌려가다 상자에 막혀 이미 기절한 적이 끝에 밀리다 다른 상자에 막히면, 그 상자도 부서진다(추가 피해와 기절은 다시 없다).
        [Test]
        public void Blocked_ByCrateWhileCarried_ThenFinalPushIntoAnotherCrate_ThatCrateBreaksToo()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0f, 0f, 1f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);
            Assert.IsTrue(kit.TryCarryBlocked(enemy, new Destructible(50)));
            var health = enemy.CurrentHealth;
            kit.Tick(TestDefinitions.ChargeDuration);
            kit.FinishCarry();
            CollectionAssert.AreEqual(new[] { enemy }, Targets(pushes));
            var crate = new Destructible(10000);

            Assert.IsFalse(kit.TryPushBlocked(enemy, crate));

            Assert.IsTrue(crate.IsBroken);
            Assert.AreEqual(health, enemy.CurrentHealth);
        }

        [Test]
        public void Blocked_ByCrate_ExtraDamageDownsEnemy_LeftBehind_ChargeContinues()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0f, 0f, 1f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);
            enemy.TakeDamage(new DamageInfo(enemy.CurrentHealth - 1, DamageKind.NormalAttack));

            Assert.IsTrue(kit.TryCarryBlocked(enemy, new Destructible(50)));

            Assert.AreNotEqual(UnitLifeState.Alive, enemy.State);
            Assert.AreEqual(0, kit.Carried.Count);
            Assert.IsTrue(kit.IsCharging);
        }

        [Test]
        public void Blocked_InPath_ByWall_WholeRowStunned_ChargeStops_SideEnemyStillPushed()
        {
            var kit = Kit();
            var first = Enemy(new Vector3(0f, 0f, 1f));
            var side = Enemy(new Vector3(-1.2f, 0f, 0.5f));
            var second = Enemy(new Vector3(0.2f, 0f, 2.3f));
            var ended = 0;
            kit.Hero.Abilities.Get(AbilitySlot.Skill1).Ended += _ => ended++;
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);
            Assert.IsTrue(kit.TryCarry(second));

            // 끌려가 이번 이동을 마친 엠버(z 1)의 앞에 놓인 자리.
            CarriedAhead(kit, first, 0f, 0.93f);
            CarriedAhead(kit, second, 0.2f, 1.9f);

            // 줄 맨 앞(second)이 벽에 막혔다. 길에 있는 first도 막힌 것이 되고 돌진이 멈춘다.
            Assert.IsTrue(kit.TryCarryBlocked(second, null));

            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(1, ended);
            Assert.IsTrue(first.IsStunned);
            Assert.IsTrue(second.IsStunned);
            Assert.IsFalse(side.IsStunned);
            Assert.AreEqual(TestDefinitions.MaxHealth - TestDefinitions.ChargeDamage - TestDefinitions.PushBlockedDamage,
                first.CurrentHealth);
            CollectionAssert.AreEqual(new[] { side }, kit.Carried);

            // 일찍 끝나도 막히지 않은 적은 엠버가 멈춘 자리에서 민다.
            kit.FinishCarry();
            CollectionAssert.AreEqual(new[] { side }, Targets(pushes));
            Assert.IsFalse(side.IsHeld);
        }

        // 길인지는 정한 자리(옆 × 0.8)가 아니라 막힌 순간의 실제 옆 위치(Position)로 본다. 길 폭은 0.4 + 0.4 = 0.8.
        [TestCase(0.9f, 0.9f, false, TestName = "Blocked_PathJudgedByActualSide_StoredInPathButActuallyOutside_ChargeContinues")]
        [TestCase(1.2f, 0.5f, true, TestName = "Blocked_PathJudgedByActualSide_StoredOutsideButActuallyInPath_ChargeStops")]
        public void Blocked_PathJudgedByActualSide(float touchSide, float sideWhenBlocked, bool stops)
        {
            Blocked_PathJudgedByActualPosition(touchSide, sideWhenBlocked, 1f, stops);
        }

        // 옆 위치가 길 폭 안이어도, 이번 이동을 마친 엠버 중심보다 앞이 아니면(낮은 프레임에서 엠버가 이번 이동으로 옆·앞을 지나침) 길에 있지 않다.
        [TestCase(0.5f, 0.3f, true, TestName = "Blocked_InPathSide_AheadOfEmber_ChargeStops")]
        [TestCase(0.5f, 0f, false, TestName = "Blocked_InPathSide_BesideEmber_ChargeContinues")]
        [TestCase(0.5f, -0.78f, false, TestName = "Blocked_InPathSide_BehindEmber_ChargeContinues")]
        public void Blocked_InPathSide_JudgedByForwardOfEmber(float sideWhenBlocked, float forwardOfEmber, bool stops)
        {
            Blocked_PathJudgedByActualPosition(0.9f, sideWhenBlocked, forwardOfEmber, stops);
        }

        private void Blocked_PathJudgedByActualPosition(float touchSide, float sideWhenBlocked, float forwardWhenBlocked,
            bool stops)
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(touchSide, 0f, 0.5f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);
            Assert.AreEqual(touchSide * 0.8f, Layout(kit)[0].X, 1e-5f);

            // 엠버는 2m 앞으로 와 있고, 이번 이동(ChargeStep)을 마친 자리가 기준이다.
            emberUnit.Position = new Vector3(0f, 0f, 2f);
            Assert.Greater(kit.ChargeStep.Z, 0f);
            enemy.Position = new Vector3(sideWhenBlocked, 0f, 2f + kit.ChargeStep.Z + forwardWhenBlocked);
            Assert.IsTrue(kit.TryCarryBlocked(enemy, null));

            Assert.AreEqual(!stops, kit.IsCharging);
            Assert.IsTrue(enemy.IsStunned);
            Assert.AreEqual(0, kit.Carried.Count);
        }

        [Test]
        public void Blocked_InPathRow_ReportedByRearEnemy_AlsoBlocksWholeRow()
        {
            var kit = Kit();
            var first = Enemy(new Vector3(0f, 0f, 1f));
            var second = Enemy(new Vector3(0f, 0f, 2.3f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);
            Assert.IsTrue(kit.TryCarry(second));
            CarriedAhead(kit, first, 0f, 0.93f);
            CarriedAhead(kit, second, 0f, 1.9f);

            Assert.IsTrue(kit.TryCarryBlocked(first, null));

            Assert.IsFalse(kit.IsCharging);
            Assert.IsTrue(first.IsStunned);
            Assert.IsTrue(second.IsStunned);
            Assert.AreEqual(0, kit.Carried.Count);
            kit.FinishCarry();
            Assert.AreEqual(0, pushes.Count);
            Assert.Throws<ArgumentNullException>(() => kit.TryCarryBlocked(null, null));
        }

        // ---- 끝날 때 ----

        [Test]
        public void EndByWall_UnblockedPushedFromWhereTheyAre()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(1.2f, 0f, 0.5f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);

            Assert.IsTrue(kit.TryStopAtWall(-Vector3.UnitZ));
            Assert.AreEqual(1, kit.Carried.Count, "끝난 프레임의 마지막 끌고 가기를 위해 바깥 계층이 놓을 때까지 남는다");
            enemy.Position = new Vector3(0.8f, 0f, 2f);
            kit.FinishCarry();

            Assert.AreEqual(1, pushes.Count);
            var expected = ChargePushRule.Direction(Vector3.Zero, Vector3.UnitZ, new Vector3(0.8f, 0f, 2f),
                TestDefinitions.ChargeHitRadius, TestDefinitions.PushMaxAngle) * TestDefinitions.PushDistance;
            Assert.AreEqual(expected, pushes[0].displacement);
            Assert.IsFalse(enemy.IsHeld);
            Assert.AreEqual(0, kit.Carried.Count);
        }

        [Test]
        public void EmberBreaksCrate_ChargeContinues_CarriedHeldUntilEnd_ThenPushed()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(1.2f, 0f, 0.5f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);

            // 엠버가 상자를 부숴도 돌진은 끝나지 않는다(#127). 끌고 가던 적은 그대로 붙잡혀 있고 다치지 않는다.
            Assert.IsTrue(kit.Breaker.TryBreak(new Destructible(50), 0.3f));
            kit.FinishCarry();

            Assert.IsTrue(kit.IsCharging);
            Assert.AreEqual(0, pushes.Count);
            Assert.IsTrue(enemy.IsHeld);
            Assert.IsFalse(enemy.IsStunned);

            kit.Tick(TestDefinitions.ChargeDuration);
            kit.FinishCarry();
            CollectionAssert.AreEqual(new[] { enemy }, Targets(pushes));
        }

        [Test]
        public void FinishCarry_WhileCharging_DoesNothing_NextTickFinishesIfForgotten()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0f, 0f, 1f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);

            kit.FinishCarry();
            Assert.IsTrue(enemy.IsHeld);
            Assert.AreEqual(0, pushes.Count);

            kit.Tick(TestDefinitions.ChargeDuration);
            Assert.IsTrue(enemy.IsHeld, "끝난 Tick에는 아직 놓지 않는다");
            kit.Tick(0.05f);
            Assert.IsFalse(enemy.IsHeld);
            Assert.AreEqual(1, pushes.Count);
        }

        [Test]
        public void EmberDowned_ReleasesWithoutPush()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0f, 0f, 1f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);

            Kill(emberUnit);

            Assert.IsFalse(enemy.IsHeld);
            Assert.AreEqual(0, kit.Carried.Count);
            kit.FinishCarry();
            kit.Tick(0.05f);
            Assert.AreEqual(0, pushes.Count);
        }

        [Test]
        public void EmberRemoved_ReleasesWithoutPush()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0f, 0f, 1f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);

            emberUnit.Remove();
            kit.FinishCarry();

            Assert.IsFalse(enemy.IsHeld);
            Assert.AreEqual(0, pushes.Count);
        }

        [Test]
        public void ReleaseCarry_ReleasesWithoutPush_ChargeUntouched()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0f, 0f, 1f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);

            kit.ReleaseCarry();

            Assert.IsTrue(kit.IsCharging);
            Assert.IsFalse(enemy.IsHeld);
            Assert.AreEqual(0, kit.Carried.Count);
            Assert.IsFalse(kit.TryCarry(enemy), "이번 돌진에서 이미 닿았다");
            kit.Tick(TestDefinitions.ChargeDuration);
            kit.FinishCarry();
            Assert.AreEqual(0, pushes.Count);
        }

        [Test]
        public void FinalPushBlocked_StunnedOncePerCharge()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0f, 0f, 1f));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);
            kit.Tick(TestDefinitions.ChargeDuration);
            kit.FinishCarry();
            Assert.AreEqual(1, pushes.Count);

            Assert.IsTrue(kit.TryPushBlocked(enemy, null));
            Assert.IsTrue(enemy.IsStunned);
            Assert.IsFalse(kit.TryPushBlocked(enemy, null));
        }
    }
}
