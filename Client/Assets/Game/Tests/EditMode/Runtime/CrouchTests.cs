using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Game.Runtime.Tests
{
    /// <summary>앉기(#98)의 Unity 쪽: 컨트롤러 높이·중심, 머리 위가 막혔을 때 앉은 채 유지, 눈높이.</summary>
    public class CrouchTests
    {
        private const float Dt = 1f / 60f;
        private const float Tolerance = 1e-4f;

        // 컨트롤러의 접촉 여유(기본 0.08). 드라이버가 캡슐 바닥을 이만큼 올려 두어 캡슐 바닥의 로컬 높이가 이 값이고 원점은 땅에 선다(#224).
        // 꼭대기는 그대로라 캡슐 높이가 이만큼 줄어든다(#233).
        private const float Skin = 0.08f;

        private FeedbackTestObjects objects;

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        [Test]
        public void HoldCrouch_LowersControllerKeepingFeet_ReleaseRestores()
        {
            var motor = CreatePlayer(out var controller);

            motor.SetIntent(CrouchIntent(true));
            motor.Step(Dt);

            Assert.IsTrue(motor.IsCrouched);
            Assert.AreEqual(1.2f, Top(controller), Tolerance);
            Assert.AreEqual(Skin, Bottom(controller), Tolerance);

            motor.SetIntent(CrouchIntent(false));
            motor.Step(Dt);

            Assert.IsFalse(motor.IsCrouched);
            Assert.AreEqual(1.8f, Top(controller), Tolerance);
            Assert.AreEqual(Skin, Bottom(controller), Tolerance);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void ReleaseUnderLowCeiling_StaysCrouched_StandsOnceClear()
        {
            var motor = CreatePlayer(out var controller);
            motor.SetIntent(CrouchIntent(true));
            motor.Step(Dt);

            // 앉은 머리(1.2)보다 높고 선 머리(1.8)보다 낮은 천장.
            var ceiling = objects.NewGameObject("Ceiling");
            ceiling.AddComponent<BoxCollider>().size = new Vector3(4f, 0.4f, 4f);
            ceiling.transform.position = motor.transform.position + new Vector3(0f, 1.6f, 0f);
            Physics.SyncTransforms();

            motor.SetIntent(CrouchIntent(false));
            for (var i = 0; i < 30; i++)
            {
                motor.Step(Dt);
            }

            Assert.IsTrue(motor.IsCrouched);
            Assert.AreEqual(1.2f, Top(controller), Tolerance);

            Object.DestroyImmediate(ceiling);
            Physics.SyncTransforms();
            motor.Step(Dt);

            Assert.IsFalse(motor.IsCrouched);
            Assert.AreEqual(1.8f, Top(controller), Tolerance);
        }

        [Test]
        public void ReleaseNextToWall_Stands()
        {
            var motor = CreatePlayer(out var controller);
            motor.SetIntent(CrouchIntent(true));
            motor.Step(Dt);

            // 몸 옆에 거의 붙은 벽은 머리 위를 막은 것이 아니다.
            var wall = objects.NewGameObject("Wall");
            wall.AddComponent<BoxCollider>().size = new Vector3(1f, 4f, 4f);
            wall.transform.position = motor.transform.position + new Vector3(0.4f + 0.01f + 0.5f, 2f, 0f);
            Physics.SyncTransforms();

            motor.SetIntent(CrouchIntent(false));
            motor.Step(Dt);

            Assert.IsFalse(motor.IsCrouched);
            Assert.AreEqual(1.8f, Top(controller), Tolerance);
        }

        [Test]
        public void OwnChildCollider_DoesNotBlockStanding()
        {
            var motor = CreatePlayer(out _);
            var head = objects.NewGameObject("Head");
            head.transform.SetParent(motor.transform, false);
            head.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            head.AddComponent<SphereCollider>().radius = 0.2f;
            motor.SetIntent(CrouchIntent(true));
            motor.Step(Dt);
            Physics.SyncTransforms();

            motor.SetIntent(CrouchIntent(false));
            motor.Step(Dt);

            Assert.IsFalse(motor.IsCrouched);
        }

        [Test]
        public void CrouchHeight_ClampedToCapsuleDiameter()
        {
            var motor = CreatePlayer(out var controller);
            FeedbackTestObjects.Set(motor, "crouchHeight", 0.1f);

            motor.SetIntent(CrouchIntent(true));
            motor.Step(Dt);

            Assert.AreEqual(0.8f, controller.height, Tolerance);
            Assert.AreEqual(Skin, Bottom(controller), Tolerance);
        }

        [Test]
        public void Crouched_WalksAtHalfSpeed_StacksWithSpeedMultiplier()
        {
            var motor = CreatePlayer(out _);
            motor.SpeedMultiplier = 1.2f;
            motor.SetIntent(new MoveIntent(new System.Numerics.Vector3(0f, 0f, 1f), false, true));
            for (var i = 0; i < 60; i++)
            {
                motor.Step(Dt);
            }

            var horizontal = new Vector2(motor.Velocity.x, motor.Velocity.z).magnitude;
            Assert.AreEqual(5.5f * 1.2f * 0.5f, horizontal, 1e-3f);
        }

        [Test]
        public void Crouched_WalksIntoLowPassage()
        {
            var motor = CreatePlayer(out _);

            // CharacterTest의 낮은 통로와 같은 높이: 천장 아랫면 1.5m, 입구(천장 앞 모서리) z=2.
            // 벽 법선으로 속도를 깎는 것(OnControllerColliderHit)은 에디트 모드에서 불리지 않아 여기서는 위치만 본다.
            // 그 규칙은 아래 LowPassageEdgeHit_IsAboveHead_NotAWall이 본다.
            var ceiling = objects.NewGameObject("Ceiling");
            ceiling.AddComponent<BoxCollider>().size = new Vector3(4f, 0.3f, 6f);
            ceiling.transform.position = new Vector3(0f, 1.65f, 5f);
            Physics.SyncTransforms();

            motor.SetIntent(new MoveIntent(new System.Numerics.Vector3(0f, 0f, 1f), false, true));
            for (var i = 0; i < 120; i++)
            {
                motor.Step(Dt);
            }

            // 2초 동안 앉은 속도(2.75 m/s, 가속 포함 약 5.3m)로 통로 안까지 들어간다.
            Assert.Greater(motor.transform.position.z, 5f);
            Assert.IsTrue(motor.IsCrouched);
        }

        [Test]
        public void LowPassageEdgeHit_IsAboveHead_NotAWall()
        {
            // CharacterTest의 값: 앉은 캡슐(발 0.08, 높이 1.22, 접촉 여유 0.08, #233·#235)의 꼭대기는 1.30, 천장 앞 모서리는 1.5.
            // 컨트롤러가 stepOffset(0.3)만큼 들어 올려 보다 닿은 이 모서리는 벽이 아니다.
            Assert.IsTrue(UnitMotorDriver.IsAboveHead(1.5f, 0.08f, 1.22f, 0.08f));

            // 몸 높이 안에서 닿은 면(벽, 서서 부딪힌 같은 천장 모서리)은 그대로 벽이다.
            Assert.IsFalse(UnitMotorDriver.IsAboveHead(1.0f, 0.08f, 1.22f, 0.08f));
            Assert.IsFalse(UnitMotorDriver.IsAboveHead(1.5f, 0.08f, 1.72f, 0.08f));
            Assert.IsFalse(UnitMotorDriver.IsAboveHead(1.30f, 0.08f, 1.22f, 0.08f));
        }

        [Test]
        public void CrouchBlocked_StandsWhileHeld_CrouchesAgainWhenReleased()
        {
            var motor = CreatePlayer(out var controller);
            motor.SetIntent(CrouchIntent(true));
            motor.Step(Dt);
            Assert.IsTrue(motor.IsCrouched);

            motor.CrouchBlocked = true;
            motor.Step(Dt);
            Assert.IsFalse(motor.IsCrouched);
            Assert.AreEqual(1.8f, Top(controller), Tolerance);

            motor.CrouchBlocked = false;
            motor.Step(Dt);
            Assert.IsTrue(motor.IsCrouched);
            Assert.AreEqual(1.2f, Top(controller), Tolerance);
        }

        [Test]
        public void CanStand_FalseOnlyWhileCrouchedUnderLowCeiling()
        {
            var motor = CreatePlayer(out _);
            Assert.IsTrue(motor.CanStand);

            motor.SetIntent(CrouchIntent(true));
            motor.Step(Dt);
            Assert.IsTrue(motor.CanStand);

            var ceiling = objects.NewGameObject("Ceiling");
            ceiling.AddComponent<BoxCollider>().size = new Vector3(4f, 0.4f, 4f);
            ceiling.transform.position = motor.transform.position + new Vector3(0f, 1.6f, 0f);
            Physics.SyncTransforms();

            Assert.IsFalse(motor.CanStand);
        }

        [Test]
        public void ResetMotion_KeepsCrouch()
        {
            var motor = CreatePlayer(out var controller);
            motor.SetIntent(CrouchIntent(true));
            motor.Step(Dt);

            motor.ResetMotion();

            Assert.IsTrue(motor.IsCrouched);
            Assert.AreEqual(Vector3.zero, motor.Velocity);
            Assert.AreEqual(1.2f, Top(controller), Tolerance);
        }

        [Test]
        public void EyeHeight_FollowsCrouch_AtConfiguredSpeed()
        {
            var motor = CreatePlayer(out _);
            var pivot = objects.NewGameObject("Camera").transform;
            pivot.SetParent(motor.transform, false);
            pivot.localPosition = new Vector3(0f, 1.6f, 0f);
            var look = motor.gameObject.AddComponent<PlayerLook>();
            FeedbackTestObjects.Set(look, "cameraPivot", pivot);

            look.UpdateEyeHeight(Dt);
            Assert.AreEqual(1.6f, pivot.localPosition.y, Tolerance);

            motor.SetIntent(CrouchIntent(true));
            motor.Step(Dt);

            // 기본 6 m/s: 0.05초에 0.3m.
            look.UpdateEyeHeight(0.05f);
            Assert.AreEqual(1.3f, pivot.localPosition.y, Tolerance);
            look.UpdateEyeHeight(1f);
            Assert.AreEqual(1.0f, pivot.localPosition.y, Tolerance);

            motor.SetIntent(CrouchIntent(false));
            motor.Step(Dt);
            look.UpdateEyeHeight(1f);
            Assert.AreEqual(1.6f, pivot.localPosition.y, Tolerance);
        }

        [Test]
        public void EyeHeight_ZeroSpeed_IsInstant()
        {
            var motor = CreatePlayer(out _);
            var pivot = objects.NewGameObject("Camera").transform;
            pivot.SetParent(motor.transform, false);
            pivot.localPosition = new Vector3(0f, 1.6f, 0f);
            var look = motor.gameObject.AddComponent<PlayerLook>();
            FeedbackTestObjects.Set(look, "cameraPivot", pivot);
            FeedbackTestObjects.Set(look, "eyeHeightSpeed", 0f);
            look.UpdateEyeHeight(0f);

            motor.SetIntent(CrouchIntent(true));
            motor.Step(Dt);
            look.UpdateEyeHeight(Dt);

            Assert.AreEqual(1.0f, pivot.localPosition.y, Tolerance);
        }

        private static MoveIntent CrouchIntent(bool crouch)
        {
            return new MoveIntent(System.Numerics.Vector3.Zero, false, crouch);
        }

        // 컨트롤러 캡슐 바닥(발)의 로컬 높이.
        private static float Bottom(CharacterController controller)
        {
            return controller.center.y - controller.height * 0.5f;
        }

        // 컨트롤러 캡슐 꼭대기의 로컬 높이. 서 있으면 프리팹 높이(1.8), 앉으면 crouchHeight(이 시험은 기본값 1.2)다(#233).
        private static float Top(CharacterController controller)
        {
            return controller.center.y + controller.height * 0.5f;
        }

        private UnitMotorDriver CreatePlayer(out CharacterController controller)
        {
            var floor = objects.NewGameObject("Floor");
            floor.AddComponent<BoxCollider>().size = new Vector3(20f, 1f, 20f);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);

            var gameObject = objects.NewGameObject("Player");
            // 캡슐 바닥이 땅보다 조금 위(0.05)에 오게 둔다. 원점은 캡슐 바닥보다 접촉 여유만큼 아래다.
            gameObject.transform.position = new Vector3(0f, 0.05f - Skin, 0f);
            controller = gameObject.AddComponent<CharacterController>();
            controller.radius = 0.4f;
            controller.height = 1.8f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            controller.stepOffset = 0.3f;
            var motor = gameObject.AddComponent<UnitMotorDriver>();
            motor.Initialize(MotorSettings.Default);
            Physics.SyncTransforms();
            return motor;
        }
    }
}
