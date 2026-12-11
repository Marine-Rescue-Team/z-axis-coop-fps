using System.Collections.Generic;
using Game.Core;
using Game.Data;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    /// <summary>
    /// 시점 고정(#157). PlayerLook.HoldLook(일반 기능)과, 돌진 중 그것을 부르는 ChargeLookLock.
    /// 한 프레임은 실행 순서대로 Request(-25) → 시점 Step(-20) → kit.Tick(-10)으로 흉내 낸다.
    /// </summary>
    public class ChargeLookLockTests
    {
        private const float Dt = 0.02f;
        private const float Tolerance = 1e-3f;

        private FeedbackTestObjects objects;
        private UnitRegistry registry;
        private EmberKitAsset kitAsset;
        private Transform body;
        private Transform pivot;
        private PlayerLook look;
        private EmberKitDriver driver;
        private UnitMotorDriver motor;
        private ChargeLookLock chargeLock;

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
            registry = new UnitRegistry();
            kitAsset = ScriptableObject.CreateInstance<EmberKitAsset>();

            var player = objects.NewGameObject("Player");
            body = player.transform;
            pivot = objects.NewGameObject("Camera").transform;
            pivot.SetParent(body, false);
            motor = player.AddComponent<UnitMotorDriver>();
            look = player.AddComponent<PlayerLook>();
            FeedbackTestObjects.Set(look, "cameraPivot", pivot);
            driver = player.AddComponent<EmberKitDriver>();
            chargeLock = player.AddComponent<ChargeLookLock>();
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
            Object.DestroyImmediate(kitAsset);
        }

        // ---- PlayerLook.HoldLook ----

        [Test]
        public void Step_WithoutHold_AppliesInput()
        {
            look.Step(new Vector2(30f, 10f), Dt);

            Assert.AreEqual(30f, Yaw, Tolerance);
            Assert.AreEqual(-10f, look.Pitch, Tolerance);
            Assert.AreEqual(-10f, PivotPitch, Tolerance);
            Assert.IsFalse(look.IsLookHeld);
        }

        [Test]
        public void Hold_IgnoresInput_AndTurnsToDirectionAtConstantRate()
        {
            look.Step(new Vector2(0f, -40f), Dt);
            Assert.AreEqual(40f, look.Pitch, Tolerance);

            // 0.08초에 yaw 0 → 90, pitch 40 → 0. 0.02초마다 4분의 1씩.
            for (var i = 1; i <= 4; i++)
            {
                look.HoldLook(Vector3.right, 0.08f, true);
                look.Step(new Vector2(500f, 500f), Dt);

                Assert.IsTrue(look.IsLookHeld);
                Assert.AreEqual(90f * i / 4f, Yaw, Tolerance, "yaw " + i);
                Assert.AreEqual(40f - 40f * i / 4f, look.Pitch, Tolerance, "pitch " + i);
                Assert.AreEqual(look.Pitch, PivotPitch, Tolerance);
            }

            // 닿은 뒤에도 고정이 이어지는 동안은 그 방향에 머문다.
            look.HoldLook(Vector3.right, 0.08f, true);
            look.Step(new Vector2(500f, 500f), Dt);
            Assert.AreEqual(90f, Yaw, Tolerance);
            Assert.AreEqual(0f, look.Pitch, Tolerance);
        }

        [Test]
        public void Hold_ArrivesInTurnTime_RegardlessOfFrameLength()
        {
            look.Step(new Vector2(0f, 60f), Dt);

            // 0.03 + 0.03 + 0.03 = 0.09 ≥ 0.08. 둘째 프레임까지는 아직 가는 중이다.
            Hold(Vector3.back, 0.08f, true, 0.03f);
            Hold(Vector3.back, 0.08f, true, 0.03f);
            Assert.AreEqual(180f * 0.75f, Mathf.Abs(Mathf.DeltaAngle(0f, Yaw)), Tolerance);
            Assert.AreEqual(-60f * 0.25f, look.Pitch, Tolerance);
            Hold(Vector3.back, 0.08f, true, 0.03f);

            Assert.AreEqual(180f, Mathf.Abs(Mathf.DeltaAngle(0f, Yaw)), Tolerance);
            Assert.AreEqual(0f, look.Pitch, Tolerance);
        }

        [Test]
        public void Hold_ZeroTurnTime_IsInstant()
        {
            look.Step(new Vector2(10f, -70f), Dt);

            Hold(Vector3.left, 0f, true, Dt);

            Assert.AreEqual(-90f, Mathf.DeltaAngle(0f, Yaw), Tolerance);
            Assert.AreEqual(0f, look.Pitch, Tolerance);
        }

        [Test]
        public void Hold_TurnsTheShortWay()
        {
            look.Step(new Vector2(170f, 0f), Dt);

            // 170 → -170(=190)은 +20도. 절반 시간에 180.
            Hold(Quaternion.Euler(0f, -170f, 0f) * Vector3.forward, 0.04f, true, Dt);

            Assert.AreEqual(180f, Mathf.Abs(Mathf.DeltaAngle(0f, Yaw)), Tolerance);
        }

        [Test]
        public void Hold_WithoutLevelPitch_KeepsPitchButStillIgnoresInput()
        {
            look.Step(new Vector2(0f, -40f), Dt);

            Hold(Vector3.right, 0f, false, Dt, new Vector2(0f, 300f));

            Assert.AreEqual(90f, Yaw, Tolerance);
            Assert.AreEqual(40f, look.Pitch, Tolerance);
        }

        [Test]
        public void Hold_DirectionYIsDropped_AndVerticalDirectionKeepsYaw()
        {
            look.Step(new Vector2(25f, 0f), Dt);

            Hold(new Vector3(1f, 5f, 0f), 0f, true, Dt);
            Assert.AreEqual(90f, Yaw, Tolerance);

            Hold(Vector3.up, 0f, true, Dt, new Vector2(40f, 0f));
            Assert.AreEqual(90f, Yaw, Tolerance);
            Assert.IsTrue(look.IsLookHeld);
        }

        [Test]
        public void Hold_LastsOneStep_ThenInputContinuesFromHeldDirection()
        {
            look.Step(new Vector2(0f, -40f), Dt);
            for (var i = 0; i < 10; i++)
            {
                Hold(Vector3.right, 0.08f, true, Dt, new Vector2(1000f, 1000f));
            }

            // 다시 부르지 않으면 풀린다. 고정 중 버린 입력(10 × 1000)은 돌아오지 않고, 수평에서 이번 입력만 더해진다.
            look.Step(new Vector2(5f, -3f), Dt);

            Assert.IsFalse(look.IsLookHeld);
            Assert.AreEqual(95f, Yaw, Tolerance);
            Assert.AreEqual(3f, look.Pitch, Tolerance);
        }

        [Test]
        public void Hold_Again_StartsANewTurn()
        {
            Hold(Vector3.right, 0.04f, true, 0.04f);
            look.Step(new Vector2(-90f, -20f), Dt);

            Hold(Vector3.right, 0.04f, true, Dt);

            Assert.AreEqual(45f, Yaw, Tolerance);
            Assert.AreEqual(10f, look.Pitch, Tolerance);
        }

        [Test]
        public void TurnToward_ZeroDt_DoesNotMove_UnlessNoTimeRemains()
        {
            Assert.AreEqual(10f, PlayerLook.TurnToward(10f, 50f, 0.08f, 0f), Tolerance);
            Assert.AreEqual(50f, PlayerLook.TurnToward(10f, 50f, 0f, 0f), Tolerance);
            Assert.AreEqual(50f, PlayerLook.TurnToward(10f, 50f, 0.01f, 0.02f), Tolerance);
        }

        // ---- ChargeLookLock ----

        [Test]
        public void Charge_HoldsLookOnChargeDirection_UntilItEnds_ThenInputWorksAtOnce()
        {
            var kit = BindKit();
            look.Step(new Vector2(0f, -50f), Dt);
            Assert.IsTrue(driver.UseSkill1(new Vector3(1f, 0f, 1f)));

            var frames = 0;
            while (kit.IsCharging)
            {
                Frame(kit, new Vector2(77f, 77f));
                Assert.IsTrue(look.IsLookHeld);
                Assert.Less(++frames, 1000);
            }

            Assert.Greater(frames, 4);
            Assert.AreEqual(45f, Yaw, Tolerance);
            Assert.AreEqual(0f, look.Pitch, Tolerance);

            Frame(kit, new Vector2(2f, -4f));

            Assert.IsFalse(look.IsLookHeld);
            Assert.AreEqual(47f, Yaw, Tolerance);
            Assert.AreEqual(4f, look.Pitch, Tolerance);
        }

        [Test]
        public void NotCharging_LeavesLookFree()
        {
            var kit = BindKit();

            Frame(kit, new Vector2(12f, 0f));

            Assert.IsFalse(look.IsLookHeld);
            Assert.AreEqual(12f, Yaw, Tolerance);
        }

        [Test]
        public void Released_WhenChargeStopsAtWall()
        {
            var kit = StartHeldCharge();

            Assert.IsTrue(kit.TryStopAtWall(-kit.ChargeDirection));

            AssertFreeNextFrame(kit);
        }

        [Test]
        public void Released_WhenEmberIsDowned()
        {
            var kit = StartHeldCharge();

            kit.Hero.Unit.TakeDamage(new DamageInfo(kit.Hero.Unit.CurrentHealth, DamageKind.NormalAttack));

            AssertFreeNextFrame(kit);
        }

        [Test]
        public void Released_WhenEmberIsRemoved()
        {
            var kit = StartHeldCharge();

            kit.Hero.Unit.Remove();

            AssertFreeNextFrame(kit);
        }

        [Test]
        public void Released_WhenKitIsReplacedOrUnbound()
        {
            StartHeldCharge();

            var next = BindKit();
            AssertFreeNextFrame(next);

            Assert.IsTrue(driver.UseSkill1(Vector3.forward));
            Frame(next, Vector2.zero);
            Assert.IsTrue(look.IsLookHeld);
            driver.Unbind();
            chargeLock.Request();
            look.Step(new Vector2(9f, 0f), Dt);
            Assert.IsFalse(look.IsLookHeld);
        }

        [Test]
        public void Released_WhenDriverIsDisabled_EvenIfKitStillCharging()
        {
            // 판이 끝나면 EmberPlayer가 EmberKitDriver를 꺼 스킬 시간이 멈춘다. 돌진 상태가 남아도 시점은 풀려야 한다.
            var kit = StartHeldCharge();

            driver.enabled = false;
            chargeLock.Request();
            look.Step(new Vector2(9f, 0f), Dt);

            Assert.IsTrue(kit.IsCharging);
            Assert.IsFalse(look.IsLookHeld);
        }

        [Test]
        public void Released_WhenObjectIsInactive()
        {
            var kit = StartHeldCharge();

            body.gameObject.SetActive(false);
            chargeLock.Request();
            look.Step(new Vector2(9f, 0f), Dt);

            Assert.IsTrue(kit.IsCharging);
            Assert.IsFalse(look.IsLookHeld);
        }

        [Test]
        public void TurnTimeAndLevelPitch_ComeFromInspector()
        {
            FeedbackTestObjects.Set(chargeLock, "turnTime", 0f);
            var serialized = new UnityEditor.SerializedObject(chargeLock);
            serialized.FindProperty("levelPitch").boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var kit = BindKit();
            look.Step(new Vector2(0f, -50f), Dt);
            Assert.IsTrue(driver.UseSkill1(Vector3.right));

            Frame(kit, Vector2.zero);

            Assert.AreEqual(90f, Yaw, Tolerance);
            Assert.AreEqual(50f, look.Pitch, Tolerance);
        }

        private float Yaw => body.eulerAngles.y;

        private float PivotPitch => Mathf.DeltaAngle(0f, pivot.localEulerAngles.x);

        private void Hold(Vector3 direction, float turnTime, bool levelPitch, float dt, Vector2 input = default)
        {
            look.HoldLook(direction, turnTime, levelPitch);
            look.Step(input, dt);
        }

        // 실행 순서대로 한 프레임: 고정 요청 → 시점 → 스킬 시간.
        private void Frame(EmberKit kit, Vector2 input)
        {
            chargeLock.Request();
            look.Step(input, Dt);
            kit.Tick(Dt);
        }

        private EmberKit StartHeldCharge()
        {
            var kit = BindKit();
            Assert.IsTrue(driver.UseSkill1(Vector3.right));
            Frame(kit, Vector2.zero);
            Assert.IsTrue(kit.IsCharging);
            Assert.IsTrue(look.IsLookHeld);
            return kit;
        }

        private void AssertFreeNextFrame(EmberKit kit)
        {
            Assert.IsFalse(kit.IsCharging);
            var before = Yaw;
            Frame(kit, new Vector2(9f, 0f));
            Assert.IsFalse(look.IsLookHeld);
            Assert.AreEqual(9f, Mathf.DeltaAngle(before, Yaw), Tolerance);
        }

        // 수치는 EmberKitAsset의 기본값을 쓴다(생성자 인자 순서에 묶이지 않게).
        private EmberKit BindKit()
        {
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Player, System.Numerics.Vector3.Zero);
            var kit = new EmberKit(registry, unit, new AttackDefinition(10, 0.1f, 60f, 30, 2f), kitAsset.ToDefinition(),
                () => new List<Hero>());
            driver.Bind(kit, motor, _ => null);
            return kit;
        }
    }
}
