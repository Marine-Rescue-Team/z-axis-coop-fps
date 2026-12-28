using System.Collections.Generic;
using Game.Core;
using Game.Data;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    /// <summary>
    /// 돌진 중 3인칭 보기(#246): 화면 바꾸기(ThirdPersonViewRig)와, 돌진 중에만 줌아웃 3인칭을 요청하는 ChargeThirdPersonView.
    /// 줌아웃 자체는 ThirdPersonZoomViewTests에서 본다.
    /// </summary>
    public class ChargeThirdPersonViewTests
    {
        private const float Tolerance = 1e-4f;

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

        [Test]
        public void Rig_HasRequestAbove_SeesOnlyHigherPendingRequests()
        {
            var (rig, _, _) = NewRig();
            Assert.IsFalse(rig.HasRequestAbove(0));
            rig.Request(Vector3.zero, Quaternion.identity, 100);
            Assert.IsTrue(rig.HasRequestAbove(0));
            Assert.IsFalse(rig.HasRequestAbove(100));
            rig.Apply();
            Assert.IsFalse(rig.HasRequestAbove(0), "requests last one frame");
        }

        // ---- ChargeThirdPersonView ----

        [Test]
        public void Charge_RequestsTheZoomOnlyWhileCharging_WithItsSettings()
        {
            var setup = NewPlayer();
            var kit = setup.BindKit();
            const float dt = 1f / 60f;

            Frame(setup, dt);
            Assert.AreEqual(0f, setup.Zoom.Progress);

            Assert.IsTrue(setup.Driver.UseSkill1(Vector3.forward));
            Frame(setup, dt);
            Assert.IsTrue(kit.IsCharging);
            Assert.IsTrue(setup.Rig.IsThirdPerson, "third person on the first charging frame");
            Assert.AreEqual(dt / setup.Charge.Settings.outTime, setup.Zoom.Progress, Tolerance);

            var frames = 0;
            while (kit.IsCharging && frames < 1000)
            {
                Frame(setup, dt);
                frames++;
                Assert.IsTrue(setup.Rig.IsThirdPerson, "third person for the whole charge");
            }

            var outFrames = 0;
            while (setup.Rig.IsThirdPerson && outFrames < 1000)
            {
                Frame(setup, dt);
                outFrames++;
            }

            var settings = setup.Charge.Settings;
            Assert.IsTrue(setup.Camera.enabled);
            Assert.That(outFrames * dt, Is.LessThanOrEqualTo(settings.hold + settings.inTime + 2f * dt));
            setup.Dispose();
        }

        [Test]
        public void Charge_DriverDisabled_StopsRequesting()
        {
            var setup = NewPlayer();
            var kit = setup.BindKit();
            const float dt = 1f / 60f;
            setup.Driver.UseSkill1(Vector3.forward);
            Frame(setup, dt);
            Assert.IsTrue(setup.Rig.IsThirdPerson);

            // 드라이버가 꺼지면(판이 끝남) 돌진 상태가 남아 있어도 돌아온다.
            setup.Driver.enabled = false;
            for (var i = 0; i < 60 && setup.Zoom.Progress > 0f; i++)
            {
                setup.Charge.Step();
                setup.Zoom.Step(dt);
                setup.Rig.Apply();
            }

            Assert.IsTrue(kit.IsCharging);
            Assert.IsFalse(setup.Rig.IsThirdPerson);
            setup.Dispose();
        }

        [Test]
        public void Charge_OtherPlayersEmber_DoesNotChangeMyView()
        {
            // 시험에서는 엠버가 여럿일 수 있다. 남의 엠버가 돌진해도 내 화면(내 rig)은 1인칭 그대로이고, 남의 줌아웃도 움직이지 않는다.
            var mine = NewPlayer();
            var other = NewPlayer(local: false);
            mine.BindKit();
            var otherKit = other.BindKit();
            const float dt = 1f / 60f;

            Assert.IsTrue(other.Driver.UseSkill1(Vector3.forward));
            for (var i = 0; i < 10; i++)
            {
                Frame(other, dt);
                Frame(mine, dt);
            }

            Assert.IsTrue(otherKit.IsCharging);
            Assert.AreEqual(0f, other.Zoom.Progress);
            Assert.IsFalse(other.Zoom.IsRequesting);
            Assert.IsFalse(other.Rig.IsThirdPerson);
            Assert.AreEqual(0f, mine.Zoom.Progress);
            Assert.IsFalse(mine.Rig.IsThirdPerson);
            Assert.IsTrue(mine.Camera.enabled);

            // 켜져 있는 줌아웃에 직접 요청해도 남의 캐릭터면 받지 않는다.
            other.Zoom.Request(ThirdPersonZoomSettings.Default);
            other.Zoom.Step(dt);
            other.Rig.Apply();
            Assert.AreEqual(0f, other.Zoom.Progress);
            Assert.IsFalse(other.Rig.IsThirdPerson);
            mine.Dispose();
            other.Dispose();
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

        private PlayerSetup NewPlayer(bool local = true)
        {
            var (rig, camera, _) = NewRig();
            var player = rig.gameObject;
            camera.transform.localPosition = new Vector3(0f, 1.65f, 0f);
            var setup = new PlayerSetup
            {
                Rig = rig,
                Camera = camera,
                Motor = player.AddComponent<UnitMotorDriver>(),
                Driver = player.AddComponent<EmberKitDriver>(),
                Zoom = player.AddComponent<ThirdPersonZoomView>(),
            };
            setup.Zoom.Setup(rig, Shader.Find("Hidden/Game/LitDitherFade"));
            setup.Charge = player.AddComponent<ChargeThirdPersonView>();
            // 이 PC의 플레이어인지(RequireComponent로 붙는 PlayerLocality는 기본이 남의 캐릭터다).
            player.GetComponent<PlayerLocality>().IsLocalPlayer = local;
            return setup;
        }

        private static void Frame(PlayerSetup setup, float dt)
        {
            setup.Driver.Step(dt);
            setup.Charge.Step();
            setup.Zoom.Step(dt);
            setup.Rig.Apply();
        }

        private sealed class PlayerSetup
        {
            public ThirdPersonViewRig Rig;
            public Camera Camera;
            public UnitMotorDriver Motor;
            public EmberKitDriver Driver;
            public ThirdPersonZoomView Zoom;
            public ChargeThirdPersonView Charge;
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
                Object.DestroyImmediate(Zoom);
                if (kitAsset != null)
                {
                    Object.DestroyImmediate(kitAsset);
                }
            }
        }
    }
}
