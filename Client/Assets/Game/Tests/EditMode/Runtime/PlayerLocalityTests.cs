using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Game.Runtime.Dev;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Game.Runtime.Tests
{
    // 내 캐릭터인지(PlayerLocality, #219 검토): 같은 엠버 프리팹을 둘 놓아도 내 캐릭터는 실행 중에 오브젝트마다 정해지고,
    // 내 1인칭 카메라는 남의 엠버 몸을 그리고 내 몸은 그리지 않는다. 시험에서는 엠버가 여럿일 수 있다.
    public class PlayerLocalityTests
    {
        private const string PrefabPath = "Assets/Game/Prefabs/EmberPlayer.prefab";

        private readonly List<GameObject> created = new List<GameObject>();

        private static GameObject Prefab => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);

        private static int LocalBodyLayer => LayerMask.NameToLayer(PlayerLocality.LocalBodyLayerName);

        [TearDown]
        public void TearDown()
        {
            foreach (var gameObject in created)
            {
                if (gameObject != null)
                {
                    Object.DestroyImmediate(gameObject);
                }
            }

            created.Clear();
        }

        // 플레이에서처럼 만든다: 만들 때 Awake(EditMode에서는 직접 부른다)가 프리팹 값(남의 캐릭터)으로 맞추고, 만든 쪽이 내 캐릭터를 정한다.
        private GameObject Spawn(string name, Vector3 position, float yaw, bool local)
        {
            var instance = Object.Instantiate(Prefab, position, Quaternion.Euler(0f, yaw, 0f));
            instance.name = name;
            created.Add(instance);
            var locality = instance.GetComponent<PlayerLocality>();
            typeof(PlayerLocality).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(locality, null);
            locality.IsLocalPlayer = local;
            return instance;
        }

        private static Renderer[] BodyRenderers(GameObject player)
        {
            return player.GetComponent<CharacterAnimationDriver>().Animator.GetComponentsInChildren<Renderer>(true);
        }

        [Test]
        public void Prefab_IsNobodysPlayer_AndListsWhatOnlyTheLocalPlayerUses()
        {
            var locality = Prefab.GetComponent<PlayerLocality>();
            Assert.That(locality, Is.Not.Null);
            Assert.That(locality.IsLocalPlayer, Is.False, "프리팹은 누구의 것도 아니다");
            Assert.That(locality.Body, Is.SameAs(Prefab.GetComponent<CharacterAnimationDriver>().Animator.transform));
            Assert.That(locality.FirstPersonView, Is.SameAs(Prefab.GetComponentInChildren<Camera>(true).gameObject));
            Assert.That(locality.FirstPersonView.GetComponent<AudioListener>(), Is.Not.Null, "오디오 리스너는 1인칭 보기와 함께 켜고 꺼진다");

            var localOnly = new SerializedObject(locality).FindProperty("localOnly");
            var listed = Enumerable.Range(0, localOnly.arraySize)
                .Select(i => localOnly.GetArrayElementAtIndex(i).objectReferenceValue).ToList();
            foreach (var behaviour in new Behaviour[]
                     {
                         Prefab.GetComponent<PlayerLook>(), Prefab.GetComponent<ChargeLookLock>(), Prefab.GetComponent<PlayerMoveInput>(),
                         Prefab.GetComponent<PlayerSkillInput>(), Prefab.GetComponent<PlayerWeapon>(), Prefab.GetComponent<PlayerCrosshair>(),
                         Prefab.GetComponent<DevThirdPersonView>(), Prefab.GetComponent<FirstPersonAnimationDriver>(),
                         Prefab.GetComponent<ThirdPersonViewRig>(), Prefab.GetComponent<ThirdPersonZoomView>(), Prefab.GetComponent<ChargeThirdPersonView>(),
                         Prefab.GetComponent<DownedThirdPersonView>(),
                     })
            {
                Assert.That(behaviour, Is.Not.Null);
                Assert.That(listed, Does.Contain(behaviour), behaviour.GetType().Name);
            }
        }

        [Test]
        public void TwoEmbers_OnlyTheLocalOneHidesItsBodyAndUsesItsFirstPersonView()
        {
            var mine = Spawn("Mine", Vector3.zero, 0f, true);
            var other = Spawn("Other", new Vector3(0f, 0f, 3f), 180f, false);
            var camera = mine.GetComponentInChildren<Camera>(true);

            foreach (var renderer in BodyRenderers(mine))
            {
                Assert.That(renderer.gameObject.layer, Is.EqualTo(LocalBodyLayer), renderer.name);
                Assert.That(camera.cullingMask & (1 << renderer.gameObject.layer), Is.EqualTo(0), "내 몸은 내 카메라에 그리지 않는다");
            }

            foreach (var renderer in BodyRenderers(other))
            {
                Assert.That(renderer.gameObject.layer, Is.EqualTo(PlayerLocality.OtherBodyLayer), renderer.name);
                Assert.That(camera.cullingMask & (1 << renderer.gameObject.layer), Is.Not.EqualTo(0), "남의 몸은 내 카메라에 그린다");
            }

            Assert.That(mine.GetComponent<PlayerLocality>().FirstPersonView.activeSelf, Is.True);
            Assert.That(other.GetComponent<PlayerLocality>().FirstPersonView.activeSelf, Is.False, "남의 카메라·오디오 리스너·1인칭 무기는 끈다");
            Assert.That(mine.GetComponent<PlayerLook>().enabled, Is.True);
            Assert.That(mine.GetComponent<PlayerWeapon>().enabled, Is.True);
            foreach (var behaviour in new Behaviour[]
                     {
                         other.GetComponent<PlayerLook>(), other.GetComponent<ChargeLookLock>(), other.GetComponent<PlayerMoveInput>(),
                         other.GetComponent<PlayerSkillInput>(), other.GetComponent<PlayerWeapon>(), other.GetComponent<PlayerCrosshair>(),
                         other.GetComponent<DevThirdPersonView>(), other.GetComponent<FirstPersonAnimationDriver>(),
                         other.GetComponent<ThirdPersonViewRig>(), other.GetComponent<ThirdPersonZoomView>(), other.GetComponent<ChargeThirdPersonView>(),
                         other.GetComponent<DownedThirdPersonView>(),
                     })
            {
                Assert.That(behaviour.enabled, Is.False, "남의 캐릭터는 내 입력을 받지 않는다: " + behaviour.GetType().Name);
            }

            Assert.That(mine.GetComponent<UnitOverheadFeedback>().IsLocalPlayer, Is.True, "내 머리 위 표시는 띄우지 않는다");
            Assert.That(other.GetComponent<UnitOverheadFeedback>().IsLocalPlayer, Is.False, "남의 머리 위 표시는 띄운다");
        }

        [Test]
        public void LocalPlayerCanChangeAtRuntime_AndBodyLayerFollows()
        {
            var player = Spawn("Player", Vector3.zero, 0f, false);
            var locality = player.GetComponent<PlayerLocality>();
            var changes = 0;
            locality.Changed += _ => changes++;

            locality.IsLocalPlayer = true;
            Assert.That(changes, Is.EqualTo(1));
            Assert.That(BodyRenderers(player).All(r => r.gameObject.layer == LocalBodyLayer), Is.True);
            Assert.That(locality.FirstPersonView.activeSelf, Is.True);

            locality.IsLocalPlayer = true;
            Assert.That(changes, Is.EqualTo(1), "같은 값이면 알리지 않는다");

            locality.IsLocalPlayer = false;
            Assert.That(changes, Is.EqualTo(2));
            Assert.That(BodyRenderers(player).All(r => r.gameObject.layer == PlayerLocality.OtherBodyLayer), Is.True);
            Assert.That(locality.FirstPersonView.activeSelf, Is.False);

            // 몸에 나중에 붙인 렌더러도 ApplyBodyLayer로 맞춘다.
            locality.IsLocalPlayer = true;
            var attached = GameObject.CreatePrimitive(PrimitiveType.Cube);
            attached.transform.SetParent(locality.Body, false);
            locality.ApplyBodyLayer();
            Assert.That(attached.layer, Is.EqualTo(LocalBodyLayer));
        }

        [Test]
        public void SecondLocal_IsRefused_FirstStaysLocalWithItsInput()
        {
            // 한 PC의 내 캐릭터는 하나다. 둘째를 켜면 거부하고(남의 캐릭터로 남음) 첫째는 그대로다.
            var mine = Spawn("Mine", Vector3.zero, 0f, true);
            var other = Spawn("Other", new Vector3(0f, 0f, 3f), 180f, false);
            var otherLocality = other.GetComponent<PlayerLocality>();
            Assert.That(PlayerLocality.Local, Is.SameAs(mine.GetComponent<PlayerLocality>()));

            LogAssert.Expect(LogType.Error, new Regex("PlayerLocality: .*'Mine'.*'Other'"));
            otherLocality.IsLocalPlayer = true;

            Assert.That(otherLocality.IsLocalPlayer, Is.False);
            Assert.That(PlayerLocality.Local, Is.SameAs(mine.GetComponent<PlayerLocality>()));
            Assert.That(other.GetComponent<PlayerLook>().enabled, Is.False);
            Assert.That(otherLocality.FirstPersonView.activeSelf, Is.False);
            Assert.That(mine.GetComponent<PlayerLook>().enabled, Is.True);
            Assert.That(mine.GetComponent<PlayerWeapon>().enabled, Is.True);

            // 첫째를 내려놓으면 아무도 내 캐릭터가 아니고, 그다음에는 둘째가 될 수 있다.
            mine.GetComponent<PlayerLocality>().IsLocalPlayer = false;
            Assert.That(PlayerLocality.Local, Is.Null);
            otherLocality.IsLocalPlayer = true;
            Assert.That(PlayerLocality.Local, Is.SameAs(otherLocality));
        }

        [Test]
        public void SecondInstanceSerializedLocal_IsRefusedAtAwake()
        {
            // 씬에 내 캐릭터를 둘 켜 두었을 때: 늦게 깨어난 쪽은 남의 캐릭터로 돌아간다.
            var mine = Spawn("Mine", Vector3.zero, 0f, true);
            var clone = Object.Instantiate(mine);
            clone.name = "Clone";
            created.Add(clone);
            var cloneLocality = clone.GetComponent<PlayerLocality>();
            Assert.That(cloneLocality.IsLocalPlayer, Is.True, "직렬화된 값은 켜져 있다");

            LogAssert.Expect(LogType.Error, new Regex("PlayerLocality: .*'Mine'.*'Clone'"));
            typeof(PlayerLocality).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(cloneLocality, null);

            Assert.That(cloneLocality.IsLocalPlayer, Is.False);
            Assert.That(clone.GetComponent<PlayerLook>().enabled, Is.False, "입력 컴포넌트가 켜지기 전에 끈다");
            Assert.That(cloneLocality.FirstPersonView.activeSelf, Is.False);
            Assert.That(PlayerLocality.Local, Is.SameAs(mine.GetComponent<PlayerLocality>()));
        }

        [Test]
        public void DestroyedLocal_LeavesNobodyLocal()
        {
            var mine = Spawn("Mine", Vector3.zero, 0f, true);
            Object.DestroyImmediate(mine);
            Assert.That(PlayerLocality.Local, Is.Null);
            var next = Spawn("Next", Vector3.zero, 0f, true);
            Assert.That(next.GetComponent<PlayerLocality>().IsLocalPlayer, Is.True);
        }

        [Test]
        public void TwoEmbers_LocalCameraRendersTheOtherBody_NotItsOwn()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("그래픽 장치가 없어 그릴 수 없다(-nographics).");
            }

            var mine = Spawn("Mine", new Vector3(0f, 500f, 0f), 0f, true);
            var other = Spawn("Other", new Vector3(0f, 500f, 3f), 180f, false);
            var camera = mine.GetComponentInChildren<Camera>(true);

            // 정면의 남의 엠버가 보인다.
            Assert.That(CountBodyPixels(camera), Is.GreaterThan(200), "남의 엠버 몸이 내 카메라에 보인다");

            // 발밑을 내려다보면(남의 엠버는 치우고) 내 몸은 보이지 않는다.
            other.SetActive(false);
            camera.transform.localRotation = Quaternion.Euler(70f, 0f, 0f);
            Assert.That(CountBodyPixels(camera), Is.EqualTo(0), "내 몸은 내 카메라에 보이지 않는다");

            // 몸이 Default 레이어였다면(프리팹에 내 몸으로 굳히지 않았을 때의 남의 몸) 이 자리에서 보인다. 위의 0이 그리지 못해서가 아님을 확인한다.
            foreach (var renderer in BodyRenderers(mine))
            {
                renderer.gameObject.layer = PlayerLocality.OtherBodyLayer;
            }

            Assert.That(CountBodyPixels(camera), Is.GreaterThan(200), "Default 레이어의 몸은 이 자리에서 보인다");
        }

        // 3인칭 손의 소총(#236, WeaponSocket 아래): 몸과 같이 내 것만 내 카메라에서 빠지고, 남의 엠버가 든 소총은 보인다.
        private static Renderer[] RifleRenderers(GameObject player)
        {
            var socket = player.GetComponent<CharacterAnimationDriver>().Animator.GetComponentsInChildren<Transform>(true)
                .Single(t => t.name == "WeaponSocket");
            return socket.GetComponentsInChildren<Renderer>(true);
        }

        [Test]
        public void TwoEmbers_ThirdPersonRifle_OnlyTheLocalOneIsOnTheLocalBodyLayer()
        {
            var mine = Spawn("Mine", Vector3.zero, 0f, true);
            var other = Spawn("Other", new Vector3(0f, 0f, 3f), 180f, false);
            var camera = mine.GetComponentInChildren<Camera>(true);

            Assert.That(RifleRenderers(mine), Is.Not.Empty);
            foreach (var renderer in RifleRenderers(mine))
            {
                Assert.That(renderer.gameObject.layer, Is.EqualTo(LocalBodyLayer), renderer.name);
                Assert.That(camera.cullingMask & (1 << renderer.gameObject.layer), Is.EqualTo(0), "내 3인칭 소총은 내 카메라에 그리지 않는다");
            }

            Assert.That(RifleRenderers(other), Is.Not.Empty);
            foreach (var renderer in RifleRenderers(other))
            {
                Assert.That(renderer.gameObject.layer, Is.EqualTo(PlayerLocality.OtherBodyLayer), renderer.name);
                Assert.That(camera.cullingMask & (1 << renderer.gameObject.layer), Is.Not.EqualTo(0), "남의 엠버가 든 소총은 내 카메라에 그린다");
            }
        }

        [Test]
        public void TwoEmbers_LocalCameraRendersTheOthersRifle_NotItsOwn()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("그래픽 장치가 없어 그릴 수 없다(-nographics).");
            }

            var mine = Spawn("Mine", new Vector3(0f, 500f, 0f), 0f, true);
            var other = Spawn("Other", new Vector3(0f, 500f, 3f), 180f, false);
            var camera = mine.GetComponentInChildren<Camera>(true);

            // 소총만 남기고 두 몸(스킨)은 끈다. 카메라는 그 소총 쪽을 본다.
            foreach (var renderer in BodyRenderers(mine).Concat(BodyRenderers(other)).OfType<SkinnedMeshRenderer>())
            {
                renderer.enabled = false;
            }

            camera.transform.LookAt(Bounds(RifleRenderers(other)).center);
            Assert.That(CountBodyPixels(camera), Is.GreaterThan(20), "남의 엠버가 든 소총이 내 카메라에 보인다");

            other.SetActive(false);
            camera.transform.LookAt(Bounds(RifleRenderers(mine)).center);
            Assert.That(CountBodyPixels(camera), Is.EqualTo(0), "내 손의 3인칭 소총은 내 카메라에 보이지 않는다");

            // Default 레이어였다면(프리팹에 굳은 레이어로 두었을 때의 남의 소총) 이 자리에서 보인다. 위의 0이 그리지 못해서가 아님을 확인한다.
            foreach (var renderer in RifleRenderers(mine))
            {
                renderer.gameObject.layer = PlayerLocality.OtherBodyLayer;
            }

            Assert.That(CountBodyPixels(camera), Is.GreaterThan(20), "Default 레이어의 소총은 이 자리에서 보인다");
        }

        [Test]
        public void TwoEmbers_FirstPersonArms_OnlyTheLocalOnesAreShownAndDriven()
        {
            // 1인칭 팔·무기(#245)는 1인칭 보기 아래에 있어 내 캐릭터에서만 켜지고, 그 애니메이터를 움직이는 드라이버도 내 캐릭터에서만 돈다.
            var mine = Spawn("Mine", Vector3.zero, 0f, true);
            var other = Spawn("Other", new Vector3(0f, 0f, 3f), 180f, false);

            foreach (var player in new[] { mine, other })
            {
                var driver = player.GetComponent<FirstPersonAnimationDriver>();
                var view = player.GetComponent<PlayerLocality>().FirstPersonView.transform;
                Assert.That(driver.Animator, Is.Not.Null);
                Assert.That(driver.Animator.transform.IsChildOf(view), Is.True, "1인칭 팔은 1인칭 보기 아래에 있다");
                Assert.That(driver.Animator.GetComponentsInChildren<Renderer>(true), Is.Not.Empty);
            }

            var mineDriver = mine.GetComponent<FirstPersonAnimationDriver>();
            Assert.That(mineDriver.enabled, Is.True);
            Assert.That(mineDriver.Animator.gameObject.activeInHierarchy, Is.True);
            Assert.That(mineDriver.Animator.GetComponentsInChildren<Renderer>().Length, Is.GreaterThan(0), "내 1인칭 팔은 보인다");

            var otherDriver = other.GetComponent<FirstPersonAnimationDriver>();
            Assert.That(otherDriver.enabled, Is.False, "남의 1인칭 팔은 움직이지 않는다");
            Assert.That(otherDriver.Animator.gameObject.activeInHierarchy, Is.False, "남의 1인칭 팔·무기는 그리지 않는다(남에게는 3인칭 몸과 손의 소총이 보인다)");

            // 내 캐릭터를 내려놓고 남의 캐릭터를 내 캐릭터로 하면(한 PC의 내 캐릭터는 하나다) 팔도 그쪽으로 넘어간다.
            mine.GetComponent<PlayerLocality>().IsLocalPlayer = false;
            other.GetComponent<PlayerLocality>().IsLocalPlayer = true;
            Assert.That(otherDriver.enabled, Is.True);
            Assert.That(otherDriver.Animator.gameObject.activeInHierarchy, Is.True);
            Assert.That(mineDriver.enabled, Is.False);
            Assert.That(mineDriver.Animator.gameObject.activeInHierarchy, Is.False);
        }

        // 돌진 표시처럼 플레이어 아래에 붙어 내 줌아웃 동안 내 화면에서 가리는 표시(OwnZoomVisibility, #246).
        private GameObject AttachMarkedEffect(GameObject player)
        {
            var effect = GameObject.CreatePrimitive(PrimitiveType.Cube);
            effect.name = "MarkedEffect";
            effect.transform.SetParent(player.transform, false);
            effect.transform.localPosition = new Vector3(0f, 1f, 0.5f);
            effect.AddComponent<OwnZoomVisibility>().showWhenBodyVisible = false;
            return effect;
        }

        [Test]
        public void TwoEmbers_MyZoomFadesOnlyMyBodyAndHidesOnlyMyMarkedEffect()
        {
            // 돌진 줌아웃(#246)은 내 화면, 내 몸, 내게 붙은 표시만 바꾼다. 남의 엠버의 몸·소총·표시는 그동안에도 그대로다.
            var mine = Spawn("Mine", new Vector3(0f, 500f, 0f), 0f, true);
            var other = Spawn("Other", new Vector3(0f, 500f, 3f), 180f, false);
            var myEffect = AttachMarkedEffect(mine).GetComponent<Renderer>();
            var otherEffect = AttachMarkedEffect(other).GetComponent<Renderer>();
            var zoom = mine.GetComponent<ThirdPersonZoomView>();
            var rig = mine.GetComponent<ThirdPersonViewRig>();
            Assert.That(zoom.enabled && rig.enabled, Is.True);
            Assert.That(other.GetComponent<ThirdPersonZoomView>().enabled, Is.False);

            var otherRenderers = BodyRenderers(other);
            var otherMaterials = otherRenderers.Select(r => r.sharedMaterials).ToArray();
            var myBody = BodyRenderers(mine);
            var myMaterials = myBody.Select(r => r.sharedMaterials).ToArray();
            var settings = ThirdPersonZoomSettings.Default;
            const float dt = 1f / 60f;
            var sawMyBodyDithered = false;
            try
            {
                for (var frame = 0; frame < 30; frame++)
                {
                    zoom.Request(settings);
                    zoom.Step(dt);
                    rig.Apply();
                    Assert.That(rig.IsThirdPerson, Is.True);

                    for (var i = 0; i < otherRenderers.Length; i++)
                    {
                        Assert.That(otherRenderers[i].sharedMaterials, Is.EqualTo(otherMaterials[i]), "남의 몸 재질은 바꾸지 않는다: " + otherRenderers[i].name);
                        Assert.That(otherRenderers[i].forceRenderingOff, Is.False, "남의 몸은 숨기지 않는다: " + otherRenderers[i].name);
                        Assert.That(otherRenderers[i].gameObject.layer, Is.EqualTo(PlayerLocality.OtherBodyLayer));
                    }

                    Assert.That(otherEffect.forceRenderingOff, Is.False, "남의 엠버에 붙은 표시는 내 줌아웃과 상관없이 보인다");
                    Assert.That(myEffect.forceRenderingOff, Is.True, "내게 붙은 표시는 내 줌아웃 동안 내 화면에서 가린다");
                    sawMyBodyDithered |= myBody.Any(r => !r.forceRenderingOff && r.sharedMaterials.Any(m => m != null && m.shader.name == "Hidden/Game/LitDitherFade"));
                }

                Assert.That(sawMyBodyDithered, Is.True, "내 몸은 화면 점으로 나타난다");
                Assert.That(zoom.BodyFadeValue, Is.EqualTo(1f), "끝 자리에서는 내 몸이 다 보인다");
            }
            finally
            {
                // 1인칭으로 돌려 놓는다(3인칭 카메라와 디더 재질 정리).
                for (var frame = 0; frame < 60 && zoom.Progress > 0f; frame++)
                {
                    zoom.Step(dt);
                    rig.Apply();
                }

                if (rig.ViewCamera != null)
                {
                    Object.DestroyImmediate(rig.ViewCamera.gameObject);
                }
            }

            Assert.That(rig.IsThirdPerson, Is.False);
            Assert.That(myEffect.forceRenderingOff, Is.False);
            for (var i = 0; i < myBody.Length; i++)
            {
                Assert.That(myBody[i].sharedMaterials, Is.EqualTo(myMaterials[i]), "1인칭으로 돌아오면 내 몸 재질을 되돌린다");
            }
        }

        private static Bounds Bounds(Renderer[] renderers)
        {
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers)
            {
                bounds.Encapsulate(renderer.bounds);
            }

            return bounds;
        }

        // 카메라를 배경색(자홍) 위에 그려 배경이 아닌 픽셀 수를 센다. 이 높이(500m)에는 두 엠버 말고 그릴 것이 없다.
        // 1인칭 무기(카메라 아래)는 몸이 아니므로 그리는 동안 끈다.
        private static int CountBodyPixels(Camera camera)
        {
            const int size = 128;
            var background = new Color(1f, 0f, 1f, 1f);
            var target = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32);
            var oldFlags = camera.clearFlags;
            var oldBackground = camera.backgroundColor;
            var oldActive = RenderTexture.active;
            var readback = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var firstPerson = camera.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
            try
            {
                foreach (var renderer in firstPerson)
                {
                    renderer.enabled = false;
                }

                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = background;
                var request = new RenderPipeline.StandardRequest { destination = target };
                if (RenderPipeline.SupportsRenderRequest(camera, request))
                {
                    RenderPipeline.SubmitRenderRequest(camera, request);
                }
                else
                {
                    var oldTarget = camera.targetTexture;
                    camera.targetTexture = target;
                    camera.Render();
                    camera.targetTexture = oldTarget;
                }

                RenderTexture.active = target;
                readback.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                readback.Apply();
                var count = 0;
                foreach (var pixel in readback.GetPixels32())
                {
                    if (Mathf.Abs(pixel.r - 255) + pixel.g + Mathf.Abs(pixel.b - 255) > 24)
                    {
                        count++;
                    }
                }

                return count;
            }
            finally
            {
                foreach (var renderer in firstPerson)
                {
                    renderer.enabled = true;
                }

                RenderTexture.active = oldActive;
                camera.clearFlags = oldFlags;
                camera.backgroundColor = oldBackground;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(readback);
            }
        }
    }
}
