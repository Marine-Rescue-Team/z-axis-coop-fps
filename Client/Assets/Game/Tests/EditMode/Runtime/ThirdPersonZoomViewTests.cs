using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    /// <summary>
    /// 줌아웃 3인칭(ThirdPersonZoomView, #246): 진행 시간, 카메라 자리, 몸·팔 섞기, 벽, 우선순위, 원래대로 돌리기.
    /// 한 프레임은 (부르는 쪽 Request) → zoom.Step → rig.Apply로 흉내 낸다.
    /// </summary>
    public class ThirdPersonZoomViewTests
    {
        private const float Tolerance = 1e-4f;
        private const int LocalBodyLayer = 8;
        private const string LitShader = "Universal Render Pipeline/Lit";
        private const string DitherShader = "Hidden/Game/LitDitherFade";

        private static readonly ThirdPersonZoomSettings Zoom = ThirdPersonZoomSettings.Default;

        private FeedbackTestObjects objects;
        private readonly List<Material> materials = new List<Material>();

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var camera in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (camera != null && camera.name == "ThirdPersonViewCamera")
                {
                    Object.DestroyImmediate(camera.gameObject);
                }
            }

            objects.DestroyAll();
            foreach (var material in materials)
            {
                if (material != null)
                {
                    Object.DestroyImmediate(material);
                }
            }

            materials.Clear();
        }

        // ---- 수치 ----

        [Test]
        public void Fades_RampOverTheirRanges_AndDefaultsAreOrdered()
        {
            var s = Zoom;
            Assert.Less(s.armsFadeStart, s.armsFadeEnd);
            Assert.Less(s.bodyFadeStart, s.bodyFadeEnd);
            Assert.Less(s.bodyFadeEnd, s.Offset.magnitude, "body is fully visible before the end pose");
            Assert.AreEqual(0f, s.BodyFade(s.bodyFadeStart));
            Assert.AreEqual(1f, s.BodyFade(s.bodyFadeEnd));
            Assert.AreEqual(1f, s.ArmsFade(s.armsFadeStart));
            Assert.AreEqual(0f, s.ArmsFade(s.armsFadeEnd));

            var previousBody = 0f;
            var previousArms = 1f;
            for (var d = 0f; d <= 3f; d += 0.01f)
            {
                Assert.GreaterOrEqual(s.BodyFade(d), previousBody);
                Assert.LessOrEqual(s.ArmsFade(d), previousArms);
                previousBody = s.BodyFade(d);
                previousArms = s.ArmsFade(d);
            }

            // 끝과 시작이 같으면 그 거리에서 바로 바뀐다.
            s.bodyFadeEnd = s.bodyFadeStart;
            Assert.AreEqual(0f, s.BodyFade(s.bodyFadeStart - 0.01f));
            Assert.AreEqual(1f, s.BodyFade(s.bodyFadeStart));
        }

        [Test]
        public void Direction_IsBehindOnTheYawPlane()
        {
            // 오른쪽(+X)을 보고 30도 내려다보는 눈. 위아래 시점은 끝 자리를 옮기지 않는다.
            var direction = ThirdPersonZoomView.Direction(Zoom, Quaternion.Euler(30f, 90f, 0f));
            var expected = Quaternion.Euler(0f, 90f, 0f) * Zoom.Offset.normalized;
            Assert.AreEqual(0f, Vector3.Distance(expected, direction), Tolerance);
            Assert.Less(direction.x, 0f);
        }

        // ---- 진행 ----

        [TestCase(1f / 60f)]
        [TestCase(1f / 30f)]
        [TestCase(1f / 15f)]
        public void Timing_IsTheSameAtAnyFrameRate(float dt)
        {
            var setup = NewPlayer();
            var time = 0f;
            while (time < Zoom.outTime - 1e-5f)
            {
                setup.Frame(dt, true);
                time += dt;
            }

            Assert.AreEqual(1f, setup.View.Progress, Tolerance);
            Assert.AreEqual(Zoom.Offset.magnitude, setup.View.LastDistance, Tolerance);

            var outFor = 0f;
            for (var i = 0; i < 1000 && setup.View.Progress > 0f; i++)
            {
                setup.Frame(dt, false);
                if (setup.View.Progress > 0f)
                {
                    outFor += dt;
                }
            }

            var total = Zoom.hold + Zoom.inTime;
            Assert.That(outFor, Is.LessThan(total + 1e-4f), "stays out no longer than hold + in");
            Assert.That(outFor, Is.GreaterThanOrEqualTo(total - dt - 1e-4f), "returns no earlier than one frame before hold + in");
            Assert.IsFalse(setup.Rig.IsThirdPerson);
        }

        [Test]
        public void Hold_IsSpentFirst_EvenInOneLongFrame_AndRestartsOnANewRequest()
        {
            var setup = NewPlayer();
            setup.Frame(1f, true);
            setup.Frame(Zoom.hold, false);
            Assert.AreEqual(1f, setup.View.Progress, Tolerance, "still holding");
            setup.Frame(Zoom.inTime * 0.5f, false);
            Assert.AreEqual(0.5f, setup.View.Progress, Tolerance);

            // 돌아오는 도중 다시 요청하면 그 자리에서 다시 오르고, 끊기면 머무는 시간부터 다시 센다.
            setup.Frame(Zoom.outTime * 0.25f, true);
            Assert.AreEqual(0.75f, setup.View.Progress, Tolerance);
            setup.Frame(Zoom.hold + Zoom.inTime * 0.25f, false);
            Assert.AreEqual(0.5f, setup.View.Progress, Tolerance);
        }

        [Test]
        public void ZeroTimes_JumpStraightOutAndBack()
        {
            var setup = NewPlayer();
            var settings = Zoom;
            settings.outTime = 0f;
            settings.inTime = 0f;
            settings.hold = 0f;
            setup.View.Request(settings);
            setup.View.Step(0.016f);
            setup.Rig.Apply();
            Assert.AreEqual(1f, setup.View.Progress);
            setup.View.Step(0.016f);
            setup.Rig.Apply();
            Assert.AreEqual(0f, setup.View.Progress);
            Assert.IsFalse(setup.Rig.IsThirdPerson);
        }

        [Test]
        public void HigherZoomRequest_SetsTheSettingsForTheFrame()
        {
            var setup = NewPlayer();
            var slow = Zoom;
            slow.outTime = 1f;
            setup.View.Request(slow, 5);
            setup.View.Request(Zoom, 0);
            setup.View.Step(0.1f);
            Assert.AreEqual(0.1f, setup.View.Progress, Tolerance);
        }

        // ---- 카메라와 섞기 ----

        [Test]
        public void ZoomsOutFromTheEye_FadingBodyInAndArmsOut_ThenRestores()
        {
            var setup = NewPlayer();
            const float dt = 1f / 60f;
            var bodyMaterial = setup.Body.sharedMaterial;
            var armsMaterial = setup.Arms.sharedMaterial;

            setup.Frame(dt, true);
            Assert.IsTrue(setup.Rig.IsThirdPerson);
            Assert.IsFalse(setup.Camera.enabled);
            Assert.Less(setup.View.LastDistance, Zoom.armsFadeStart, "starts at the eye, no jump");
            Assert.Less(setup.Rig.ViewCamera.transform.position.z, setup.Camera.transform.position.z, "behind the eye");
            Assert.IsTrue(setup.Body.forceRenderingOff, "body not drawn next to the eye");
            Assert.IsFalse(setup.Arms.forceRenderingOff, "the rig leaves the fading arms alone");
            Assert.IsTrue(setup.Muzzle.forceRenderingOff, "other first-person things are hidden as before");

            var previous = setup.View.LastDistance;
            var sawBodyDither = false;
            var sawArmsDither = false;
            for (var i = 0; i < 60 && setup.View.Progress < 1f; i++)
            {
                setup.Frame(dt, true);
                Assert.GreaterOrEqual(setup.View.LastDistance, previous - 1e-5f, "moves out continuously");
                Assert.LessOrEqual(setup.View.LastDistance - previous, Zoom.Offset.magnitude * 1.6f * dt / Zoom.outTime + 1e-4f, "no jump");
                previous = setup.View.LastDistance;
                sawBodyDither |= setup.Body.sharedMaterial.shader.name == DitherShader && !setup.Body.forceRenderingOff;
                sawArmsDither |= setup.Arms.sharedMaterial.shader.name == DitherShader && !setup.Arms.forceRenderingOff;
            }

            Assert.IsTrue(sawBodyDither && sawArmsDither, "both fade through partial frames");
            Assert.AreSame(bodyMaterial, setup.Body.sharedMaterial, "full body uses its own material");
            Assert.IsTrue(setup.Arms.forceRenderingOff, "arms gone at the end pose");
            var view = setup.Rig.ViewCamera.transform;
            Assert.AreEqual(Zoom.tilt, Quaternion.Angle(setup.Camera.transform.rotation, view.rotation), 1e-2f, "looks down by tilt at the end");

            for (var i = 0; i < 600 && setup.Rig.IsThirdPerson; i++)
            {
                setup.Frame(dt, false);
            }

            Assert.IsFalse(setup.Rig.IsThirdPerson);
            Assert.IsTrue(setup.Camera.enabled);
            Assert.IsFalse(setup.View.IsFading);
            Assert.AreSame(bodyMaterial, setup.Body.sharedMaterial);
            Assert.AreSame(armsMaterial, setup.Arms.sharedMaterial);
            Assert.IsFalse(setup.Body.forceRenderingOff);
            Assert.IsFalse(setup.Arms.forceRenderingOff);
            Assert.IsFalse(setup.Muzzle.forceRenderingOff);
            Assert.IsFalse(setup.Body.HasPropertyBlock());
            Assert.IsFalse(setup.Arms.HasPropertyBlock());
            Assert.AreEqual(LitShader, bodyMaterial.shader.name);
        }

        [Test]
        public void FollowsTheFirstPersonViewDirection()
        {
            var setup = NewPlayer();
            setup.Frame(1f, true);
            setup.Root.rotation = Quaternion.Euler(0f, 40f, 0f);
            setup.Frame(1f / 60f, false);
            var view = setup.Rig.ViewCamera.transform;
            Assert.AreEqual(40f, view.eulerAngles.y, 1e-2f);
            var flat = Vector3.ProjectOnPlane(setup.Camera.transform.position - view.position, Vector3.up);
            Assert.AreEqual(0f, Vector3.Angle(setup.Root.forward, flat), 1e-1f, "camera stays behind the turned body");
        }

        [Test]
        public void MarkedEffects_ShowOnlyOnceTheBodyIsVisible_OrNeverIfSoMarked_ThenRestore()
        {
            var setup = NewPlayer();
            var shown = objects.NewGameObject("ShownEffect");
            shown.transform.SetParent(setup.Root, false);
            shown.AddComponent<OwnZoomVisibility>();
            var shownPart = NewRenderer("Part", null, shown.transform);
            var hidden = NewRenderer("HiddenEffect", null, setup.Root);
            hidden.gameObject.AddComponent<OwnZoomVisibility>().showWhenBodyVisible = false;
            var unmarked = NewRenderer("Unmarked", null, setup.Root);
            const float dt = 1f / 60f;

            setup.Frame(dt, true);
            Assert.IsTrue(shownPart.forceRenderingOff, "hidden while the camera is close");
            Assert.IsTrue(hidden.forceRenderingOff);
            Assert.IsFalse(unmarked.forceRenderingOff, "only marked things are touched");

            // 줌아웃 중에 새로 생긴 자식도 같은 대접을 받는다.
            var later = NewRenderer("Later", null, shown.transform);
            setup.Frame(dt, true);
            Assert.IsTrue(later.forceRenderingOff);

            while (setup.View.BodyFadeValue < 1f)
            {
                Assert.IsTrue(shownPart.forceRenderingOff, "not before the body is fully in");
                setup.Frame(dt, true);
            }

            Assert.IsFalse(shownPart.forceRenderingOff, "shown once the body is fully in");
            Assert.IsFalse(later.forceRenderingOff);
            Assert.IsTrue(hidden.forceRenderingOff, "never shown in my own zoom");

            // 돌아오는 길에는 몸이 사라지기 시작하면 다시 숨는다.
            var hiddenAgain = false;
            for (var i = 0; i < 600 && setup.View.Progress > 0f; i++)
            {
                setup.Frame(dt, false);
                if (setup.View.Progress > 0f && setup.View.BodyFadeValue < 1f)
                {
                    hiddenAgain |= shownPart.forceRenderingOff;
                    Assert.IsTrue(shownPart.forceRenderingOff, "hidden again before the camera gets close");
                }
            }

            Assert.IsTrue(hiddenAgain);
            Assert.IsFalse(shownPart.forceRenderingOff);
            Assert.IsFalse(later.forceRenderingOff);
            Assert.IsFalse(hidden.forceRenderingOff);
        }

        [Test]
        public void HigherRigRequest_Wins_AndLeavesBodyArmsAndMarkedAsTheyAre()
        {
            var setup = NewPlayer();
            var effect = NewRenderer("Effect", null, setup.Root);
            effect.gameObject.AddComponent<OwnZoomVisibility>();
            var armsMaterial = setup.Arms.sharedMaterial;
            setup.Frame(1f / 60f, true);
            setup.Frame(1f / 60f, true);
            Assert.IsTrue(setup.View.IsFading);

            var dev = new Vector3(5f, 5f, 5f);
            setup.Rig.Request(dev, Quaternion.identity, 100);
            setup.Frame(1f / 60f, true);

            Assert.AreEqual(0f, Vector3.Distance(dev, setup.Rig.ViewCamera.transform.position), Tolerance);
            Assert.IsFalse(setup.View.IsFading);
            Assert.AreSame(armsMaterial, setup.Arms.sharedMaterial);
            Assert.IsFalse(setup.Body.forceRenderingOff);
            Assert.IsFalse(effect.forceRenderingOff);
        }

        [Test]
        public void HigherRigRequestEnding_HandsTheFadedOutArmsBackHidden()
        {
            // 개발용 3인칭이 켜진 동안 rig가 팔을 숨겼다가, 꺼진 프레임에 줌아웃이 팔(보이는 비율 0)을 넘겨받는다.
            var setup = NewPlayer();
            setup.Frame(1f, true);
            Assert.IsTrue(setup.Arms.forceRenderingOff, "arms gone at the end pose");
            setup.Rig.Request(Vector3.one, Quaternion.identity, 100);
            setup.Frame(1f / 60f, true);
            Assert.IsTrue(setup.Arms.forceRenderingOff, "the dev view hides first-person renderers");

            setup.Frame(1f / 60f, true);
            Assert.AreEqual(0f, setup.View.ArmsFadeValue);
            Assert.IsTrue(setup.Arms.forceRenderingOff, "no frame of solid arms in the third-person view");

            for (var i = 0; i < 600 && setup.View.Progress > 0f; i++)
            {
                setup.Frame(1f / 60f, false);
            }

            Assert.IsFalse(setup.Arms.forceRenderingOff, "back to normal in first person");
        }

        [Test]
        public void DisabledMidFade_RestoresAtOnce()
        {
            var setup = NewPlayer();
            var armsMaterial = setup.Arms.sharedMaterial;
            for (var i = 0; i < 3; i++)
            {
                setup.Frame(1f / 60f, true);
            }

            Assert.IsTrue(setup.View.IsFading);
            // 에디트 모드에서는 enabled를 꺼도 OnDisable 메시지가 오지 않아 직접 부른다(플레이 중에는 유니티가 부른다).
            setup.View.enabled = false;
            typeof(ThirdPersonZoomView).GetMethod("OnDisable", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(setup.View, null);
            setup.Rig.Apply();
            Assert.IsFalse(setup.Rig.IsThirdPerson);
            Assert.IsFalse(setup.View.IsFading);
            Assert.AreSame(armsMaterial, setup.Arms.sharedMaterial);
            Assert.IsFalse(setup.Arms.forceRenderingOff);
            Assert.IsFalse(setup.Body.forceRenderingOff);
        }

        // ---- 벽 ----

        [Test]
        public void WallFurtherBehind_PullsTheCameraIn_AndKeepsTheBody()
        {
            var setup = NewPlayer();
            NewWall(-2f);
            setup.Frame(1f, true);

            Assert.IsTrue(setup.Rig.IsThirdPerson);
            Assert.Greater(setup.Rig.ViewCamera.transform.position.z, -1.9f + Zoom.collisionRadius - 0.01f, "in front of the wall face");
            Assert.Less(setup.View.LastDistance, Zoom.Offset.magnitude);
            Assert.AreEqual(1f, setup.View.BodyFadeValue);
        }

        [Test]
        public void WallRightBehind_GlidesBackToTheEye_AndStaysFirstPersonUntilTheNextRequest()
        {
            var setup = NewPlayer();
            const float dt = 1f / 60f;
            var wall = NewWall(-0.6f);
            var furthest = 0f;
            var cameFirstPerson = false;
            for (var i = 0; i < 30; i++)
            {
                setup.Frame(dt, true);
                if (setup.Rig.IsThirdPerson)
                {
                    Assert.IsFalse(cameFirstPerson, "does not go back out while still requested");
                    Assert.Greater(setup.Rig.ViewCamera.transform.position.z, -0.5f + Zoom.collisionRadius - 0.01f, "in front of the wall");
                    furthest = Mathf.Max(furthest, setup.View.LastDistance);
                }
                else
                {
                    cameFirstPerson = true;
                }
            }

            Assert.IsTrue(cameFirstPerson, "gave up the third-person view");
            Assert.Less(furthest, Zoom.bodyFadeEnd);
            Assert.IsFalse(setup.View.IsFading);
            Assert.AreEqual(LitShader, setup.Arms.sharedMaterial.shader.name);

            // 벽이 없어져도 요청이 이어지는 동안은 다시 나가지 않는다(깜박이지 않게). 요청이 끊겼다 다시 오면 나간다.
            Object.DestroyImmediate(wall.gameObject);
            Physics.SyncTransforms();
            setup.Frame(dt, true);
            Assert.IsFalse(setup.Rig.IsThirdPerson);
            for (var i = 0; i < 60 && setup.View.Progress > 0f; i++)
            {
                setup.Frame(dt, false);
            }

            setup.Frame(dt, true);
            Assert.IsTrue(setup.Rig.IsThirdPerson, "a new request goes out again");
        }

        [Test]
        public void NewRequestAfterABlockedZoom_StartsFromWhereTheCameraIs()
        {
            var setup = NewPlayer();
            const float dt = 1f / 60f;
            var wall = NewWall(-0.6f);
            for (var i = 0; i < 30; i++)
            {
                setup.Frame(dt, true);
            }

            Assert.IsFalse(setup.Rig.IsThirdPerson, "blocked: back at the eye");
            Assert.Greater(setup.View.Progress, 0.9f);

            // 벽이 없어지고, 돌아오는 시간 안에 요청이 끊겼다 다시 온다.
            Object.DestroyImmediate(wall.gameObject);
            Physics.SyncTransforms();
            setup.Frame(dt, false);
            var previous = 0f;
            for (var i = 0; i < 30; i++)
            {
                setup.Frame(dt, true);
                Assert.LessOrEqual(setup.View.LastDistance - previous, Zoom.Offset.magnitude * 1.6f * dt / Zoom.outTime + 1e-4f,
                    "moves out continuously from the eye, frame " + i);
                previous = setup.View.LastDistance;
            }

            Assert.AreEqual(Zoom.Offset.magnitude, setup.View.LastDistance, Tolerance, "reaches the end pose");
        }

        [Test]
        public void OwnCollidersOtherUnitsAndLooseDebris_DoNotBlock()
        {
            var setup = NewPlayer();
            var capsule = setup.Root.gameObject.AddComponent<CapsuleCollider>();
            capsule.height = 1.8f;
            capsule.radius = 0.4f;
            capsule.center = new Vector3(0f, 0.9f, 0f);
            var ally = objects.NewGameObject("Ally").AddComponent<CharacterController>();
            ally.transform.position = new Vector3(0f, 1f, -1f);
            var debris = objects.NewGameObject("Debris").AddComponent<BoxCollider>();
            debris.gameObject.AddComponent<Rigidbody>();
            debris.transform.position = new Vector3(0f, 2f, -1.8f);
            Physics.SyncTransforms();

            setup.Frame(1f, true);
            Assert.AreEqual(Zoom.Offset.magnitude, setup.View.LastDistance, Tolerance);
        }

        // ---- 도우미 ----

        private BoxCollider NewWall(float z)
        {
            var wall = objects.NewGameObject("Wall").AddComponent<BoxCollider>();
            wall.size = new Vector3(10f, 10f, 0.2f);
            wall.transform.position = new Vector3(0f, 1.6f, z);
            Physics.SyncTransforms();
            return wall;
        }

        private Material NewLit(Color color)
        {
            var material = new Material(Shader.Find(LitShader));
            material.SetColor("_BaseColor", color);
            materials.Add(material);
            return material;
        }

        private MeshRenderer NewRenderer(string name, Material material, Transform parent, int layer = 0)
        {
            var go = objects.NewGameObject(name);
            go.layer = layer;
            go.transform.SetParent(parent, false);
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        private Setup NewPlayer()
        {
            var player = objects.NewGameObject("Player");
            var camera = objects.NewGameObject("Camera").AddComponent<Camera>();
            camera.transform.SetParent(player.transform, false);
            camera.transform.localPosition = new Vector3(0f, 1.65f, 0f);
            camera.nearClipPlane = 0.05f;
            camera.cullingMask = ~(1 << LocalBodyLayer);
            var rig = player.AddComponent<ThirdPersonViewRig>();
            rig.SetFirstPersonCamera(camera);
            var view = player.AddComponent<ThirdPersonZoomView>();
            view.Setup(rig, Shader.Find(DitherShader));
            // 몸은 PlayerLocality.Body 아래의 렌더러다. 내 캐릭터로 정하면 몸 렌더러가 LocalBody로 옮겨진다.
            var bodyRoot = objects.NewGameObject("BodyRoot").transform;
            bodyRoot.SetParent(player.transform, false);
            var body = NewRenderer("Body", NewLit(Color.gray), bodyRoot);
            var locality = player.GetComponent<PlayerLocality>();
            var serialized = new UnityEditor.SerializedObject(locality);
            serialized.FindProperty("body").objectReferenceValue = bodyRoot;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            locality.IsLocalPlayer = true;
            Assert.AreEqual(LocalBodyLayer, body.gameObject.layer);
            return new Setup
            {
                Root = player.transform,
                Rig = rig,
                Camera = camera,
                View = view,
                Body = body,
                Arms = NewRenderer("Arms", NewLit(Color.white), camera.transform),
                Muzzle = NewRenderer("Muzzle", null, camera.transform),
            };
        }

        private sealed class Setup
        {
            public Transform Root;
            public ThirdPersonViewRig Rig;
            public Camera Camera;
            public ThirdPersonZoomView View;
            public MeshRenderer Body;
            public MeshRenderer Arms;
            public MeshRenderer Muzzle;

            public void Frame(float dt, bool request)
            {
                if (request)
                {
                    View.Request(Zoom);
                }

                View.Step(dt);
                Rig.Apply();
            }
        }
    }
}
