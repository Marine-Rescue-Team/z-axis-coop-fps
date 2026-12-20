using System.Collections.Generic;
using Game.Core;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    public partial class EmberKitDriverTests
    {
        private FeedbackTestObjects objects;
        private UnitRegistry registry;

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
            registry = new UnitRegistry();
            finalPushes.Clear();
            realPushHeight = 0f;
            realPushDuration = PushDuration;
            realPushMinScale = 1f;
            maxEnemyY = float.NegativeInfinity;
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        [Test]
        public void Bind_RaisesKitChangedOnce_EvenWhenReplacing()
        {
            var driver = CreateDriver(out var motor);
            var raised = new List<EmberKit>();
            driver.KitChanged += d => raised.Add(d.Kit);
            var first = CreateKit();
            var second = CreateKit();

            driver.Bind(first, motor);
            driver.Bind(second, motor);

            Assert.That(raised, Is.EqualTo(new[] { first, second }));
        }

        [Test]
        public void Unbind_RaisesOnlyWhenBound_AfterKitIsNull()
        {
            var driver = CreateDriver(out var motor);
            var raised = new List<EmberKit>();
            driver.KitChanged += d => raised.Add(d.Kit);

            driver.Unbind();
            Assert.That(raised, Is.Empty);

            driver.Bind(CreateKit(), motor);
            raised.Clear();
            driver.Unbind();
            driver.Unbind();

            Assert.That(raised, Is.EqualTo(new EmberKit[] { null }));
            Assert.That(driver.Kit, Is.Null);
        }

        // ---- 돌진과 지형 (CharacterController 물리) ----
        // 시험용 돌진: 0.5초 동안 10m/s(5m), 한 프레임 0.02초에 0.2m. 끝까지 가면 25프레임 동안 돌진한다.

        private const float Frame = 0.02f;

        // 컨트롤러의 접촉 여유(기본 0.08). 드라이버가 캡슐을 이만큼 올려 두어 원점은 캡슐 바닥보다 이만큼 아래(서 있으면 땅)다(#224).
        // 유닛을 놓는 자리는 캡슐 바닥으로 적고, 원점은 그보다 이만큼 아래에 둔다.
        private const float Skin = 0.08f;

        [Test]
        public void Charge_HeadOnWall_EndsEarly_EmberStaysInFrontOfWall()
        {
            var driver = CreateGroundedEmber(out var motor, out var kit);
            CreateBox("Wall", new Vector3(0f, 1f, 2f), new Vector3(6f, 2f, 0.5f));
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = RunWhileCharging(driver, motor, kit);

            // 벽 면 z=1.75. 엠버(반지름 0.4)는 약 7프레임 만에 닿고, 지속(25프레임)보다 일찍 끝난다.
            Assert.That(frames, Is.LessThan(15));
            Assert.That(motor.transform.position.z, Is.LessThan(1.75f - 0.4f + 0.01f));
            Assert.That(motor.transform.position.z, Is.GreaterThan(1f));
            // 재사용 대기는 벽에 막혀 끝난 그 순간부터 전체(5초)를 센다.
            var cooldown = kit.Hero.Abilities.Get(AbilitySlot.Skill1).CooldownRemaining;
            Assert.That(cooldown, Is.EqualTo(5f));
        }

        [Test]
        public void Charge_WhileCrouched_StandsForTheCharge_CrouchesAgainAfter()
        {
            var driver = CreateGroundedEmber(out var motor, out var kit);
            var controller = motor.GetComponent<CharacterController>();
            // 앉기 키를 계속 누르고 있다.
            motor.SetIntent(new MoveIntent(System.Numerics.Vector3.Zero, false, true));
            motor.Step(Frame);
            Assert.That(motor.IsCrouched, Is.True);

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = 0;
            for (; frames < 200 && kit.IsCharging; frames++)
            {
                driver.Step(Frame);
                motor.Step(Frame);
                Assert.That(motor.IsCrouched, Is.False, "돌진 중에는 서 있다");
                // 캡슐 꼭대기가 원점에서 선 높이(1.8)다(#233).
                Assert.That(controller.center.y + controller.height * 0.5f, Is.EqualTo(1.8f).Within(1e-4f));
            }

            // 끝까지(5m) 가고, 끝난 뒤에는 누르고 있던 앉기로 돌아간다.
            Assert.That(frames, Is.GreaterThanOrEqualTo(24));
            Assert.That(motor.transform.position.z, Is.EqualTo(5f).Within(0.05f));
            driver.Step(Frame);
            motor.Step(Frame);
            Assert.That(motor.IsCrouched, Is.True);
            Assert.That(controller.center.y + controller.height * 0.5f, Is.EqualTo(1.2f).Within(1e-4f));
        }

        [Test]
        public void Charge_CrouchedWhereCannotStand_IsNotUsed_NoCooldown()
        {
            var driver = CreateGroundedEmber(out var motor, out var kit);
            motor.SetIntent(new MoveIntent(System.Numerics.Vector3.Zero, false, true));
            motor.Step(Frame);
            // 앉은 머리(1.2)보다 높고 선 머리(1.8)보다 낮은 천장(아랫면 1.5).
            CreateBox("Ceiling", new Vector3(0f, 1.7f, 0f), new Vector3(4f, 0.4f, 4f));
            Physics.SyncTransforms();
            var start = motor.transform.position;
            var gauge = kit.Hero.Gauge.Current;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.False);
            Assert.That(kit.Hero.Gauge.Current, Is.EqualTo(gauge));
            for (var i = 0; i < 5; i++)
            {
                driver.Step(Frame);
                motor.Step(Frame);
            }

            var charge = kit.Hero.Abilities.Get(AbilitySlot.Skill1);
            Assert.That(kit.IsCharging, Is.False);
            Assert.That(charge.CooldownRemaining, Is.EqualTo(0f));
            Assert.That(charge.IsReady, Is.True);
            Assert.That(kit.Hero.Abilities.CanUse(AbilitySlot.Skill2), Is.True, "공용 간격도 돌지 않는다");
            Assert.That(motor.IsCrouched, Is.True);
            Assert.That(Vector3.Distance(start, motor.transform.position), Is.LessThan(0.01f));

            // 서 있으면(같은 천장 밖) 쓸 수 있다.
            motor.SetIntent(MoveIntent.None);
            motor.GetComponent<CharacterController>().enabled = false;
            motor.transform.position = new Vector3(6f, 0.05f - Skin, 0f);
            motor.GetComponent<CharacterController>().enabled = true;
            Physics.SyncTransforms();
            motor.Step(Frame);
            Assert.That(motor.IsCrouched, Is.False);
            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
        }

        [Test]
        public void Charge_GlancingAlongWall_Slides_GoesFullDuration()
        {
            var driver = CreateGroundedEmber(out var motor, out var kit);

            // 오른쪽 벽 면 x=0.5. 엠버 몸(x 0.4까지)과 0.1m 떨어져 있고, 벽 쪽으로 20도 틀어 돌진해 70도로 스친다.
            CreateBox("Wall", new Vector3(1f, 1f, 3f), new Vector3(1f, 2f, 12f));
            Physics.SyncTransforms();

            var direction = new Vector3(Mathf.Sin(20f * Mathf.Deg2Rad), 0f, Mathf.Cos(20f * Mathf.Deg2Rad));
            Assert.That(driver.UseSkill1(direction), Is.True);
            var frames = RunWhileCharging(driver, motor, kit);

            Assert.That(frames, Is.GreaterThanOrEqualTo(25));
            Assert.That(motor.transform.position.x, Is.LessThan(0.15f));
            Assert.That(motor.transform.position.z, Is.GreaterThan(4f));
        }

        [Test]
        public void Charge_ClimbsStep_GoesFullDuration()
        {
            var driver = CreateGroundedEmber(out var motor, out var kit);

            // 높이 0.2m 턱(stepOffset 0.3 안). 앞면 z=1.5, 길게 이어진다.
            CreateBox("Step", new Vector3(0f, 0.1f, 4.5f), new Vector3(6f, 0.2f, 6f));
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = RunWhileCharging(driver, motor, kit);

            Assert.That(frames, Is.GreaterThanOrEqualTo(25));
            Assert.That(motor.transform.position.y, Is.GreaterThan(0.15f));
            Assert.That(motor.transform.position.z, Is.GreaterThan(4f));
        }

        [Test]
        public void Charge_BlockedByLivingEnemy_DoesNotEnd()
        {
            var driver = CreateGroundedEmber(out var motor, out var kit);

            // 살아 있는 적의 몸(밀리지 않게 이동은 연결하지 않는다)과 그 뒤의 벽. 엠버는 적에 막히지만 벽에는 닿지 않는다.
            var enemy = objects.NewGameObject("Enemy");
            enemy.transform.position = new Vector3(0f, 0.05f, 1.5f);
            var capsule = enemy.AddComponent<CapsuleCollider>();
            capsule.radius = 0.4f;
            capsule.height = 2f;
            capsule.center = new Vector3(0f, 1f, 0f);
            enemy.AddComponent<UnitLink>().Bind(registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Enemy,
                new System.Numerics.Vector3(0f, 0f, 1.5f)));
            CreateBox("Wall", new Vector3(0f, 1f, 2.15f), new Vector3(6f, 2f, 0.5f));
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = RunWhileCharging(driver, motor, kit);

            Assert.That(frames, Is.GreaterThanOrEqualTo(25));
            Assert.That(motor.transform.position.z, Is.LessThan(1.5f - 0.8f + 0.05f));
        }

        // ---- 끌고 가기 (#127, 실제 엠버 수치: 0.4초, 20m/s, 판정 반경 1.5m, 끝날 때 2.5m) ----
        // 끝 밀림은 여기서는 뜨지 않는 수평 밀림(높이 0, 0.15초, #127의 값)으로 돌린다. 띄우는 값(#159)은 아래 Launched_ 테스트가 쓴다.
        // 엠버와 적 모두 반지름 0.4, 접촉 여유 0.08(기본). 정면 적의 자리는 엠버 중심에서 (0.4 + 0.04) × 2 + 0.05 = 0.93m 앞.
        // 프레임마다 Unity 순서대로 돌린다(EmberKitDriver → Knockback → 이동 → 위치를 Unit에 옮김).

        private const float FrontOffset = 0.93f;
        // 거리는 EmberKit.asset과 같은 값(Game.Core.Tests의 TestDefinitions는 이 어셈블리에서 볼 수 없어 따로 적는다).
        private const float PushDistance = 2.5f;
        private const float PushDuration = 0.15f;

        // 돌진 중 상자를 부술 때 멈추는 시간(EmberKit.asset과 같은 값). 상자 하나에 20m/s × 0.03초 = 0.6m 덜 간다.
        private const float CrateHitPause = 0.03f;

        private sealed class TestEnemy
        {
            public Unit Unit;
            public GameObject Body;
            public UnitMotorDriver Motor;
            public UnitLink Link;
            public Knockback Knockback;
            public Vector3 Position => Body.transform.position;
        }

        // CreateRealEmber가 쓰는 끝 밀림의 뜨는 높이와 시간. 기본은 수평 밀림(높이 0, 0.15초)이고, 띄우는 테스트(#159)가 바꾼다.
        private float realPushHeight;
        private float realPushDuration = PushDuration;

        // CreateRealEmber가 쓰는, 처음부터 끝까지 끌려온 적의 세기 비율. 기본 1(끌려간 시간과 무관)이고 세기 테스트(#159)가 바꾼다.
        private float realPushMinScale = 1f;

        // RunFrame이 본 적들의 가장 높은 Y(띄워졌는지 확인).
        private static float maxEnemyY;

        // 끝날 때 민 대상, 그때의 위치, 변위.
        private readonly List<(Unit Target, Vector3 Start, Vector3 Displacement)> finalPushes =
            new List<(Unit, Vector3, Vector3)>();

        [TestCase(60, TestName = "Carry_FrontEnemy_FullDistance_ThenPushedTwoAndHalfMeters_60fps")]
        [TestCase(20, TestName = "Carry_FrontEnemy_FullDistance_ThenPushedTwoAndHalfMeters_20fps")]
        public void Carry_FrontEnemy_FullDistance_ThenPushedTwoAndHalfMeters(int fps)
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var enemy = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));
            var dt = 1f / fps;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var minGap = float.PositiveInfinity;
            var frames = 0;
            for (; frames < 200 && kit.IsCharging; frames++)
            {
                RunFrame(driver, motor, kit, dt, enemy);
                if (kit.IsCharging)
                {
                    Assert.That(enemy.Unit.IsHeld, Is.True, "frame " + frames);
                }

                minGap = Mathf.Min(minGap, Flat(enemy.Position - motor.transform.position).magnitude);
            }

            var emberEnd = motor.transform.position;
            var minGapAfter = float.PositiveInfinity;
            for (var i = 0; i < 30; i++)
            {
                RunFrame(driver, motor, kit, dt, enemy);
                minGapAfter = Mathf.Min(minGapAfter, Flat(enemy.Position - motor.transform.position).magnitude);
            }

            var info = fps + "fps frames=" + frames + " ember=" + emberEnd + " enemy=" + enemy.Position + " minGap=" + minGap
                + " minGapAfter=" + minGapAfter + " emberAfter=" + motor.transform.position;
            TestContext.WriteLine(info);
            Assert.That(frames, Is.GreaterThanOrEqualTo(Mathf.RoundToInt(0.4f / dt)), info);
            Assert.That(emberEnd.z, Is.GreaterThan(7.9f), info);
            Assert.That(minGap, Is.GreaterThan(0.78f), "엠버와 겹치지 않는다. " + info);
            Assert.That(enemy.Unit.CurrentHealth, Is.EqualTo(70), "닿음 피해 30 한 번");
            Assert.That(enemy.Unit.IsHeld, Is.False);
            Assert.That(enemy.Unit.IsStunned, Is.False);

            // 끝까지 끌려가(엠버 앞 면) 엠버가 멈춘 자리에서 앞으로 2.5m.
            AssertFinalPush(enemy, Vector3.forward);
            Assert.That(enemy.Position.z, Is.EqualTo(emberEnd.z + FrontOffset + PushDistance).Within(0.1f), info);
            Assert.That(enemy.Position.x, Is.EqualTo(0f).Within(0.05f), info);

            // 엠버는 멈춘 자리에 남는다. 밀려난 적을 따라가 다시 겹치지 않는다.
            Assert.That(Flat(motor.transform.position - emberEnd).magnitude, Is.LessThan(0.05f), info);
            Assert.That(minGapAfter, Is.GreaterThan(0.78f), info);
        }

        // 줄 선 셋이 끝에 밀릴 때, 돌진 방향으로 앞에 있는 적부터 옮기므로(Knockback.ApplyFrontFirst) 적 오브젝트의 생성 순서나
        // 이동 드라이버가 도는 순서와 상관없이 셋 다 2.5m를 다 간다. reversed는 적을 앞에서부터 만들고 이동도 그 순서로 돌린다.
        [TestCase(60, false, TestName = "Carry_ChainOfThree_AllCarriedFullDistance_AllPushed_60fps")]
        [TestCase(30, false, TestName = "Carry_ChainOfThree_AllCarriedFullDistance_AllPushed_30fps")]
        [TestCase(20, false, TestName = "Carry_ChainOfThree_AllCarriedFullDistance_AllPushed_20fps")]
        [TestCase(60, true, TestName = "Carry_ChainOfThree_AllCarriedFullDistance_AllPushed_ReversedOrder_60fps")]
        [TestCase(30, true, TestName = "Carry_ChainOfThree_AllCarriedFullDistance_AllPushed_ReversedOrder_30fps")]
        [TestCase(20, true, TestName = "Carry_ChainOfThree_AllCarriedFullDistance_AllPushed_ReversedOrder_20fps")]
        public void Carry_ChainOfThree_AllCarriedFullDistance_AllPushed(int fps, bool reversed)
        {
            var driver = CreateRealEmber(out var motor, out var kit);

            // 일렬로 선 셋. 엠버의 판정 반경(1.5m)에는 첫째만 들고, 뒤 둘은 끌려가던 적과 몸이 닿아 함께 끌려간다.
            var spots = new[]
            {
                new Vector3(0f, 0.05f, 1.2f), new Vector3(0.1f, 0.05f, 2.15f), new Vector3(-0.1f, 0.05f, 3.1f)
            };
            var chain = new TestEnemy[3];
            for (var n = 0; n < 3; n++)
            {
                var index = reversed ? 2 - n : n;
                chain[index] = SpawnEnemy(spots[index]);
            }

            var first = chain[0];
            var second = chain[1];
            var third = chain[2];

            // 이동 드라이버가 도는 순서: 만든 순서.
            var stepOrder = reversed ? new[] { third, second, first } : new[] { first, second, third };
            var dt = 1f / fps;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = 0;
            for (; frames < 200 && kit.IsCharging; frames++)
            {
                RunFrame(driver, motor, kit, dt, stepOrder);
            }

            var emberEnd = motor.transform.position;
            RunFrames(driver, motor, kit, dt, 30, stepOrder);

            var info = fps + "fps reversed=" + reversed + " frames=" + frames + " ember=" + emberEnd + " enemies="
                + first.Position + " " + second.Position + " " + third.Position;
            TestContext.WriteLine(info);
            Assert.That(emberEnd.z, Is.GreaterThan(7.9f), info);

            foreach (var enemy in chain)
            {
                Assert.That(enemy.Unit.CurrentHealth, Is.EqualTo(70), info);
                Assert.That(enemy.Unit.IsStunned, Is.False, info);
                Assert.That(enemy.Unit.IsHeld, Is.False, info);
                AssertFinalPush(enemy, null);
            }

            Assert.That(first.Position.z, Is.EqualTo(emberEnd.z + FrontOffset + PushDistance).Within(0.15f), info);
            Assert.That(second.Position.z - first.Position.z, Is.GreaterThan(0.75f), info);
            Assert.That(third.Position.z - second.Position.z, Is.GreaterThan(0.75f), info);
        }

        [TestCase(60, TestName = "Carry_FrontRowIntoWall_AllStunned_ChargeStops_60fps")]
        [TestCase(20, TestName = "Carry_FrontRowIntoWall_AllStunned_ChargeStops_20fps")]
        public void Carry_FrontRowIntoWall_AllStunned_ChargeStops(int fps)
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var first = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));
            var second = SpawnEnemy(new Vector3(0f, 0.05f, 2.15f));
            CreateBox("Wall", new Vector3(0f, 1f, 5.25f), new Vector3(6f, 2f, 0.5f));
            Physics.SyncTransforms();
            var dt = 1f / fps;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = 0;
            for (; frames < 200 && kit.IsCharging; frames++)
            {
                RunFrame(driver, motor, kit, dt, first, second);
            }

            var emberEnd = motor.transform.position;
            var firstEnd = first.Position;
            var secondEnd = second.Position;
            RunFrames(driver, motor, kit, dt, 30, first, second);

            var info = fps + "fps frames=" + frames + " ember=" + emberEnd + " enemies=" + firstEnd + " " + secondEnd;
            TestContext.WriteLine(info);

            // 벽 면 z=5. 줄 맨 앞(second)이 벽에 닿아 줄 전체가 막히고, 엠버는 줄 뒤에서 멈춘다.
            Assert.That(frames, Is.LessThan(Mathf.RoundToInt(0.4f / dt)), info);
            Assert.That(secondEnd.z, Is.InRange(4.4f, 4.65f), info);
            Assert.That(emberEnd.z, Is.InRange(2f, 3.05f), info);
            Assert.That(finalPushes, Is.Empty, "막힌 적은 밀지 않는다");
            foreach (var enemy in new[] { first, second })
            {
                Assert.That(enemy.Unit.IsStunned, Is.True, info);
                Assert.That(enemy.Unit.CurrentHealth, Is.EqualTo(60), "닿음 30 + 막힘 10. " + info);
                Assert.That(enemy.Unit.IsHeld, Is.False, info);
            }

            // 막힌 자리에 남는다.
            Assert.That(Flat(first.Position - firstEnd).magnitude, Is.LessThan(0.05f), info);
            Assert.That(Flat(second.Position - secondEnd).magnitude, Is.LessThan(0.05f), info);
        }

        // 상자(#127): 끌려가던 정면 적이 상자에 닿으면 상자는 부서지고 그 적은 추가 피해와 기절을 받되 계속 끌려간다.
        // 돌진은 0.03초 멈췄다가 이어져 0.4초를 채우고(8 − 0.6 = 7.4m), 끝나면 그 적도 2.5m 밀린다.
        [TestCase(60, TestName = "Carry_FrontEnemyIntoCrate_CrateBreaks_EnemyStunnedOnce_StillCarried_ChargeContinues_60fps")]
        [TestCase(20, TestName = "Carry_FrontEnemyIntoCrate_CrateBreaks_EnemyStunnedOnce_StillCarried_ChargeContinues_20fps")]
        public void Carry_FrontEnemyIntoCrate_CrateBreaks_EnemyStunnedOnce_StillCarried_ChargeContinues(int fps)
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var enemy = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));
            var link = CreateCrate(new Vector3(0f, 1f, 4.3f), new Vector3(1f, 2f, 0.6f));
            Physics.SyncTransforms();
            var damaged = new List<int>();
            enemy.Unit.Damaged += (_, damage) => damaged.Add(damage.Amount);
            var dt = 1f / fps;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = 0;
            var minGap = float.PositiveInfinity;
            for (; frames < 200 && kit.IsCharging; frames++)
            {
                RunFrame(driver, motor, kit, dt, enemy);
                minGap = Mathf.Min(minGap, Flat(enemy.Position - motor.transform.position).magnitude);
                if (kit.IsCharging)
                {
                    Assert.That(enemy.Unit.IsHeld, Is.True, "frame " + frames);
                }
            }

            var emberEnd = motor.transform.position;
            RunFrames(driver, motor, kit, dt, 30, enemy);

            var info = fps + "fps frames=" + frames + " ember=" + emberEnd + " enemy=" + enemy.Position + " minGap=" + minGap;
            TestContext.WriteLine(info);
            Assert.That(link.Destructible.IsBroken, Is.True, info);
            Assert.That(frames, Is.GreaterThanOrEqualTo(Mathf.RoundToInt(0.4f / dt)), "돌진 시간은 그대로. " + info);
            Assert.That(emberEnd.z, Is.EqualTo(8f - 20f * CrateHitPause).Within(0.15f), info);
            Assert.That(minGap, Is.GreaterThan(0.78f), "엠버와 겹치지 않는다. " + info);
            Assert.That(damaged, Is.EqualTo(new[] { 30, 10 }), "닿음 30 + 막힘 10 한 번. " + info);
            Assert.That(enemy.Unit.IsStunned, Is.True, info);
            Assert.That(enemy.Unit.IsHeld, Is.False, info);
            AssertFinalPush(enemy, Vector3.forward);
            Assert.That(enemy.Position.z, Is.EqualTo(emberEnd.z + FrontOffset + PushDistance).Within(0.15f), info);
        }

        [Test]
        public void Carry_SideEnemyIntoPillar_StopsAlone_ChargeContinues()
        {
            var driver = CreateRealEmber(out var motor, out var kit);

            // 옆 간격 1.2 × 0.8 = 0.96이라 엠버의 길(0.8) 밖. 기둥은 그 적의 길에만 있다.
            var enemy = SpawnEnemy(new Vector3(1.2f, 0.05f, 0.5f));
            CreateBox("Pillar", new Vector3(1.2f, 1f, 3.5f), new Vector3(0.6f, 2f, 0.6f));
            Physics.SyncTransforms();
            var dt = 1f / 60f;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = 0;
            for (; frames < 200 && kit.IsCharging; frames++)
            {
                RunFrame(driver, motor, kit, dt, enemy);
            }

            var stoppedAt = enemy.Position;
            RunFrames(driver, motor, kit, dt, 30, enemy);
            var info = "frames=" + frames + " ember=" + motor.transform.position + " enemy=" + enemy.Position;
            TestContext.WriteLine(info);
            Assert.That(motor.transform.position.z, Is.GreaterThan(7.9f), info);
            Assert.That(enemy.Unit.IsStunned, Is.True, info);
            Assert.That(enemy.Unit.CurrentHealth, Is.EqualTo(60), info);
            Assert.That(enemy.Position.z, Is.LessThan(3.2f - 0.4f + 0.05f), info);
            Assert.That(Flat(enemy.Position - stoppedAt).magnitude, Is.LessThan(0.05f), info);
            Assert.That(finalPushes, Is.Empty);
        }

        // 큰 적(반지름 0.65)이 옆 1.3m에 있으면 정한 옆 자리는 1.3 × 0.8 = 1.04로 길 폭(0.44 + 0.69 = 1.13) 안이지만,
        // 기둥에 막힌 순간 실제 옆 위치는 아직 길 밖이다. 길인지는 실제 옆 위치로 보므로 그 적만 멈추고 돌진은 계속된다.
        [TestCase(60, TestName = "Carry_BigSideEnemyIntoPillar_JudgedByActualSide_StopsAlone_60fps")]
        [TestCase(20, TestName = "Carry_BigSideEnemyIntoPillar_JudgedByActualSide_StopsAlone_20fps")]
        public void Carry_BigSideEnemyIntoPillar_JudgedByActualSide_StopsAlone(int fps)
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var enemy = SpawnEnemy(new Vector3(1.3f, 0.05f, 0.3f), 0.65f);
            CreateBox("Pillar", new Vector3(1.3f, 1f, 3.5f), new Vector3(0.6f, 2f, 0.6f));
            Physics.SyncTransforms();
            var dt = 1f / fps;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = 0;
            var side = 0f;
            for (; frames < 200 && kit.IsCharging; frames++)
            {
                RunFrame(driver, motor, kit, dt, enemy);
                if (enemy.Unit.IsStunned && side == 0f)
                {
                    side = enemy.Position.x - motor.transform.position.x;
                }
            }

            RunFrames(driver, motor, kit, dt, 30, enemy);
            var info = fps + "fps frames=" + frames + " ember=" + motor.transform.position + " enemy=" + enemy.Position +
                       " sideWhenBlocked=" + side;
            TestContext.WriteLine(info);
            Assert.That(enemy.Unit.IsStunned, Is.True, info);
            Assert.That(enemy.Unit.CurrentHealth, Is.EqualTo(60), info);
            Assert.That(side, Is.GreaterThanOrEqualTo(1.13f), info);
            Assert.That(motor.transform.position.z, Is.GreaterThan(7.9f), info);
            Assert.That(finalPushes, Is.Empty);
        }

        // 보통 계단(디딤 높이 0.2 < stepOffset 0.3, 깊이 0.4)은 끌려가는 적도 오른다. 한 프레임 이동이 길어 몇 칸 앞의 디딤판에
        // 닿아도 닿은 자리에서 턱인지 본다(ChargeSweep.IsClimbableStep).
        [TestCase(60, TestName = "Carry_FrontEnemyUpStairs_CarriedFullDistance_60fps")]
        [TestCase(20, TestName = "Carry_FrontEnemyUpStairs_CarriedFullDistance_20fps")]
        public void Carry_FrontEnemyUpStairs_CarriedFullDistance(int fps)
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var enemy = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));

            // 첫 디딤판 앞면 z=2.5. 4칸(0.8m) 올라간 뒤 평평한 윗면이 길게 이어진다.
            const float firstZ = 2.5f;
            const float rise = 0.2f;
            const float tread = 0.4f;
            for (var i = 0; i < 4; i++)
            {
                var height = (i + 1) * rise;
                CreateBox("Stair" + i, new Vector3(0f, height * 0.5f, firstZ + (i + 0.5f) * tread),
                    new Vector3(6f, height, tread));
            }

            CreateBox("Top", new Vector3(0f, 0.4f, firstZ + 4f * tread + 5f), new Vector3(6f, 0.8f, 10f));
            Physics.SyncTransforms();
            var dt = 1f / fps;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = 0;
            for (; frames < 200 && kit.IsCharging; frames++)
            {
                RunFrame(driver, motor, kit, dt, enemy);
            }

            var emberEnd = motor.transform.position;
            RunFrames(driver, motor, kit, dt, 30, enemy);
            var info = fps + "fps frames=" + frames + " ember=" + emberEnd + " enemy=" + enemy.Position;
            TestContext.WriteLine(info);
            Assert.That(emberEnd.z, Is.GreaterThan(7.9f), info);
            Assert.That(emberEnd.y, Is.GreaterThan(0.75f), info);
            Assert.That(enemy.Unit.IsStunned, Is.False, info);
            Assert.That(enemy.Unit.CurrentHealth, Is.EqualTo(70), info);
            Assert.That(enemy.Position.y, Is.GreaterThan(0.75f), info);
            AssertFinalPush(enemy, Vector3.forward);
        }

        [Test]
        public void Carry_EmberHitsWall_EarlyEnd_SideEnemyPushedFromThere()
        {
            var driver = CreateRealEmber(out var motor, out var kit);

            // 엠버의 길에만 있는 벽(x -0.6~0.45, 면 z=3). 옆 적(옆 0.96, 몸 x 0.56부터)은 닿지 않는다.
            var enemy = SpawnEnemy(new Vector3(1.2f, 0.05f, 0.5f));
            CreateBox("Wall", new Vector3(-0.075f, 1f, 3.25f), new Vector3(1.05f, 2f, 0.5f));
            Physics.SyncTransforms();
            var dt = 1f / 60f;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = 0;
            for (; frames < 200 && kit.IsCharging; frames++)
            {
                RunFrame(driver, motor, kit, dt, enemy);
            }

            var emberEnd = motor.transform.position;
            RunFrames(driver, motor, kit, dt, 30, enemy);
            var info = "frames=" + frames + " ember=" + emberEnd + " enemy=" + enemy.Position;
            TestContext.WriteLine(info);
            Assert.That(frames, Is.LessThan(24), info);
            Assert.That(emberEnd.z, Is.LessThan(3f), info);
            Assert.That(enemy.Unit.IsStunned, Is.False, info);
            Assert.That(enemy.Unit.IsHeld, Is.False, info);
            AssertFinalPush(enemy, null);
        }

        // 엠버의 길에만 있는 상자(x -0.6~0.45, 면 z=3). 엠버는 부수고 0.03초 멈췄다가 이어 가고, 옆 적은 끝까지 끌려가 밀린다.
        [Test]
        public void Carry_EmberHitsCrate_PausesThenContinues_SideEnemyCarriedToEnd()
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var enemy = SpawnEnemy(new Vector3(1.2f, 0.05f, 0.5f));
            var link = CreateCrate(new Vector3(-0.075f, 1f, 3.25f), new Vector3(1.05f, 2f, 0.5f));
            Physics.SyncTransforms();
            var dt = 1f / 60f;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = 0;
            for (; frames < 200 && kit.IsCharging; frames++)
            {
                RunFrame(driver, motor, kit, dt, enemy);
            }

            var emberEnd = motor.transform.position;
            RunFrames(driver, motor, kit, dt, 30, enemy);
            var info = "frames=" + frames + " ember=" + emberEnd + " enemy=" + enemy.Position;
            TestContext.WriteLine(info);
            Assert.That(link.Destructible.IsBroken, Is.True, info);
            Assert.That(frames, Is.GreaterThanOrEqualTo(24), info);
            Assert.That(emberEnd.z, Is.EqualTo(8f - 20f * CrateHitPause).Within(0.1f), info);
            Assert.That(enemy.Unit.IsStunned, Is.False, info);
            Assert.That(enemy.Unit.CurrentHealth, Is.EqualTo(70), info);
            Assert.That(enemy.Unit.IsHeld, Is.False, info);
            AssertFinalPush(enemy, null);
            Assert.That(enemy.Position.z, Is.GreaterThan(emberEnd.z), info);
        }

        // ---- 엠버가 상자에 닿을 때 (#127): 부수고 잠깐 멈췄다가 이어 간다 ----

        // 상자 면 z=3, 두께 0.5. 돌진 시간(0.4초)은 그대로이고 멈춘 만큼(20m/s × 멈춤) 덜 간다. 멈춘 동안은 움직이지 않는다.
        [TestCase(60, 0.03f, TestName = "Charge_IntoCrate_Breaks_PausesThenContinues_60fps")]
        [TestCase(20, 0.03f, TestName = "Charge_IntoCrate_Breaks_PausesThenContinues_20fps")]
        [TestCase(144, 0.05f, TestName = "Charge_IntoCrate_Breaks_PausesThenContinues_144fps_Pause50ms")]
        [TestCase(60, 0f, TestName = "Charge_IntoCrate_ZeroPause_PassesThrough_FullDistance_60fps")]
        [TestCase(20, 0f, TestName = "Charge_IntoCrate_ZeroPause_PassesThrough_FullDistance_20fps")]
        public void Charge_IntoCrate_Breaks_PausesThenContinues(int fps, float pause)
        {
            var driver = CreateRealEmber(out var motor, out var kit, pause);
            var link = CreateCrate(new Vector3(0f, 1f, 3.25f), new Vector3(1f, 2f, 0.5f));
            Physics.SyncTransforms();
            var dt = 1f / fps;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = 0;
            var stillFrames = 0;
            var brokenAtZ = float.NaN;
            for (; frames < 400 && kit.IsCharging; frames++)
            {
                var before = motor.transform.position.z;
                RunFrame(driver, motor, kit, dt);
                if (link.Destructible.IsBroken && float.IsNaN(brokenAtZ))
                {
                    brokenAtZ = motor.transform.position.z;
                }

                if (motor.transform.position.z - before < 1e-4f)
                {
                    stillFrames++;
                }
            }

            var end = motor.transform.position;
            RunFrames(driver, motor, kit, dt, 10);
            var info = fps + "fps pause=" + pause + " frames=" + frames + " end=" + end + " brokenAtZ=" + brokenAtZ
                + " stillFrames=" + stillFrames;
            TestContext.WriteLine(info);
            Assert.That(link.Destructible.IsBroken, Is.True, info);
            Assert.That(frames, Is.InRange(Mathf.RoundToInt(0.4f / dt), Mathf.RoundToInt(0.4f / dt) + 1),
                "돌진 시간은 늘지도 줄지도 않는다. " + info);
            Assert.That(end.z, Is.EqualTo(8f - 20f * pause).Within(0.1f), info);
            Assert.That(motor.transform.position.z, Is.EqualTo(end.z).Within(0.01f), "끝난 뒤에는 움직이지 않는다. " + info);
            if (pause > 0f)
            {
                // 닿은 자리(상자 면 앞)에서 멈춘다. 멈춤이 한 프레임보다 길면 그동안 전혀 움직이지 않는 프레임이 있다.
                Assert.That(brokenAtZ, Is.InRange(3f - 0.4f - 0.15f, 3f - 0.4f + 0.01f + 20f * Mathf.Max(0f, dt - pause)), info);
                Assert.That(stillFrames, Is.GreaterThanOrEqualTo(Mathf.FloorToInt(pause / dt) - 1), info);
            }
            else
            {
                Assert.That(stillFrames, Is.EqualTo(0), info);
            }
        }

        // 지속이 끝나는 마지막 프레임의 이동 거리 안에 상자 둘이 있어도(엠버 중심이 7.75와 7.9에서 닿는다) 둘 다 부수고 끝까지 간다.
        // 마지막 프레임에는 IsCharging이 이미 false지만 그 프레임의 이동은 남아 있다(멈춤 0: 줄지 않은 ChargeStep까지 살핀다).
        [TestCase(60, TestName = "Charge_TwoCratesWithinLastFrameStep_ZeroPause_BothBroken_FullDistance_60fps")]
        [TestCase(20, TestName = "Charge_TwoCratesWithinLastFrameStep_ZeroPause_BothBroken_FullDistance_20fps")]
        public void Charge_TwoCratesWithinLastFrameStep_ZeroPause_BothBroken_FullDistance(int fps)
        {
            var driver = CreateRealEmber(out var motor, out var kit, 0f);
            var first = CreateCrate(new Vector3(0f, 1f, 8.2f), new Vector3(1f, 2f, 0.1f));
            var second = CreateCrate(new Vector3(0f, 1f, 8.35f), new Vector3(1f, 2f, 0.1f));
            Physics.SyncTransforms();
            var dt = 1f / fps;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = 0;
            for (; frames < 200 && kit.IsCharging; frames++)
            {
                RunFrame(driver, motor, kit, dt);
            }

            RunFrames(driver, motor, kit, dt, 5);
            var info = fps + "fps frames=" + frames + " end=" + motor.transform.position;
            TestContext.WriteLine(info);
            Assert.That(first.Destructible.IsBroken, Is.True, info);
            Assert.That(second.Destructible.IsBroken, Is.True, info);
            Assert.That(motor.transform.position.z, Is.EqualTo(8f).Within(0.05f), info);
        }

        [TestCase(60, TestName = "Charge_TwoCratesInARow_PausesAtEach_60fps")]
        [TestCase(20, TestName = "Charge_TwoCratesInARow_PausesAtEach_20fps")]
        public void Charge_TwoCratesInARow_PausesAtEach(int fps)
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var first = CreateCrate(new Vector3(0f, 1f, 2.25f), new Vector3(1f, 2f, 0.5f));
            var second = CreateCrate(new Vector3(0f, 1f, 5.25f), new Vector3(1f, 2f, 0.5f));
            Physics.SyncTransforms();
            var dt = 1f / fps;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = 0;
            for (; frames < 200 && kit.IsCharging; frames++)
            {
                RunFrame(driver, motor, kit, dt);
            }

            var info = fps + "fps frames=" + frames + " end=" + motor.transform.position;
            TestContext.WriteLine(info);
            Assert.That(first.Destructible.IsBroken, Is.True, info);
            Assert.That(second.Destructible.IsBroken, Is.True, info);
            Assert.That(frames, Is.InRange(Mathf.RoundToInt(0.4f / dt), Mathf.RoundToInt(0.4f / dt) + 1), info);
            Assert.That(motor.transform.position.z, Is.EqualTo(8f - 2f * 20f * CrateHitPause).Within(0.15f), info);
        }

        [TestCase(60, TestName = "Charge_CrateThenWall_BreaksCrate_StillStopsAtWall_60fps")]
        [TestCase(20, TestName = "Charge_CrateThenWall_BreaksCrate_StillStopsAtWall_20fps")]
        public void Charge_CrateThenWall_BreaksCrate_StillStopsAtWall(int fps)
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var link = CreateCrate(new Vector3(0f, 1f, 2.25f), new Vector3(1f, 2f, 0.5f));
            CreateBox("Wall", new Vector3(0f, 1f, 5.25f), new Vector3(6f, 2f, 0.5f));
            Physics.SyncTransforms();
            var dt = 1f / fps;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = 0;
            for (; frames < 200 && kit.IsCharging; frames++)
            {
                RunFrame(driver, motor, kit, dt);
            }

            var end = motor.transform.position;
            RunFrames(driver, motor, kit, dt, 10);
            var info = fps + "fps frames=" + frames + " end=" + end;
            TestContext.WriteLine(info);
            Assert.That(link.Destructible.IsBroken, Is.True, info);

            // 벽 면 z=5. 벽은 그대로 돌진을 끝낸다(0.4초를 채우지 않는다).
            Assert.That(frames, Is.LessThan(Mathf.RoundToInt(0.4f / dt)), info);
            Assert.That(motor.transform.position.z, Is.InRange(4.2f, 5f - 0.4f + 0.01f), info);
        }

        [Test]
        public void Carry_EmberDowned_EnemyReleasedInPlace_NoPush()
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var enemy = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));
            var dt = 1f / 60f;
            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            RunFrames(driver, motor, kit, dt, 6, enemy);
            Assert.That(enemy.Unit.IsHeld, Is.True);

            kit.Hero.Unit.TakeDamage(new DamageInfo(kit.Hero.Unit.CurrentHealth, DamageKind.NormalAttack));
            var releasedAt = enemy.Position;
            RunFrames(driver, motor, kit, dt, 30, enemy);

            Assert.That(enemy.Unit.IsHeld, Is.False);
            Assert.That(finalPushes, Is.Empty);
            Assert.That(Flat(enemy.Position - releasedAt).magnitude, Is.LessThan(0.05f));
        }

        [Test]
        public void Carry_Unbind_EnemyReleased_NoPush()
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var enemy = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));
            var dt = 1f / 60f;
            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            RunFrames(driver, motor, kit, dt, 6, enemy);
            Assert.That(enemy.Unit.IsHeld, Is.True);

            driver.Unbind();

            Assert.That(enemy.Unit.IsHeld, Is.False);
            Assert.That(kit.Carried, Is.Empty);
            Assert.That(kit.BodyRadius, Is.Null);
            Assert.That(finalPushes, Is.Empty);
        }

        [Test]
        public void Carry_CarriedEnemyDowned_LeftBehind_OthersContinue()
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var front = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));
            var side = SpawnEnemy(new Vector3(1.2f, 0.05f, 0.5f));
            var dt = 1f / 60f;
            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            RunFrames(driver, motor, kit, dt, 6, front, side);
            Assert.That(kit.Carried.Count, Is.EqualTo(2));

            side.Unit.TakeDamage(new DamageInfo(side.Unit.CurrentHealth, DamageKind.NormalAttack));
            for (var i = 0; i < 200 && kit.IsCharging; i++)
            {
                RunFrame(driver, motor, kit, dt, front, side);
            }

            RunFrames(driver, motor, kit, dt, 30, front, side);
            Assert.That(motor.transform.position.z, Is.GreaterThan(7.9f));
            Assert.That(side.Unit.IsHeld, Is.False);
            Assert.That(side.Position.z, Is.LessThan(3f), "쓰러진 자리에 남는다");
            Assert.That(finalPushes.ConvertAll(p => p.Target), Is.EqualTo(new[] { front.Unit }));
        }

        // ---- 끝날 때 2.5m 밀어내기가 막힐 때 ----

        // 끝까지 끌려간 적(약 z 8.93, 앞 면 9.33)이 2.5m(16.7m/s) 밀리다 벽에 막힌다. 가까운 벽(면 z=10)과 거의 끝에서 닿는
        // 얇은 벽(면 z=11.2, 두께 0.1m). 한 프레임 이동이 0.28m(60fps), 0.83m(20fps), 남은 거리 전부(끊긴 프레임)여도
        // 벽을 뚫지 않고 막힘을 놓치지 않는다. pushDt가 0이면 미는 동안에도 돌진과 같은 프레임 길이다.
        [TestCase(60, 0f, 10f, 0.5f, TestName = "FinalPush_IntoWall_ExtraDamageAndStunOnce_60fps")]
        [TestCase(20, 0f, 10f, 0.5f, TestName = "FinalPush_IntoWall_ExtraDamageAndStunOnce_20fps")]
        [TestCase(60, 0f, 11.2f, 0.1f, TestName = "FinalPush_IntoFarThinWall_ExtraDamageAndStunOnce_60fps")]
        [TestCase(20, 0f, 11.2f, 0.1f, TestName = "FinalPush_IntoFarThinWall_ExtraDamageAndStunOnce_20fps")]
        [TestCase(60, 0.2f, 11.2f, 0.1f, TestName = "FinalPush_IntoFarThinWall_ExtraDamageAndStunOnce_FrameHitch")]
        public void FinalPush_IntoWall_ExtraDamageAndStunOnce(int fps, float pushDt, float wallFace, float wallThickness)
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var enemy = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));
            CreateBox("Wall", new Vector3(0f, 1f, wallFace + wallThickness * 0.5f), new Vector3(6f, 2f, wallThickness));
            Physics.SyncTransforms();
            var damaged = new List<int>();
            enemy.Unit.Damaged += (_, damage) => damaged.Add(damage.Amount);
            var dt = 1f / fps;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            for (var i = 0; i < 200 && kit.IsCharging; i++)
            {
                RunFrame(driver, motor, kit, dt, enemy);
            }

            var maxZ = enemy.Position.z;
            var frameDt = pushDt > 0f ? pushDt : dt;
            for (var i = 0; i < Mathf.CeilToInt(0.6f / frameDt); i++)
            {
                RunFrame(driver, motor, kit, frameDt, enemy);
                maxZ = Mathf.Max(maxZ, enemy.Position.z);
            }

            var info = "enemy=" + enemy.Position + " maxZ=" + maxZ + " damaged=" + string.Join(",", damaged);
            TestContext.WriteLine(info);
            Assert.That(finalPushes.Count, Is.EqualTo(1), info);
            Assert.That(damaged, Is.EqualTo(new[] { 30, 10 }), info);
            Assert.That(enemy.Unit.IsStunned, Is.True, info);
            Assert.That(maxZ, Is.LessThan(wallFace - 0.4f + 0.01f), "벽 면을 넘지 않는다. " + info);
            Assert.That(enemy.Position.z, Is.GreaterThan(wallFace - 0.4f - 0.15f), "벽 앞까지 가서 멈춘다. " + info);
        }

        // 끌려가다 상자(면 z=4)에 막혀 이미 기절한 적이, 끝에 밀리다 만난 다음 상자(면 z=10)도 부순다. 추가 피해와 기절은 한 번뿐이다.
        [TestCase(60, TestName = "FinalPush_EnemyAlreadyBlockedByCrateWhileCarried_IntoAnotherCrate_BreaksIt_60fps")]
        [TestCase(20, TestName = "FinalPush_EnemyAlreadyBlockedByCrateWhileCarried_IntoAnotherCrate_BreaksIt_20fps")]
        public void FinalPush_EnemyAlreadyBlockedByCrateWhileCarried_IntoAnotherCrate_BreaksIt(int fps)
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var enemy = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));
            var carriedInto = CreateCrate(new Vector3(0f, 1f, 4.3f), new Vector3(1f, 2f, 0.6f));
            var pushedInto = CreateCrate(new Vector3(0f, 1f, 10.3f), new Vector3(1f, 2f, 0.6f));
            Physics.SyncTransforms();
            var damaged = new List<int>();
            enemy.Unit.Damaged += (_, damage) => damaged.Add(damage.Amount);
            var dt = 1f / fps;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            RunFrames(driver, motor, kit, dt, Mathf.CeilToInt(1f / dt), enemy);

            var info = fps + "fps ember=" + motor.transform.position + " enemy=" + enemy.Position;
            TestContext.WriteLine(info);
            Assert.That(carriedInto.Destructible.IsBroken, Is.True, info);
            Assert.That(pushedInto.Destructible.IsBroken, Is.True, "끝 밀림이 만난 상자도 부서진다. " + info);
            Assert.That(finalPushes.Count, Is.EqualTo(1), info);
            Assert.That(damaged, Is.EqualTo(new[] { 30, 10 }), "추가 피해는 한 번. " + info);
            Assert.That(enemy.Unit.IsStunned, Is.True, info);
        }

        [Test]
        public void FinalPush_IntoCrate_CrateBreaksAndEnemyStunned()
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var enemy = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));
            var link = CreateCrate(new Vector3(0f, 1f, 10.3f), new Vector3(1f, 2f, 0.6f));
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            RunFrames(driver, motor, kit, 1f / 60f, 60, enemy);

            Assert.That(finalPushes.Count, Is.EqualTo(1));
            Assert.That(link.Destructible.IsBroken, Is.True);
            Assert.That(enemy.Unit.IsStunned, Is.True);
        }

        [Test]
        public void FinalPush_IntoAnotherEnemy_NotStunned()
        {
            var driver = CreateRealEmber(out var motor, out var kit);

            // 끝까지 끌려간 적 앞에 판정에도 이어 닿기에도 걸리지 않는 다른 적이 서 있다. 유닛에 막힌 것은 막힘이 아니다.
            var enemy = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));
            var other = SpawnEnemy(new Vector3(0f, 0.05f, 10.3f));

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            RunFrames(driver, motor, kit, 1f / 60f, 60, enemy, other);

            Assert.That(finalPushes.ConvertAll(p => p.Target), Is.EqualTo(new[] { enemy.Unit }));
            Assert.That(enemy.Unit.IsStunned, Is.False);
            Assert.That(other.Unit.IsStunned, Is.False);
            Assert.That(other.Unit.CurrentHealth, Is.EqualTo(100));
        }

        // 끝날 때 민 변위가 기대 방향(null이면 ChargePushRule 공식)이고 2.5m이며, 그만큼 옮겨졌는지.
        private void AssertFinalPush(TestEnemy enemy, Vector3? expectedDirection, float tolerance = 0.06f)
        {
            var found = finalPushes.FindAll(p => p.Target == enemy.Unit);
            Assert.That(found.Count, Is.EqualTo(1), "끝날 때 한 번 민다");
            var push = found[0];
            Assert.That(push.Displacement.magnitude, Is.EqualTo(PushDistance).Within(1e-4f));
            if (expectedDirection.HasValue)
            {
                Assert.That(Vector3.Distance(push.Displacement, expectedDirection.Value * PushDistance), Is.LessThan(1e-3f));
            }

            var moved = Flat(enemy.Position - push.Start);
            TestContext.WriteLine("push moved " + moved.magnitude.ToString("0.000") + " of " +
                push.Displacement.magnitude.ToString("0.000"));
            Assert.That(Vector3.Distance(moved, push.Displacement), Is.LessThan(tolerance),
                "start=" + push.Start + " now=" + enemy.Position + " push=" + push.Displacement);
        }

        private static Vector3 Flat(Vector3 value)
        {
            value.y = 0f;
            return value;
        }

        private EmberKitDriver CreateRealEmber(out UnitMotorDriver motor, out EmberKit kit,
            float crateHitPause = CrateHitPause)
        {
            var driver = CreateGroundedEmber(out motor, out kit, 20f, 0.4f, 10, 1.5f, PushDistance, realPushDuration, 30,
                crateHitPause, realPushHeight, realPushMinScale);
            kit.ChargePushed += (target, displacement) =>
            {
                UnitLink.TryFind(target, out var link);
                finalPushes.Add((target, link.transform.position, displacement.ToUnity()));
            };
            return driver;
        }

        // 바닥에 선 적. position은 캡슐 바닥 자리다. 몇 프레임 돌려 땅에 붙인다.
        private TestEnemy SpawnEnemy(Vector3 position, float radius = 0.4f)
        {
            var unit = CreateEnemy(position, out var body, out var enemyMotor, radius);
            Physics.SyncTransforms();
            for (var i = 0; i < 3; i++)
            {
                enemyMotor.Step(Frame);
            }

            var link = body.GetComponent<UnitLink>();
            link.SyncPosition();
            return new TestEnemy { Unit = unit, Body = body, Motor = enemyMotor, Link = link };
        }

        private DestructibleLink CreateCrate(Vector3 position, Vector3 size)
        {
            var crate = objects.NewGameObject("Crate");
            crate.AddComponent<BoxCollider>();
            crate.transform.position = position;
            crate.transform.localScale = size;
            var link = crate.AddComponent<DestructibleLink>();
            link.ResetNew();
            return link;
        }

        private static void RunFrames(EmberKitDriver driver, UnitMotorDriver motor, EmberKit kit, float dt, int count,
            params TestEnemy[] enemies)
        {
            for (var i = 0; i < count; i++)
            {
                RunFrame(driver, motor, kit, dt, enemies);
            }
        }

        // Unity의 한 프레임: EmberKitDriver(-10) → Knockback(-5) → 이동(0) → LateUpdate(위치를 Unit에 옮김).
        private static void RunFrame(EmberKitDriver driver, UnitMotorDriver motor, EmberKit kit, float dt,
            params TestEnemy[] enemies)
        {
            driver.Step(dt);

            // 앞에서부터 밀기(돌진 끝 밀림)는 프레임마다 한 번, 처음 도는 Knockback의 Update가 모두를 순서대로 옮긴다.
            Knockback.StepFrontFirst(dt);
            foreach (var enemy in enemies)
            {
                if (enemy.Knockback == null)
                {
                    enemy.Knockback = enemy.Body.GetComponent<Knockback>();
                }

                if (enemy.Knockback != null)
                {
                    enemy.Knockback.Step(dt);
                }
            }

            motor.Step(dt);
            foreach (var enemy in enemies)
            {
                enemy.Motor.Step(dt);
            }

            kit.Hero.Unit.Position = motor.transform.position.ToNumerics();
            foreach (var enemy in enemies)
            {
                enemy.Link.SyncPosition();
                maxEnemyY = Mathf.Max(maxEnemyY, enemy.Position.y);
            }
        }

        // ---- 끝 밀림을 띄워서(#159, EmberKit.asset과 같은 값): 0.25초 동안 2.5m를 가며 0.5m까지 뜬다. ----
        // #127에서 확인한 것들이 그대로여야 한다.

        private const float LaunchHeight = 0.5f;
        private const float LaunchDuration = 0.25f;

        // 적이 서 있을 때의 원점 Y(땅).
        private const float StandingY = 0f;

        private void UseLaunchedPush()
        {
            realPushHeight = LaunchHeight;
            realPushDuration = LaunchDuration;
        }

        // 정면 적: 설정 거리만큼 가고, 설정 높이까지 떴다가 내려오며, 엠버가 따라가 겹치지 않는다. 착지 뒤 붙잡힘이 남지 않는다.
        [TestCase(60, TestName = "Launched_FrontEnemy_PushedTwoAndHalfMeters_RisesHalfMeter_60fps")]
        [TestCase(20, TestName = "Launched_FrontEnemy_PushedTwoAndHalfMeters_RisesHalfMeter_20fps")]
        public void Launched_FrontEnemy_PushedTwoAndHalfMeters_RisesHalfMeter(int fps)
        {
            UseLaunchedPush();
            Carry_FrontEnemy_FullDistance_ThenPushedTwoAndHalfMeters(fps);
            Assert.That(maxEnemyY, Is.EqualTo(StandingY + LaunchHeight).Within(0.04f));
        }

        // 줄 선 셋: 순서·프레임 길이와 상관없이 모두 설정 거리만큼 가고 서로 겹치지 않는다. 셋 다 뜬다.
        [TestCase(60, false, TestName = "Launched_ChainOfThree_AllPushed_60fps")]
        [TestCase(30, false, TestName = "Launched_ChainOfThree_AllPushed_30fps")]
        [TestCase(20, false, TestName = "Launched_ChainOfThree_AllPushed_20fps")]
        [TestCase(60, true, TestName = "Launched_ChainOfThree_AllPushed_ReversedOrder_60fps")]
        [TestCase(30, true, TestName = "Launched_ChainOfThree_AllPushed_ReversedOrder_30fps")]
        [TestCase(20, true, TestName = "Launched_ChainOfThree_AllPushed_ReversedOrder_20fps")]
        public void Launched_ChainOfThree_AllPushed(int fps, bool reversed)
        {
            UseLaunchedPush();
            Carry_ChainOfThree_AllCarriedFullDistance_AllPushed(fps, reversed);
            Assert.That(maxEnemyY, Is.EqualTo(StandingY + LaunchHeight).Within(0.04f));
        }

        // 날아가다 벽에 막힘: 추가 피해와 기절 한 번, 벽을 넘지 않는다(얇은 벽, 낮은 프레임, 끊긴 프레임). 그 자리에 떨어진다.
        [TestCase(60, 0f, 10f, 0.5f, TestName = "Launched_IntoWall_ExtraDamageAndStunOnce_60fps")]
        [TestCase(20, 0f, 10f, 0.5f, TestName = "Launched_IntoWall_ExtraDamageAndStunOnce_20fps")]
        [TestCase(60, 0f, 11.2f, 0.1f, TestName = "Launched_IntoFarThinWall_ExtraDamageAndStunOnce_60fps")]
        [TestCase(20, 0f, 11.2f, 0.1f, TestName = "Launched_IntoFarThinWall_ExtraDamageAndStunOnce_20fps")]
        [TestCase(60, 0.2f, 11.2f, 0.1f, TestName = "Launched_IntoFarThinWall_ExtraDamageAndStunOnce_FrameHitch")]
        [TestCase(20, 0f, 10.6f, 0.05f, TestName = "Launched_IntoVeryThinWall_ExtraDamageAndStunOnce_20fps")]
        public void Launched_IntoWall_ExtraDamageAndStunOnce(int fps, float pushDt, float wallFace, float wallThickness)
        {
            UseLaunchedPush();
            FinalPush_IntoWall_ExtraDamageAndStunOnce(fps, pushDt, wallFace, wallThickness);

            var enemy = finalPushes[0].Target;
            UnitLink.TryFind(enemy, out var link);
            Assert.That(maxEnemyY, Is.GreaterThan(StandingY + 0.05f), "막히기 전에 떠 있었다");
            Assert.That(link.transform.position.y, Is.LessThan(StandingY + 0.05f), "그 자리에 떨어졌다");
            Assert.That(enemy.IsHeld, Is.False);
            Assert.That(link.GetComponent<UnitMotorDriver>().IsLaunched, Is.False);
        }

        // 날아가다 상자에 닿으면 상자가 부서지고 기절한다. 끌려가다 이미 한 번 막힌 적이어도 상자는 부서진다.
        [TestCase(60, TestName = "Launched_EnemyAlreadyBlockedByCrateWhileCarried_IntoAnotherCrate_BreaksIt_60fps")]
        [TestCase(20, TestName = "Launched_EnemyAlreadyBlockedByCrateWhileCarried_IntoAnotherCrate_BreaksIt_20fps")]
        public void Launched_EnemyAlreadyBlockedByCrateWhileCarried_IntoAnotherCrate_BreaksIt(int fps)
        {
            UseLaunchedPush();
            FinalPush_EnemyAlreadyBlockedByCrateWhileCarried_IntoAnotherCrate_BreaksIt(fps);
        }

        [Test]
        public void Launched_IntoCrate_CrateBreaksAndEnemyStunned()
        {
            UseLaunchedPush();
            FinalPush_IntoCrate_CrateBreaksAndEnemyStunned();
            Assert.That(finalPushes[0].Target.IsHeld, Is.False);
        }

        // 다른 유닛에 막힌 것은 막힘이 아니다(띄워도 같다).
        [Test]
        public void Launched_IntoAnotherEnemy_NotStunned()
        {
            UseLaunchedPush();
            FinalPush_IntoAnotherEnemy_NotStunned();
        }

        // 옆 적은 띄워도 최대 30도 대각선(수평 방향 기준)으로 밀린다.
        [Test]
        public void Launched_SideEnemy_PushedDiagonally_Rises()
        {
            UseLaunchedPush();
            var driver = CreateRealEmber(out var motor, out var kit);
            var enemy = SpawnEnemy(new Vector3(1.2f, 0.05f, 1.5f));

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            RunFrames(driver, motor, kit, 1f / 60f, 90, enemy);

            Assert.That(finalPushes.Count, Is.EqualTo(1));
            var push = finalPushes[0].Displacement;
            var angle = Vector3.Angle(Vector3.forward, push);
            TestContext.WriteLine("angle=" + angle + " push=" + push + " enemy=" + enemy.Position);
            Assert.That(push.y, Is.EqualTo(0f));
            Assert.That(push.x, Is.GreaterThan(0.1f));
            Assert.That(angle, Is.LessThanOrEqualTo(30f + 1e-3f));
            AssertFinalPush(enemy, null);
            Assert.That(maxEnemyY, Is.EqualTo(StandingY + LaunchHeight).Within(0.04f));
            Assert.That(enemy.Unit.IsHeld, Is.False);
        }

        // 높은 곳 끝에서 밀리면 띄워져 밖으로 나가 아래로 떨어진다.
        [Test]
        public void Launched_OffLedge_FallsDown()
        {
            UseLaunchedPush();

            // 엠버는 z 8에서 멈추고 적은 z 8.93 → 11.43까지 밀린다. 높은 바닥은 z 10에서 끝난다.
            CreateBox("High", new Vector3(0f, 1f, -5f), new Vector3(6f, 2f, 30f));
            var driver = CreateDriver(out var motor);
            var controller = motor.GetComponent<CharacterController>();
            controller.radius = 0.4f;
            controller.height = 1.8f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            CreateBox("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
            motor.transform.position = new Vector3(0f, 2.05f - Skin, 0f);
            motor.Initialize(MotorSettings.Default);
            var kit = CreateKit(20f, 0.4f, 10, 1.5f, PushDistance, LaunchDuration, 30, CrateHitPause, LaunchHeight);
            driver.Bind(kit, motor);
            Physics.SyncTransforms();
            for (var i = 0; i < 3; i++)
            {
                motor.Step(Frame);
            }

            var enemy = SpawnEnemy(new Vector3(0f, 2.05f, 1.2f));

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            RunFrames(driver, motor, kit, 1f / 60f, 150, enemy);

            TestContext.WriteLine("ember=" + motor.transform.position + " enemy=" + enemy.Position);
            Assert.That(motor.transform.position.y, Is.GreaterThan(1.9f), "엠버는 위에 남는다");
            Assert.That(enemy.Position.y, Is.LessThan(0.2f), "적은 아래로 떨어진다");
            Assert.That(enemy.Position.z, Is.GreaterThan(10.4f));
            Assert.That(enemy.Unit.IsHeld, Is.False);
            Assert.That(enemy.Motor.IsLaunched, Is.False);
        }

        // ---- 끝 밀림의 세기(#159): 오래 끌려온 적일수록 약하게. EmberKit.asset과 같은 값(처음부터 끌려온 적 0.3배). ----

        private const float MinScale = 0.3f;

        private void UseWeakenedPush()
        {
            UseLaunchedPush();
            realPushMinScale = MinScale;
        }

        // 돌진을 끝까지 보낸 뒤 끝 밀림을 돌리며 enemy가 떠 있던 시간(초)과 가장 높이 뜬 높이(선 자리 기준, m)를 잰다.
        private (float AirTime, float Peak) RunPush(EmberKitDriver driver, UnitMotorDriver motor, EmberKit kit, float dt,
            TestEnemy enemy, params TestEnemy[] all)
        {
            for (var frames = 0; frames < 200 && kit.IsCharging; frames++)
            {
                RunFrame(driver, motor, kit, dt, all);
            }

            var airTime = 0f;
            var peak = 0f;
            for (var i = 0; i < Mathf.RoundToInt(0.75f / dt); i++)
            {
                RunFrame(driver, motor, kit, dt, all);
                if (enemy.Motor.IsLaunched)
                {
                    airTime += dt;
                }

                peak = Mathf.Max(peak, enemy.Position.y - StandingY);
            }

            return (airTime, peak);
        }

        // 떠 있던 시간이 기대값(설정 시간 × √세기)인지. 프레임 끝에서만 재므로 두 프레임까지 어긋날 수 있다.
        // 20fps는 한 프레임(0.05초)이 떠 있는 시간에 비해 너무 길어 재지 않는다(시간 공식은 LaunchArcTests가 본다).
        private static void AssertAirTime(float airTime, float expected, int fps)
        {
            if (fps >= 60)
            {
                Assert.That(airTime, Is.EqualTo(expected).Within(2f / fps));
            }
        }

        // 끝날 때 민 변위가 설정 거리 × 세기이고 그만큼 옮겨졌는지.
        private void AssertWeakenedPush(TestEnemy enemy, float scale, float tolerance = 0.06f)
        {
            var found = finalPushes.FindAll(p => p.Target == enemy.Unit);
            Assert.That(found.Count, Is.EqualTo(1), "끝날 때 한 번 민다");
            var push = found[0];
            Assert.That(push.Displacement.magnitude, Is.EqualTo(PushDistance * scale).Within(1e-3f));
            var moved = Flat(enemy.Position - push.Start);
            Assert.That(Vector3.Distance(moved, push.Displacement), Is.LessThan(tolerance),
                "start=" + push.Start + " now=" + enemy.Position + " push=" + push.Displacement);
        }

        // 처음부터 끌려온 정면 적: 거리와 높이가 0.3배(0.75m, 0.15m), 시간은 √0.3배(0.25초 → 약 0.137초).
        [TestCase(60, TestName = "Weakened_EnemyCarriedFromStart_PushedMinScale_60fps")]
        [TestCase(20, TestName = "Weakened_EnemyCarriedFromStart_PushedMinScale_20fps")]
        public void Weakened_EnemyCarriedFromStart_PushedMinScale(int fps)
        {
            UseWeakenedPush();
            var driver = CreateRealEmber(out var motor, out var kit);
            var enemy = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));
            var dt = 1f / fps;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var (airTime, peak) = RunPush(driver, motor, kit, dt, enemy, enemy);

            var scale = kit.PushScaleOf(enemy.Unit);
            TestContext.WriteLine("scale=" + scale + " airTime=" + airTime + " peak=" + peak + " enemy=" + enemy.Position);
            Assert.That(scale, Is.EqualTo(MinScale).Within(1e-3f));
            AssertWeakenedPush(enemy, scale);
            Assert.That(peak, Is.EqualTo(LaunchHeight * MinScale).Within(0.04f));
            AssertAirTime(airTime, LaunchDuration * Mathf.Sqrt(MinScale), fps);
            Assert.That(enemy.Unit.IsHeld, Is.False);
            Assert.That(enemy.Unit.IsStunned, Is.False);
        }

        // 돌진 막바지에야 닿은 적: 거의 전체 세기(2.5m, 0.5m, 0.25초).
        [TestCase(60, TestName = "Weakened_EnemyTouchedAtTheEnd_PushedAlmostFull_60fps")]
        [TestCase(20, TestName = "Weakened_EnemyTouchedAtTheEnd_PushedAlmostFull_20fps")]
        public void Weakened_EnemyTouchedAtTheEnd_PushedAlmostFull(int fps)
        {
            UseWeakenedPush();
            var driver = CreateRealEmber(out var motor, out var kit);

            // 엠버는 8m를 간다. 판정 반경(1.5m)에 드는 것은 6.9m쯤(0.35초) 갔을 때다.
            var enemy = SpawnEnemy(new Vector3(0f, 0.05f, 8.4f));
            var dt = 1f / fps;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var (airTime, peak) = RunPush(driver, motor, kit, dt, enemy, enemy);

            var scale = kit.PushScaleOf(enemy.Unit);
            TestContext.WriteLine("scale=" + scale + " airTime=" + airTime + " peak=" + peak + " enemy=" + enemy.Position);
            Assert.That(scale, Is.GreaterThan(0.85f).And.LessThanOrEqualTo(1f));
            AssertWeakenedPush(enemy, scale);
            Assert.That(peak, Is.EqualTo(LaunchHeight * scale).Within(0.04f));
            AssertAirTime(airTime, LaunchDuration * Mathf.Sqrt(scale), fps);
            Assert.That(enemy.Unit.IsHeld, Is.False);
        }

        // 서로 다른 때 붙잡힌 줄 선 둘: 먼저 붙잡힌(뒤) 적은 덜, 나중에 붙잡힌(앞) 적은 더 밀린다. 앞 적이 더 멀리 더 빨리 가므로
        // 이동 순서·프레임 길이와 상관없이 겹치거나 넘어가지 않고 각자 제 거리를 다 간다.
        [TestCase(60, false, TestName = "Weakened_TwoCarriedAtDifferentTimes_NoOverlap_60fps")]
        [TestCase(20, false, TestName = "Weakened_TwoCarriedAtDifferentTimes_NoOverlap_20fps")]
        [TestCase(60, true, TestName = "Weakened_TwoCarriedAtDifferentTimes_NoOverlap_ReversedOrder_60fps")]
        [TestCase(20, true, TestName = "Weakened_TwoCarriedAtDifferentTimes_NoOverlap_ReversedOrder_20fps")]
        public void Weakened_TwoCarriedAtDifferentTimes_NoOverlap(int fps, bool reversed)
        {
            UseWeakenedPush();
            var driver = CreateRealEmber(out var motor, out var kit);
            TestEnemy early;
            TestEnemy late;
            if (reversed)
            {
                late = SpawnEnemy(new Vector3(0f, 0.05f, 6f));
                early = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));
            }
            else
            {
                early = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));
                late = SpawnEnemy(new Vector3(0f, 0.05f, 6f));
            }

            var stepOrder = reversed ? new[] { late, early } : new[] { early, late };
            var dt = 1f / fps;

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            for (var frames = 0; frames < 200 && kit.IsCharging; frames++)
            {
                RunFrame(driver, motor, kit, dt, stepOrder);
            }

            var minGap = float.PositiveInfinity;
            for (var i = 0; i < Mathf.RoundToInt(0.75f / dt); i++)
            {
                RunFrame(driver, motor, kit, dt, stepOrder);
                minGap = Mathf.Min(minGap, late.Position.z - early.Position.z);
            }

            var earlyScale = kit.PushScaleOf(early.Unit);
            var lateScale = kit.PushScaleOf(late.Unit);
            TestContext.WriteLine("early=" + earlyScale + " " + early.Position + " late=" + lateScale + " " + late.Position
                + " minGap=" + minGap);
            Assert.That(earlyScale, Is.EqualTo(MinScale).Within(1e-3f));
            Assert.That(lateScale, Is.GreaterThan(earlyScale + 0.2f).And.LessThan(0.9f));
            Assert.That(minGap, Is.GreaterThan(0.78f), "앞 적(나중에 붙잡힘)이 늘 앞에 있고 몸이 겹치지 않는다");
            AssertWeakenedPush(early, earlyScale);
            AssertWeakenedPush(late, lateScale);
            Assert.That(early.Unit.IsHeld, Is.False);
            Assert.That(late.Unit.IsHeld, Is.False);
            Assert.That(early.Unit.IsStunned, Is.False);
            Assert.That(late.Unit.IsStunned, Is.False);
        }

        // 뜨지 않는 수평 밀림(높이 0)도 같은 세기로 거리가 줄어든다.
        [Test]
        public void Weakened_FlatPush_EnemyCarriedFromStart_PushedMinScaleDistance()
        {
            realPushMinScale = MinScale;
            var driver = CreateRealEmber(out var motor, out var kit);
            var enemy = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var (airTime, peak) = RunPush(driver, motor, kit, 1f / 60f, enemy, enemy);

            AssertWeakenedPush(enemy, MinScale);
            Assert.That(airTime, Is.EqualTo(0f));
            Assert.That(peak, Is.LessThan(0.02f));
        }

        private Unit CreateEnemy(Vector3 position, out GameObject enemy, out UnitMotorDriver enemyMotor, float radius = 0.4f)
        {
            enemy = objects.NewGameObject("Enemy");
            enemy.transform.position = position - Vector3.up * Skin;
            enemyMotor = enemy.AddComponent<UnitMotorDriver>();
            var enemyController = enemy.GetComponent<CharacterController>();
            enemyController.radius = radius;
            enemyController.height = 1.8f;
            enemyController.center = new Vector3(0f, 0.9f, 0f);
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Enemy, position.ToNumerics());
            enemy.AddComponent<UnitLink>().Bind(unit);
            return unit;
        }

        [Test]
        public void Jump_BlockedWhileCharging_AllowedAfter()
        {
            var driver = CreateGroundedEmber(out var motor, out var kit);
            Physics.SyncTransforms();
            motor.SetIntent(new MoveIntent(System.Numerics.Vector3.Zero, true));

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            for (var i = 0; i < 10; i++)
            {
                driver.Step(Frame);
                Assert.That(motor.JumpBlocked, Is.True);
                motor.Step(Frame);
                Assert.That(motor.Velocity.y, Is.LessThanOrEqualTo(0f), "frame " + i);
            }

            // 돌진이 끝나는 프레임에 뛰지 않도록 끝날 때까지는 누르지 않는다.
            motor.SetIntent(MoveIntent.None);
            RunWhileCharging(driver, motor, kit);
            Assert.That(kit.IsCharging, Is.False);
            Assert.That(motor.IsGrounded, Is.True);

            motor.SetIntent(new MoveIntent(System.Numerics.Vector3.Zero, true));
            driver.Step(Frame);
            Assert.That(motor.JumpBlocked, Is.False);
            motor.Step(Frame);
            Assert.That(motor.Velocity.y, Is.GreaterThan(0f));
        }

        [Test]
        public void Unbind_ClearsJumpBlocked()
        {
            var driver = CreateGroundedEmber(out var motor, out _);
            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            driver.Step(Frame);
            Assert.That(motor.JumpBlocked, Is.True);

            driver.Unbind();

            Assert.That(motor.JumpBlocked, Is.False);
        }

        // ---- 실제 엠버 수치(0.4초, 20m/s)로 계단과 경사 ----

        [TestCase(0.2f, 0.35f, 60, TestName = "Stairs_Rise20_Tread35_60fps_FullCharge")]
        [TestCase(0.2f, 0.35f, 30, TestName = "Stairs_Rise20_Tread35_30fps_FullCharge")]
        [TestCase(0.15f, 0.3f, 60, TestName = "Stairs_Rise15_Tread30_60fps_FullCharge")]
        [TestCase(0.15f, 0.3f, 30, TestName = "Stairs_Rise15_Tread30_30fps_FullCharge")]
        [TestCase(0.2f, 0.25f, 60, TestName = "Stairs_Rise20_Tread25_60fps_FullCharge")]
        [TestCase(0.2f, 0.25f, 30, TestName = "Stairs_Rise20_Tread25_30fps_FullCharge")]
        [TestCase(0.25f, 0.3f, 60, TestName = "Stairs_Rise25_Tread30_60fps_FullCharge")]
        [TestCase(0.25f, 0.3f, 30, TestName = "Stairs_Rise25_Tread30_30fps_FullCharge")]
        public void Charge_UpStairs_RealSpeed_GoesFullDuration(float rise, float tread, int fps)
        {
            var driver = CreateGroundedEmber(out var motor, out var kit, 20f, 0.4f);

            // 첫 계단 앞면 z=1.0. 돌진 8m를 다 올라가도 남도록 길게 쌓는다.
            const float firstZ = 1f;
            var count = Mathf.CeilToInt(10f / tread);
            for (var i = 0; i < count; i++)
            {
                var height = (i + 1) * rise;
                CreateBox("Stair" + i, new Vector3(0f, height * 0.5f, firstZ + (i + 0.5f) * tread),
                    new Vector3(6f, height, tread));
            }

            Physics.SyncTransforms();

            var dt = 1f / fps;
            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = RunWhileCharging(driver, motor, kit, dt);

            var position = motor.transform.position;
            var info = "z=" + position.z + " y=" + position.y;
            // 지속(0.4초) 동안 끝나지 않는다. 부동소수점 때문에 마지막 남은 아주 짧은 시간으로 한 프레임 더 갈 수 있다.
            Assert.That(frames, Is.GreaterThanOrEqualTo(Mathf.RoundToInt(0.4f / dt)), info);

            // 30fps(한 프레임 0.67m)에서도 이동을 나눠 옮겨(#104) 돌진 거리(8m)를 다 오른다.
            // 올라간 높이는 지나간 계단 수와 맞는다(계단 위에 서 있다). 가파른 계단에서는 캡슐 아래 반구(반지름 0.4)가
            // 앞 계단 모서리에 걸쳐 서므로, 발밑 계단 높이부터 캡슐 앞끝 아래 계단 높이(접촉 여유만큼 더)까지를 본다.
            TestContext.WriteLine(fps + "fps rise " + rise + " tread " + tread + ": " + info);
            Assert.That(position.z, Is.GreaterThan(7.9f), info);
            var under = (Mathf.FloorToInt((position.z - firstZ) / tread) + 1) * rise;
            var front = (Mathf.FloorToInt((position.z + 0.4f - firstZ) / tread) + 1) * rise;
            Assert.That(position.y, Is.InRange(under - 0.05f, front + 0.1f), info);
        }

        [TestCase(0.25f, 0.03f, false, 60, TestName = "ThinCurb_25cmTall_3cmThick_ClimbsFullCharge")]
        [TestCase(0.25f, 0.3f, false, 60, TestName = "Curb_25cmTall_30cmThick_ClimbsFullCharge")]
        [TestCase(0.45f, 0.3f, true, 60, TestName = "LowWall_45cm_ChargeEnds")]
        [TestCase(1.0f, 0.03f, true, 60, TestName = "ThinRailing_1m_3cmThick_ChargeEnds")]
        [TestCase(2.0f, 0.5f, true, 60, TestName = "TallWall_ChargeEnds")]
        [TestCase(0.25f, 0.03f, false, 30, TestName = "ThinCurb_25cmTall_3cmThick_30fps_ClimbsFullCharge")]
        [TestCase(0.25f, 0.3f, false, 30, TestName = "Curb_25cmTall_30cmThick_30fps_ClimbsFullCharge")]
        [TestCase(0.45f, 0.3f, true, 30, TestName = "LowWall_45cm_30fps_ChargeEnds")]
        [TestCase(1.0f, 0.03f, true, 30, TestName = "ThinRailing_1m_3cmThick_30fps_ChargeEnds")]
        [TestCase(2.0f, 0.5f, true, 30, TestName = "TallWall_30fps_ChargeEnds")]
        public void Charge_IntoObstacle_RealSpeed(float height, float thickness, bool ends, int fps)
        {
            var driver = CreateGroundedEmber(out var motor, out var kit, 20f, 0.4f);

            // 앞면 z=1.5인 가로막이. stepOffset은 0.3m.
            CreateBox("Obstacle", new Vector3(0f, height * 0.5f, 1.5f + thickness * 0.5f),
                new Vector3(6f, height, thickness));
            Physics.SyncTransforms();

            var dt = 1f / fps;
            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = RunWhileCharging(driver, motor, kit, dt);

            var position = motor.transform.position;
            var info = fps + "fps frames=" + frames + " z=" + position.z + " y=" + position.y;
            TestContext.WriteLine(info);
            if (ends)
            {
                // 지속(0.4초)의 절반보다 일찍 끝난다.
                Assert.That(frames, Is.LessThan(Mathf.RoundToInt(0.2f / dt)), info);
                Assert.That(position.z, Is.LessThan(1.5f), info);
            }
            else
            {
                Assert.That(frames, Is.GreaterThanOrEqualTo(Mathf.RoundToInt(0.4f / dt)), info);
                Assert.That(position.z, Is.GreaterThan(7f), info);
            }
        }

        [TestCase(60f, true, TestName = "Slope60_HeadOn_ChargeEnds")]
        [TestCase(30f, false, TestName = "Slope30_Walkable_ClimbsFullCharge")]
        public void Charge_IntoSlope_RealSpeed(float angle, bool ends)
        {
            var driver = CreateGroundedEmber(out var motor, out var kit, 20f, 0.4f);

            // 앞쪽(+Z)으로 angle만큼 올라가는 경사. 윗면이 z=1.5에서 바닥(y=0)과 만난다.
            var normal = new Vector3(0f, Mathf.Cos(angle * Mathf.Deg2Rad), -Mathf.Sin(angle * Mathf.Deg2Rad));
            var slope = objects.NewGameObject("Slope");
            slope.AddComponent<BoxCollider>();
            slope.transform.localScale = new Vector3(6f, 1f, 30f);
            slope.transform.rotation = Quaternion.Euler(-angle, 0f, 0f);
            slope.transform.position = new Vector3(0f, 0f, 1.5f) - normal * 0.5f;
            Physics.SyncTransforms();

            var dt = 1f / 60f;
            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            var frames = RunWhileCharging(driver, motor, kit, dt);

            var position = motor.transform.position;
            var info = "frames=" + frames + " z=" + position.z + " y=" + position.y;
            if (ends)
            {
                // 경사 앞(약 1m 남짓 가서 닿는다)에서 지속(24프레임)보다 일찍 끝난다.
                Assert.That(frames, Is.LessThan(12), info);
                Assert.That(position.z, Is.LessThan(1.5f), info);
            }
            else
            {
                Assert.That(frames, Is.GreaterThanOrEqualTo(24), info);
                Assert.That(position.y, Is.GreaterThan(2f), info);
            }
        }

        // 돌진이 끝날 때까지 프레임을 돌리고, 돌진 중이던 프레임 수를 돌려준다.
        private static int RunWhileCharging(EmberKitDriver driver, UnitMotorDriver motor, EmberKit kit,
            float dt = Frame)
        {
            var frames = 0;
            for (; frames < 200 && kit.IsCharging; frames++)
            {
                driver.Step(dt);
                motor.Step(dt);
            }

            return frames;
        }

        // 바닥 위에 선 엠버. 연결까지 마치고, 몇 프레임 돌려 땅에 붙인다.
        private EmberKitDriver CreateGroundedEmber(out UnitMotorDriver motor, out EmberKit kit,
            float chargeSpeed = 10f, float chargeDuration = 0.5f, int blockedDamage = 0, float hitRadius = 1f,
            float pushDistance = 2f, float pushDuration = 0.2f, int chargeDamage = 0,
            float crateHitPause = CrateHitPause, float pushHeight = 0f, float pushMinScale = 1f)
        {
            CreateBox("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
            var driver = CreateDriver(out motor);
            var controller = motor.GetComponent<CharacterController>();
            controller.radius = 0.4f;
            controller.height = 1.8f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            motor.transform.position = new Vector3(0f, 0.05f - Skin, 0f);
            motor.Initialize(MotorSettings.Default);
            kit = CreateKit(chargeSpeed, chargeDuration, blockedDamage, hitRadius, pushDistance, pushDuration, chargeDamage,
                crateHitPause, pushHeight, pushMinScale);
            driver.Bind(kit, motor);
            Physics.SyncTransforms();
            for (var i = 0; i < 3; i++)
            {
                motor.Step(Frame);
            }

            Assert.That(motor.IsGrounded, Is.True);
            return driver;
        }

        private void CreateBox(string name, Vector3 position, Vector3 size)
        {
            var box = objects.NewGameObject(name);
            box.AddComponent<BoxCollider>();
            box.transform.position = position;
            box.transform.localScale = size;
        }

        private EmberKitDriver CreateDriver(out UnitMotorDriver motor)
        {
            var gameObject = objects.NewGameObject("Player");
            motor = gameObject.AddComponent<UnitMotorDriver>();
            return gameObject.AddComponent<EmberKitDriver>();
        }

        private EmberKit CreateKit(float chargeSpeed = 10f, float chargeDuration = 0.5f, int blockedDamage = 0,
            float hitRadius = 1f, float pushDistance = 2f, float pushDuration = 0.2f, int chargeDamage = 0,
            float crateHitPause = CrateHitPause, float pushHeight = 0f, float pushMinScale = 1f)
        {
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Player, System.Numerics.Vector3.Zero);
            var definition = new EmberKitDefinition(100, 0f,
                new AbilityDefinition(5f, chargeDuration), chargeSpeed, hitRadius, pushDistance, pushDuration,
                chargeDamage,
                new AbilityDefinition(30f, 5f), 1.5f, 1.5f, false,
                new AbilityDefinition(10f, 4f), 1.3f, 1.3f, 6f, 45f, 30f, blockedDamage, 2f,
                chargeCrateHitPause: crateHitPause, pushHeight: pushHeight, pushMinScale: pushMinScale);
            return new EmberKit(registry, unit, new AttackDefinition(10, 0.1f, 60f, 30, 2f), definition,
                () => new List<Hero>());
        }
    }
}
