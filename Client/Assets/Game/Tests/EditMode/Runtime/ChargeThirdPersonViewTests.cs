using System.Collections.Generic;
using Game.Core;
using Game.Data;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    /// <summary>
    /// 돌진 중 3인칭 보기(#246): 진행 계산(ChargeViewBlend), 화면 바꾸기(ThirdPersonViewRig), 둘을 잇는 ChargeThirdPersonView.
    /// 한 프레임은 실행 순서대로 kit.Tick(드라이버 Step) → ChargeThirdPersonView.Step(900) → rig.Apply(1000)로 흉내 낸다.
    /// 방식별로 나눈다: Settings는 Cut(한 번에 바꾸기), Zoom은 ZoomFade(눈에서 물러나며 화면 점으로 섞기).
    /// </summary>
    public class ChargeThirdPersonViewTests
    {
        private const float Tolerance = 1e-4f;

        private static readonly ChargeViewSettings Settings = WithMode(ChargeViewMode.Cut);
        private static readonly ChargeViewSettings Zoom = WithMode(ChargeViewMode.ZoomFade);

        private static ChargeViewSettings WithMode(ChargeViewMode mode)
        {
            var settings = ChargeViewSettings.Default;
            settings.mode = mode;
            return settings;
        }

        private FeedbackTestObjects objects;

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
        }

        [TearDown]
        public void TearDown()
        {
            // rig가 만든 3인칭 카메라(꺼져 있을 수 있다)도 지운다.
            foreach (var camera in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (camera != null && camera.name == "ThirdPersonViewCamera")
                {
                    Object.DestroyImmediate(camera.gameObject);
                }
            }

            objects.DestroyAll();
        }

        // ---- ChargeViewBlend ----

        [Test]
        public void Blend_StartsInFirstPerson_AndGoesOutOnTheFirstChargingStep()
        {
            var blend = new ChargeViewBlend(Settings);
            Assert.IsFalse(blend.IsOut);

            blend.Step(1f / 60f, false);
            Assert.IsFalse(blend.IsOut);

            blend.Step(1f / 60f, true);
            Assert.IsTrue(blend.IsOut);
            Assert.GreaterOrEqual(blend.Distance, Settings.swapDistance);
        }

        [TestCase(1f / 60f)]
        [TestCase(1f / 30f)]
        [TestCase(1f / 15f)]
        public void Blend_TimingIsTheSameAtAnyFrameRate(float dt)
        {
            var blend = new ChargeViewBlend(Settings);
            var time = 0f;
            while (time < Settings.outTime - 1e-5f)
            {
                blend.Step(dt, true);
                time += dt;
            }

            // outTime을 다 쓴 첫 Step에 끝 자리.
            Assert.AreEqual(1f, blend.Progress, Tolerance);
            Assert.AreEqual(Settings.Offset.magnitude, blend.Distance, Tolerance);

            // 돌진이 끝나면 holdAfterCharge 동안 머물고, 그 뒤 inTime에 걸쳐 돌아온다.
            var steps = 0;
            var outFor = 0f;
            while (blend.IsOut && steps < 1000)
            {
                blend.Step(dt, false);
                steps++;
                if (blend.IsOut)
                {
                    outFor += dt;
                }
            }

            var total = Settings.holdAfterCharge + Settings.inTime;
            Assert.IsFalse(blend.IsOut);
            Assert.That(outFor, Is.LessThan(total + 1e-4f), "stays out no longer than hold + in");
            Assert.That(outFor, Is.GreaterThanOrEqualTo(total - dt - 1e-4f), "returns no earlier than one frame before hold + in");
        }

        [Test]
        public void Blend_HoldsAfterCharge_ThenReturns()
        {
            var blend = new ChargeViewBlend(Settings);
            blend.Step(1f, true);
            Assert.AreEqual(1f, blend.Progress);

            blend.Step(Settings.holdAfterCharge, false);
            Assert.AreEqual(1f, blend.Progress, Tolerance, "still holding");

            blend.Step(Settings.inTime * 0.5f, false);
            Assert.AreEqual(0.5f, blend.Progress, Tolerance);

            blend.Step(Settings.inTime, false);
            Assert.AreEqual(0f, blend.Progress);
            Assert.IsFalse(blend.IsOut);
        }

        [Test]
        public void Blend_OneLongFrame_SpendsHoldThenReturns()
        {
            var blend = new ChargeViewBlend(Settings);
            blend.Step(1f, true);

            blend.Step(Settings.holdAfterCharge + Settings.inTime * 0.25f, false);

            Assert.AreEqual(0.75f, blend.Progress, Tolerance);
        }

        [Test]
        public void Blend_ChargeAgainWhileReturning_GoesBackOutFromThere()
        {
            var blend = new ChargeViewBlend(Settings);
            blend.Step(1f, true);
            blend.Step(Settings.holdAfterCharge + Settings.inTime * 0.5f, false);
            Assert.AreEqual(0.5f, blend.Progress, Tolerance);

            blend.Step(Settings.outTime * 0.25f, true);
            Assert.AreEqual(0.75f, blend.Progress, Tolerance);

            // 다시 끝나면 머무는 시간부터 다시 센다.
            blend.Step(Settings.holdAfterCharge, false);
            Assert.AreEqual(0.75f, blend.Progress, Tolerance);
        }

        [Test]
        public void Blend_DistanceNeverGoesBelowSwapDistanceWhileOut()
        {
            var blend = new ChargeViewBlend(Settings);
            for (var i = 0; i < 20; i++)
            {
                blend.Step(0.007f, i < 10);
                if (blend.IsOut)
                {
                    Assert.GreaterOrEqual(blend.Distance, Settings.swapDistance - Tolerance, "step " + i);
                }
            }

            Assert.AreEqual(Settings.swapDistance, ChargeViewBlend.CameraDistance(Settings, 0f), Tolerance);
            Assert.AreEqual(Settings.Offset.magnitude, ChargeViewBlend.CameraDistance(Settings, 1f), Tolerance);
        }

        [Test]
        public void Blend_ZeroTimes_JumpStraightOutAndBack()
        {
            var settings = Settings;
            settings.outTime = 0f;
            settings.inTime = 0f;
            settings.holdAfterCharge = 0f;
            var blend = new ChargeViewBlend(settings);

            blend.Step(0.016f, true);
            Assert.AreEqual(1f, blend.Progress);

            blend.Step(0.016f, false);
            Assert.AreEqual(0f, blend.Progress);
        }

        [Test]
        public void Aim_IsBehindOnTheYawPlane_AndAddsTiltAsItGoesOut()
        {
            // 오른쪽(+X)을 보고 30도 내려다보는 눈.
            var eye = Quaternion.Euler(30f, 90f, 0f);

            ChargeViewBlend.Aim(Settings, eye, 0f, out var direction, out var rotation);
            var expected = Quaternion.Euler(0f, 90f, 0f) * Settings.Offset.normalized;
            Assert.AreEqual(0f, Vector3.Distance(expected, direction), Tolerance);
            Assert.AreEqual(0f, Quaternion.Angle(eye, rotation), 1e-2f);

            ChargeViewBlend.Aim(Settings, eye, 1f, out direction, out rotation);
            Assert.AreEqual(0f, Vector3.Distance(expected, direction), Tolerance, "pitch does not move the offset");
            Assert.AreEqual(Settings.tilt, Quaternion.Angle(eye, rotation), 1e-2f);
            Assert.Less(direction.x, 0f, "behind a body that faces +X");
        }

        // ---- ThirdPersonViewRig ----

        [Test]
        public void Rig_WithoutRequest_IsFirstPerson()
        {
            var (rig, camera, arms) = NewRig();

            rig.Apply();

            Assert.IsFalse(rig.IsThirdPerson);
            Assert.IsTrue(camera.enabled);
            Assert.IsFalse(arms.forceRenderingOff);
            Assert.IsNull(rig.ViewCamera);
        }

        [Test]
        public void Rig_Request_SwapsCameraAndHidesFirstPersonRenderersInTheSameApply_ThenComesBack()
        {
            var (rig, camera, arms) = NewRig();
            var position = new Vector3(1f, 2f, 3f);
            var rotation = Quaternion.Euler(10f, 20f, 0f);

            rig.Request(position, rotation);
            rig.Apply();

            Assert.IsTrue(rig.IsThirdPerson);
            Assert.IsFalse(camera.enabled);
            Assert.IsTrue(arms.forceRenderingOff);
            Assert.IsTrue(arms.enabled, "renderer.enabled is left to the feedback code");
            Assert.IsTrue(rig.ViewCamera.gameObject.activeSelf);
            Assert.IsTrue(rig.ViewCamera.enabled);
            Assert.AreEqual(~0, rig.ViewCamera.cullingMask);
            Assert.IsTrue(rig.ViewCamera.CompareTag("MainCamera"));
            Assert.AreEqual(0f, Vector3.Distance(position, rig.ViewCamera.transform.position), Tolerance);
            Assert.AreEqual(0f, Quaternion.Angle(rotation, rig.ViewCamera.transform.rotation), 1e-2f);
            Assert.AreEqual(camera.nearClipPlane, rig.ViewCamera.nearClipPlane);

            // 요청은 한 번만 산다.
            rig.Apply();

            Assert.IsFalse(rig.IsThirdPerson);
            Assert.IsTrue(camera.enabled);
            Assert.IsFalse(arms.forceRenderingOff);
            Assert.IsFalse(rig.ViewCamera.gameObject.activeSelf);
        }

        [Test]
        public void Rig_HidesFirstPersonRenderersThatAppearWhileThirdPerson()
        {
            var (rig, camera, _) = NewRig();
            rig.Request(Vector3.zero, Quaternion.identity);
            rig.Apply();

            var flash = objects.NewGameObject("Flash").AddComponent<MeshRenderer>();
            flash.transform.SetParent(camera.transform, false);
            rig.Request(Vector3.zero, Quaternion.identity);
            rig.Apply();
            Assert.IsTrue(flash.forceRenderingOff);

            rig.Apply();
            Assert.IsFalse(flash.forceRenderingOff);
        }

        [Test]
        public void Rig_LeavesRenderersThatWereAlreadyForcedOff()
        {
            var (rig, _, arms) = NewRig();
            arms.forceRenderingOff = true;

            rig.Request(Vector3.zero, Quaternion.identity);
            rig.Apply();
            rig.Apply();

            Assert.IsTrue(arms.forceRenderingOff);
        }

        [Test]
        public void Rig_HigherPriorityWins_RegardlessOfOrder()
        {
            var (rig, _, _) = NewRig();
            var high = new Vector3(0f, 9f, 0f);

            rig.Request(high, Quaternion.identity, 100);
            rig.Request(Vector3.one, Quaternion.identity, 0);
            rig.Apply();
            Assert.AreEqual(0f, Vector3.Distance(high, rig.ViewCamera.transform.position), Tolerance);

            rig.Request(Vector3.one, Quaternion.identity, 0);
            rig.Request(high, Quaternion.identity, 100);
            rig.Apply();
            Assert.AreEqual(0f, Vector3.Distance(high, rig.ViewCamera.transform.position), Tolerance);
        }

        [Test]
        public void Rig_DoesNotTurnOnAFirstPersonCameraItDidNotTurnOff()
        {
            var (rig, camera, _) = NewRig();
            camera.enabled = false;

            rig.Request(Vector3.zero, Quaternion.identity);
            rig.Apply();
            rig.Apply();

            Assert.IsFalse(camera.enabled);
        }

        // ---- ChargeThirdPersonView ----

        [Test]
        public void View_ChargeGoesThirdPersonOnItsFirstFrame_AndBackAfterHoldAndReturn()
        {
            var setup = NewPlayer();
            var kit = setup.BindKit();
            const float dt = 1f / 60f;

            Frame(setup, kit, dt);
            Assert.IsFalse(setup.Rig.IsThirdPerson);

            Assert.IsTrue(setup.Driver.UseSkill1(Vector3.forward));
            Frame(setup, kit, dt);
            Assert.IsTrue(kit.IsCharging);
            Assert.IsTrue(setup.Rig.IsThirdPerson);
            Assert.IsFalse(setup.Camera.enabled);
            var eye = setup.Camera.transform.position;
            var away = Vector3.Distance(eye, setup.Rig.ViewCamera.transform.position);
            Assert.GreaterOrEqual(away, Settings.swapDistance - Tolerance, "never draws third person from inside the head");
            Assert.Less(setup.Rig.ViewCamera.transform.position.z, eye.z, "behind the eye");

            var frames = 0;
            while (kit.IsCharging && frames < 1000)
            {
                Frame(setup, kit, dt);
                frames++;
                Assert.IsTrue(setup.Rig.IsThirdPerson, "third person for the whole charge");
            }

            var outFrames = 0;
            while (setup.Rig.IsThirdPerson && outFrames < 1000)
            {
                Frame(setup, kit, dt);
                outFrames++;
            }

            Assert.IsTrue(setup.Camera.enabled);
            Assert.That(outFrames * dt, Is.LessThanOrEqualTo(Settings.holdAfterCharge + Settings.inTime + 2f * dt));
            setup.Dispose();
        }

        [Test]
        public void View_FollowsTheFirstPersonViewDirection_SoTheReturnMatchesIt()
        {
            var setup = NewPlayer();
            var kit = setup.BindKit();
            const float dt = 1f / 60f;
            setup.Driver.UseSkill1(Vector3.forward);
            Frame(setup, kit, dt);

            // 돌진이 끝난 뒤 돌아오는 동안 시점을 돌리면 3인칭 카메라도 따라 돈다.
            while (kit.IsCharging)
            {
                Frame(setup, kit, dt);
            }

            setup.Body.rotation = Quaternion.Euler(0f, 40f, 0f);
            Frame(setup, kit, dt);
            Assert.IsTrue(setup.Rig.IsThirdPerson);
            var view = setup.Rig.ViewCamera.transform;
            Assert.AreEqual(40f, view.eulerAngles.y, 1e-2f);
            var flat = Vector3.ProjectOnPlane(setup.Camera.transform.position - view.position, Vector3.up);
            Assert.AreEqual(0f, Vector3.Angle(setup.Body.forward, flat), 1e-1f, "camera stays behind the turned body");
            setup.Dispose();
        }

        [Test]
        public void View_WallRightBehind_StaysFirstPerson()
        {
            var setup = NewPlayer();
            var kit = setup.BindKit();
            var wall = objects.NewGameObject("Wall").AddComponent<BoxCollider>();
            wall.size = new Vector3(10f, 10f, 0.2f);
            wall.transform.position = new Vector3(0f, 1.6f, -0.3f);
            Physics.SyncTransforms();

            setup.Driver.UseSkill1(Vector3.forward);
            setup.View.Step(1f / 60f);
            setup.Rig.Apply();

            Assert.IsTrue(kit.IsCharging);
            Assert.IsFalse(setup.View.IsRequesting);
            Assert.IsFalse(setup.Rig.IsThirdPerson);
            Assert.IsTrue(setup.Camera.enabled);
            setup.Dispose();
        }

        [Test]
        public void View_WallFurtherBehind_PullsTheCameraIn()
        {
            var setup = NewPlayer();
            var kit = setup.BindKit();
            var wall = objects.NewGameObject("Wall").AddComponent<BoxCollider>();
            wall.size = new Vector3(10f, 10f, 0.2f);
            wall.transform.position = new Vector3(0f, 1.6f, -2f);
            Physics.SyncTransforms();

            setup.Driver.UseSkill1(Vector3.forward);
            setup.View.Step(1f);
            setup.Rig.Apply();

            Assert.IsTrue(kit.IsCharging);
            Assert.IsTrue(setup.Rig.IsThirdPerson);
            var camera = setup.Rig.ViewCamera.transform.position;
            Assert.Greater(camera.z, -1.9f + Settings.collisionRadius - 0.01f, "in front of the wall face");
            Assert.Less(setup.View.LastDistance, Settings.Offset.magnitude);
            setup.Dispose();
        }

        [Test]
        public void View_OnceBlocked_StaysFirstPersonUntilTheNextCharge()
        {
            var setup = NewPlayer();
            var kit = setup.BindKit();
            const float dt = 1f / 60f;
            setup.Driver.UseSkill1(Vector3.forward);
            Frame(setup, kit, dt);
            Assert.IsTrue(setup.Rig.IsThirdPerson);

            var wall = objects.NewGameObject("Wall").AddComponent<BoxCollider>();
            wall.size = new Vector3(10f, 10f, 0.2f);
            wall.transform.position = new Vector3(0f, 1.6f, -0.3f);
            Physics.SyncTransforms();
            Frame(setup, kit, dt);
            Assert.IsFalse(setup.Rig.IsThirdPerson, "blocked");

            // 벽이 없어져도 이번 돌진에는 다시 3인칭이 되지 않는다(깜박이지 않게).
            Object.DestroyImmediate(wall.gameObject);
            Physics.SyncTransforms();
            while (kit.IsCharging)
            {
                Frame(setup, kit, dt);
                Assert.IsFalse(setup.Rig.IsThirdPerson);
            }

            for (var i = 0; i < 30; i++)
            {
                Frame(setup, kit, dt);
            }

            kit.Hero.Abilities.Get(AbilitySlot.Skill1).ResetCooldown();
            Assert.IsTrue(setup.Driver.UseSkill1(Vector3.forward));
            Frame(setup, kit, dt);
            Assert.IsTrue(setup.Rig.IsThirdPerson, "next charge goes out again");
            setup.Dispose();
        }

        [Test]
        public void View_OtherUnitsAndLooseDebrisDoNotBlock()
        {
            var setup = NewPlayer();
            var kit = setup.BindKit();
            var ally = objects.NewGameObject("Ally").AddComponent<CharacterController>();
            ally.transform.position = new Vector3(0f, 1f, -1f);
            var debris = objects.NewGameObject("Debris").AddComponent<BoxCollider>();
            debris.gameObject.AddComponent<Rigidbody>();
            debris.transform.position = new Vector3(0f, 2f, -1.8f);
            Physics.SyncTransforms();

            setup.Driver.UseSkill1(Vector3.forward);
            setup.View.Step(1f);

            Assert.IsTrue(kit.IsCharging);
            Assert.AreEqual(Settings.Offset.magnitude, setup.View.LastDistance, Tolerance);
            setup.Dispose();
        }

        [Test]
        public void View_OwnCollidersDoNotBlock()
        {
            var setup = NewPlayer();
            var kit = setup.BindKit();
            var capsule = setup.Body.gameObject.AddComponent<CapsuleCollider>();
            capsule.height = 1.8f;
            capsule.radius = 0.4f;
            capsule.center = new Vector3(0f, 0.9f, 0f);
            Physics.SyncTransforms();

            setup.Driver.UseSkill1(Vector3.forward);
            setup.View.Step(1f);

            Assert.IsTrue(kit.IsCharging);
            Assert.AreEqual(Settings.Offset.magnitude, setup.View.LastDistance, Tolerance);
            setup.Dispose();
        }

        [Test]
        public void View_DisabledOrDriverDisabled_ReturnsToFirstPersonNextFrame()
        {
            var setup = NewPlayer();
            var kit = setup.BindKit();
            const float dt = 1f / 60f;
            setup.Driver.UseSkill1(Vector3.forward);
            Frame(setup, kit, dt);
            Assert.IsTrue(setup.Rig.IsThirdPerson);

            // 이 컴포넌트가 꺼지면 요청이 없어 바로 1인칭이다.
            setup.View.enabled = false;
            setup.Rig.Apply();
            Assert.IsFalse(setup.Rig.IsThirdPerson);
            Assert.IsTrue(setup.Camera.enabled);

            // 드라이버가 꺼지면(판이 끝남) 돌진 상태가 남아 있어도 돌아오기 시작한다.
            setup.View.enabled = true;
            setup.Driver.enabled = false;
            for (var i = 0; i < 60 && setup.View.Progress > 0f; i++)
            {
                setup.View.Step(dt);
                setup.Rig.Apply();
            }

            Assert.IsTrue(kit.IsCharging);
            Assert.IsFalse(setup.Rig.IsThirdPerson);
            setup.Dispose();
        }

        [Test]
        public void View_HigherPriorityDevRequest_Wins()
        {
            var setup = NewPlayer();
            var kit = setup.BindKit();
            setup.Driver.UseSkill1(Vector3.forward);
            setup.Driver.Step(1f / 60f);
            setup.View.Step(1f / 60f);
            var dev = new Vector3(5f, 5f, 5f);
            setup.Rig.Request(dev, Quaternion.identity, Game.Runtime.Dev.DevThirdPersonView.Priority);
            setup.Rig.Apply();

            Assert.IsTrue(kit.IsCharging);
            Assert.AreEqual(0f, Vector3.Distance(dev, setup.Rig.ViewCamera.transform.position), Tolerance);
            setup.Dispose();
        }

        // ---- 도우미 ----

        private (ThirdPersonViewRig rig, Camera camera, Renderer arms) NewRig()
        {
            var player = objects.NewGameObject("Player");
            var camera = objects.NewGameObject("Camera").AddComponent<Camera>();
            camera.transform.SetParent(player.transform, false);
            camera.nearClipPlane = 0.05f;
            var arms = objects.NewGameObject("Arms").AddComponent<MeshRenderer>();
            arms.transform.SetParent(camera.transform, false);
            var rig = player.AddComponent<ThirdPersonViewRig>();
            rig.SetFirstPersonCamera(camera);
            return (rig, camera, arms);
        }

        private PlayerSetup NewPlayer()
        {
            var (rig, camera, _) = NewRig();
            var player = rig.gameObject;
            camera.transform.localPosition = new Vector3(0f, 1.65f, 0f);
            var setup = new PlayerSetup
            {
                Body = player.transform,
                Rig = rig,
                Camera = camera,
                Motor = player.AddComponent<UnitMotorDriver>(),
                Driver = player.AddComponent<EmberKitDriver>(),
            };
            setup.View = player.AddComponent<ChargeThirdPersonView>();
            FeedbackTestObjects.Set(setup.View, "rig", rig);
            setup.View.SetSettings(Settings);
            return setup;
        }

        private static void Frame(PlayerSetup setup, EmberKit kit, float dt)
        {
            setup.Driver.Step(dt);
            setup.View.Step(dt);
            setup.Rig.Apply();
        }

        private sealed class PlayerSetup
        {
            public Transform Body;
            public ThirdPersonViewRig Rig;
            public Camera Camera;
            public UnitMotorDriver Motor;
            public EmberKitDriver Driver;
            public ChargeThirdPersonView View;
            private readonly UnitRegistry registry = new UnitRegistry();
            private EmberKitAsset kitAsset;

            // 수치는 EmberKitAsset의 기본값을 쓴다(생성자 인자 순서에 묶이지 않게).
            public EmberKit BindKit()
            {
                kitAsset = ScriptableObject.CreateInstance<EmberKitAsset>();
                var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Player, System.Numerics.Vector3.Zero);
                var kit = new EmberKit(registry, unit, new AttackDefinition(10, 0.1f, 60f, 30, 2f), kitAsset.ToDefinition(),
                    () => new List<Hero>());
                Driver.Bind(kit, Motor);
                return kit;
            }

            public void Dispose()
            {
                if (kitAsset != null)
                {
                    Object.DestroyImmediate(kitAsset);
                }
            }
        }
    }
}
