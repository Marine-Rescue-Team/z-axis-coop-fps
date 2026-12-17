using System.Collections.Generic;
using Game.Core;
using Game.Data;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    /// <summary>
    /// 돌진 중 3인칭 보기의 ZoomFade 방식(#246): 거리별 보이는 비율, 화면 점 페이드(RendererDitherFade), 그리고 ChargeThirdPersonView가
    /// 눈에서 끊김 없이 물러나며 몸·팔을 섞고, 끝나면 재질·렌더러를 정확히 원래대로 돌리는지.
    /// 한 프레임은 kit.Tick(드라이버 Step) → ChargeThirdPersonView.Step → rig.Apply로 흉내 낸다.
    /// </summary>
    public class ChargeZoomFadeTests
    {
        private const int LocalBodyLayer = 8;
        private const string LitShader = "Universal Render Pipeline/Lit";
        private const string DitherShader = "Hidden/Game/LitDitherFade";

        private FeedbackTestObjects objects;
        private readonly List<Material> materials = new List<Material>();

        private static ChargeViewSettings Zoom
        {
            get
            {
                var settings = ChargeViewSettings.Default;
                settings.mode = ChargeViewMode.ZoomFade;
                return settings;
            }
        }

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
        public void Default_IsZoomFade_WithOrderedFadeDistances()
        {
            var settings = ChargeViewSettings.Default;
            Assert.AreEqual(ChargeViewMode.ZoomFade, settings.mode);
            Assert.Less(settings.armsFadeStart, settings.armsFadeEnd);
            Assert.Less(settings.bodyFadeStart, settings.bodyFadeEnd);
            Assert.Less(settings.bodyFadeEnd, settings.Offset.magnitude, "body is fully visible before the end pose");
            Assert.Greater(settings.zoomOutTime, 0f);
            Assert.Greater(settings.zoomInTime, 0f);
        }

        [Test]
        public void ZoomFade_StartsAtTheEye_CutStartsAtTheSwapDistance()
        {
            var zoom = Zoom;
            Assert.AreEqual(0f, ChargeViewBlend.CameraDistance(zoom, 0f), 1e-5f);
            Assert.AreEqual(zoom.Offset.magnitude, ChargeViewBlend.CameraDistance(zoom, 1f), 1e-4f);

            var cut = zoom;
            cut.mode = ChargeViewMode.Cut;
            Assert.AreEqual(cut.swapDistance, ChargeViewBlend.CameraDistance(cut, 0f), 1e-5f);
            Assert.AreEqual(cut.outTime, cut.OutTime);
            Assert.AreEqual(zoom.zoomOutTime, zoom.OutTime);
            Assert.AreEqual(zoom.zoomInTime, zoom.InTime);
        }

        [Test]
        public void Fades_RampOverTheirRanges()
        {
            var s = Zoom;
            Assert.AreEqual(0f, s.BodyFade(0f));
            Assert.AreEqual(0f, s.BodyFade(s.bodyFadeStart));
            Assert.AreEqual(1f, s.BodyFade(s.bodyFadeEnd));
            Assert.AreEqual(1f, s.BodyFade(10f));
            Assert.AreEqual(1f, s.ArmsFade(0f));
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

        // ---- RendererDitherFade ----

        [Test]
        public void DitherFade_SwapsToRuntimeCopies_AndRestoresExactly()
        {
            var original = NewLit(Color.green);
            var before = original.GetColor("_BaseColor");
            var renderer = NewRenderer("Body", original);
            var fade = new RendererDitherFade(Shader.Find(DitherShader));
            fade.Add(renderer);

            fade.SetFade(0.5f);
            var faded = renderer.sharedMaterial;
            Assert.AreNotSame(original, faded);
            Assert.AreEqual(DitherShader, faded.shader.name);
            Assert.AreEqual(0.5f, faded.GetFloat("_DitherFade"), 1e-5f);
            Assert.AreEqual(before, faded.GetColor("_BaseColor"), "copies the material's values");
            Assert.IsFalse(renderer.forceRenderingOff);

            fade.SetFade(0f);
            Assert.IsTrue(renderer.forceRenderingOff, "fully faded is not drawn at all");

            fade.SetFade(0.25f);
            Assert.AreSame(faded, renderer.sharedMaterial, "the copy is made once and reused");
            Assert.AreEqual(1, fade.DitherMaterialCount);

            fade.SetFade(1f);
            Assert.AreSame(original, renderer.sharedMaterial);
            Assert.IsFalse(renderer.forceRenderingOff);
            Assert.IsFalse(renderer.HasPropertyBlock());
            Assert.AreEqual(LitShader, original.shader.name, "the shared material is untouched");
            Assert.AreEqual(before, original.GetColor("_BaseColor"));
            Assert.IsFalse(original.HasProperty("_DitherFade") && original.GetFloat("_DitherFade") != 0f);

            fade.SetFade(0.5f);
            fade.Dispose();
            Assert.AreSame(original, renderer.sharedMaterial, "dispose restores first");
            Assert.IsTrue(faded == null, "dispose destroys the copies");
        }

        [Test]
        public void DitherFade_SharesOneCopyPerMaterial_AndKeepsOtherHiding()
        {
            var shared = NewLit(Color.red);
            var a = NewRenderer("A", shared);
            var b = NewRenderer("B", shared);
            var hiddenElsewhere = NewRenderer("Hidden", shared);
            hiddenElsewhere.forceRenderingOff = true;
            var fade = new RendererDitherFade(Shader.Find(DitherShader));
            fade.Add(a);
            fade.Add(b);
            fade.Add(b);
            fade.Add(hiddenElsewhere);
            Assert.AreEqual(3, fade.Count);

            fade.SetFade(0.5f);
            Assert.AreSame(a.sharedMaterial, b.sharedMaterial);
            Assert.AreEqual(1, fade.DitherMaterialCount);
            fade.SetFade(0f);
            fade.SetFade(1f);
            Assert.IsTrue(hiddenElsewhere.forceRenderingOff, "something else hid it; restore leaves it hidden");
            Assert.IsFalse(a.forceRenderingOff);
            fade.Dispose();
        }

        [Test]
        public void DitherFade_NonLitRenderer_IsShownOrHiddenAtHalf()
        {
            var unlit = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            materials.Add(unlit);
            var renderer = NewRenderer("Effect", unlit);
            var fade = new RendererDitherFade(Shader.Find(DitherShader));
            fade.Add(renderer);

            fade.SetFade(0.6f);
            Assert.AreSame(unlit, renderer.sharedMaterial);
            Assert.IsFalse(renderer.forceRenderingOff);
            fade.SetFade(0.4f);
            Assert.IsTrue(renderer.forceRenderingOff);
            Assert.AreEqual(0, fade.DitherMaterialCount);
            fade.Restore();
            Assert.IsFalse(renderer.forceRenderingOff);
            fade.Dispose();
        }

        // ---- ChargeThirdPersonView, ZoomFade ----

        [Test]
        public void View_ZoomsOutFromTheEye_FadingBodyInAndArmsOut_ThenRestores()
        {
            var setup = NewPlayer();
            var kit = setup.BindKit();
            const float dt = 1f / 60f;
            var bodyMaterial = setup.BodyRenderer.sharedMaterial;
            var armsMaterial = setup.ArmsRenderer.sharedMaterial;

            Assert.IsTrue(setup.Driver.UseSkill1(Vector3.forward));
            Frame(setup, dt);
            Assert.IsTrue(setup.Rig.IsThirdPerson);
            var first = setup.View.LastDistance;
            Assert.Greater(first, 0f);
            Assert.Less(first, Zoom.armsFadeStart, "starts at the eye, no jump");
            Assert.IsTrue(setup.BodyRenderer.forceRenderingOff, "body not drawn next to the eye");
            Assert.IsFalse(setup.ArmsRenderer.forceRenderingOff, "the rig leaves the fading arms alone");
            Assert.IsTrue(setup.OtherFirstPerson.forceRenderingOff, "other first-person things are hidden as before");

            var previous = first;
            var sawBodyDither = false;
            var sawArmsDither = false;
            for (var i = 0; i < 60 && setup.View.Progress < 1f; i++)
            {
                Frame(setup, dt);
                Assert.GreaterOrEqual(setup.View.LastDistance, previous - 1e-5f, "moves out continuously");
                Assert.LessOrEqual(setup.View.LastDistance - previous, Zoom.Offset.magnitude * 1.6f * dt / Zoom.zoomOutTime + 1e-4f, "no jump");
                previous = setup.View.LastDistance;
                sawBodyDither |= setup.BodyRenderer.sharedMaterial.shader.name == DitherShader && !setup.BodyRenderer.forceRenderingOff;
                sawArmsDither |= setup.ArmsRenderer.sharedMaterial.shader.name == DitherShader && !setup.ArmsRenderer.forceRenderingOff;
            }

            Assert.IsTrue(sawBodyDither && sawArmsDither, "both fade through partial frames");
            Assert.AreSame(bodyMaterial, setup.BodyRenderer.sharedMaterial, "full body uses its own material");
            Assert.IsTrue(setup.ArmsRenderer.forceRenderingOff, "arms gone at the end pose");

            for (var i = 0; i < 600 && setup.Rig.IsThirdPerson; i++)
            {
                Frame(setup, dt);
            }

            Assert.IsFalse(setup.Rig.IsThirdPerson);
            Assert.IsFalse(setup.View.IsFading);
            Assert.AreSame(bodyMaterial, setup.BodyRenderer.sharedMaterial);
            Assert.AreSame(armsMaterial, setup.ArmsRenderer.sharedMaterial);
            Assert.IsFalse(setup.BodyRenderer.forceRenderingOff);
            Assert.IsFalse(setup.ArmsRenderer.forceRenderingOff);
            Assert.IsFalse(setup.OtherFirstPerson.forceRenderingOff);
            Assert.IsFalse(setup.BodyRenderer.HasPropertyBlock());
            Assert.IsFalse(setup.ArmsRenderer.HasPropertyBlock());
            Assert.AreEqual(LitShader, bodyMaterial.shader.name);
            setup.Dispose();
        }

        [Test]
        public void View_WallBehind_SlidesBackToTheEye_AndNeverPassesTheWall()
        {
            var setup = NewPlayer();
            var kit = setup.BindKit();
            const float dt = 1f / 60f;
            var wall = objects.NewGameObject("Wall").AddComponent<BoxCollider>();
            wall.size = new Vector3(10f, 10f, 0.2f);
            wall.transform.position = new Vector3(0f, 1.6f, -0.6f);
            Physics.SyncTransforms();

            setup.Driver.UseSkill1(Vector3.forward);
            var furthest = 0f;
            var cameFirstPerson = false;
            for (var i = 0; i < 30; i++)
            {
                setup.Driver.Step(0f);
                setup.View.Step(dt);
                setup.Rig.Apply();
                if (setup.Rig.IsThirdPerson)
                {
                    Assert.IsFalse(cameFirstPerson, "does not go back out in the same charge");
                    Assert.Greater(setup.Rig.ViewCamera.transform.position.z, -0.5f + Zoom.collisionRadius - 0.01f, "in front of the wall");
                    furthest = Mathf.Max(furthest, setup.View.LastDistance);
                }
                else
                {
                    cameFirstPerson = true;
                }
            }

            Assert.IsTrue(kit.IsCharging);
            Assert.IsTrue(cameFirstPerson, "gave up the third-person view");
            Assert.Less(furthest, Zoom.bodyFadeEnd);
            Assert.IsFalse(setup.View.IsFading);
            Assert.IsFalse(setup.BodyRenderer.forceRenderingOff);
            Assert.AreEqual(LitShader, setup.ArmsRenderer.sharedMaterial.shader.name);
            setup.Dispose();
        }

        [Test]
        public void View_DisabledMidFade_RestoresAtOnce()
        {
            var setup = NewPlayer();
            setup.BindKit();
            const float dt = 1f / 60f;
            var armsMaterial = setup.ArmsRenderer.sharedMaterial;
            setup.Driver.UseSkill1(Vector3.forward);
            for (var i = 0; i < 3; i++)
            {
                Frame(setup, dt);
            }

            Assert.IsTrue(setup.View.IsFading);
            // 에디트 모드에서는 enabled를 꺼도 OnDisable 메시지가 오지 않아 직접 부른다(플레이 중에는 유니티가 부른다).
            setup.View.enabled = false;
            typeof(ChargeThirdPersonView).GetMethod("OnDisable", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(setup.View, null);
            setup.Rig.Apply();
            Assert.IsFalse(setup.Rig.IsThirdPerson);
            Assert.IsFalse(setup.View.IsFading);
            Assert.AreSame(armsMaterial, setup.ArmsRenderer.sharedMaterial);
            Assert.IsFalse(setup.ArmsRenderer.forceRenderingOff);
            Assert.IsFalse(setup.BodyRenderer.forceRenderingOff);
            setup.Dispose();
        }

        // ---- 도우미 ----

        private Material NewLit(Color color)
        {
            var material = new Material(Shader.Find(LitShader));
            material.SetColor("_BaseColor", color);
            material.EnableKeyword("_NORMALMAP");
            materials.Add(material);
            return material;
        }

        private MeshRenderer NewRenderer(string name, Material material, Transform parent = null, int layer = 0)
        {
            var go = objects.NewGameObject(name);
            go.layer = layer;
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }

            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        private PlayerSetup NewPlayer()
        {
            var player = objects.NewGameObject("Player");
            var camera = objects.NewGameObject("Camera").AddComponent<Camera>();
            camera.transform.SetParent(player.transform, false);
            camera.transform.localPosition = new Vector3(0f, 1.65f, 0f);
            camera.nearClipPlane = 0.05f;
            camera.cullingMask = ~(1 << LocalBodyLayer);
            var rig = player.AddComponent<ThirdPersonViewRig>();
            rig.SetFirstPersonCamera(camera);
            var setup = new PlayerSetup
            {
                Rig = rig,
                Motor = player.AddComponent<UnitMotorDriver>(),
                Driver = player.AddComponent<EmberKitDriver>(),
                BodyRenderer = NewRenderer("Body", NewLit(Color.gray), player.transform, LocalBodyLayer),
                ArmsRenderer = NewRenderer("Arms", NewLit(Color.white), camera.transform),
                OtherFirstPerson = NewRenderer("Muzzle", null, camera.transform),
            };
            setup.View = player.AddComponent<ChargeThirdPersonView>();
            FeedbackTestObjects.Set(setup.View, "rig", rig);
            setup.View.SetSettings(Zoom);
            setup.View.SetDitherShader(Shader.Find(DitherShader));
            return setup;
        }

        private static void Frame(PlayerSetup setup, float dt)
        {
            setup.Driver.Step(dt);
            setup.View.Step(dt);
            setup.Rig.Apply();
        }

        private sealed class PlayerSetup
        {
            public ThirdPersonViewRig Rig;
            public UnitMotorDriver Motor;
            public EmberKitDriver Driver;
            public ChargeThirdPersonView View;
            public MeshRenderer BodyRenderer;
            public MeshRenderer ArmsRenderer;
            public MeshRenderer OtherFirstPerson;
            private readonly UnitRegistry registry = new UnitRegistry();
            private EmberKitAsset kitAsset;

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
                Object.DestroyImmediate(View);
                if (kitAsset != null)
                {
                    Object.DestroyImmediate(kitAsset);
                }
            }
        }
    }
}
