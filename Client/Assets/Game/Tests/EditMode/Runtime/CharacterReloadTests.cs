using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Game.Core;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Game.Runtime.Tests
{
    // 3인칭 몸의 재장전과 버린 탄창(#263): 상태 계산, 드라이버(내 캐릭터·상한·그래픽 없는 실행), 탄창이 사라지기, 프리팹과 컨트롤러 연결.
    public class CharacterReloadTests
    {
        private const float Dt = 1f / 60f;
        private const string AnimationsPath = "Assets/Game/Art/Characters/Ember/Animations/";
        private readonly List<GameObject> created = new List<GameObject>();
        private System.Func<bool> savedHasGraphics;

        private static CharacterAnimationSettings Settings => CharacterAnimationSettings.Default;

        [SetUp]
        public void SetUp()
        {
            savedHasGraphics = CharacterAnimationDriver.HasGraphics;
        }

        [TearDown]
        public void TearDown()
        {
            CharacterAnimationDriver.HasGraphics = savedHasGraphics;
            foreach (var magazine in Object.FindObjectsByType<DroppedMagazine>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Object.DestroyImmediate(magazine.gameObject);
            }

            foreach (var gameObject in created)
            {
                if (gameObject != null)
                {
                    Object.DestroyImmediate(gameObject);
                }
            }

            created.Clear();
        }

        private static CharacterAnimationInput Reload(bool reloading, float progress, bool charging = false, bool sourceChanged = false)
        {
            return new CharacterAnimationInput
            {
                Forward = Vector3.forward,
                Reloading = reloading,
                ReloadProgress = progress,
                Charging = charging,
                ShotSourceChanged = sourceChanged,
            };
        }

        // 진행 값을 from에서 to까지 steps번에 나눠 Step하고, 탄창을 버린 Step 수를 센다.
        private static int Sweep(CharacterAnimationState state, float from, float to, int steps)
        {
            var drops = 0;
            for (var i = 0; i <= steps; i++)
            {
                state.Step(Dt, Reload(true, Mathf.Lerp(from, to, i / (float)steps)));
                drops += state.MagazineDropped ? 1 : 0;
            }

            return drops;
        }

        [Test]
        public void State_DropsTheMagazineOnce_WhenProgressPassesTheReleasePoint()
        {
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Reload(false, 0f));

            Assert.That(Sweep(state, 0f, Settings.magazineReleaseProgress - 0.01f, 10), Is.EqualTo(0));
            Assert.That(state.MagazineHidden, Is.False, "버리기 전에는 무기에 탄창이 있다");
            Assert.That(Sweep(state, Settings.magazineReleaseProgress, 1f, 60), Is.EqualTo(1));
            Assert.That(state.TotalMagazineDrops, Is.EqualTo(1));

            // 끝나고 다시 재장전하면 다시 한 번 버린다.
            state.Step(Dt, Reload(false, 0f));
            Assert.That(Sweep(state, 0f, 1f, 60), Is.EqualTo(1));
            Assert.That(state.TotalMagazineDrops, Is.EqualTo(2));
        }

        [Test]
        public void State_ALargeStepOverTheReleasePoint_StillDrops()
        {
            // 재장전 배율이 크거나 프레임이 길어 한 Step에 버리는 지점을 건너도 버린다. 앞 Step이 재장전이 아니면 0에서 넘은 것으로 본다.
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Reload(false, 0f));
            state.Step(Dt, Reload(true, 0.6f));
            Assert.That(state.MagazineDropped, Is.True);
            state.Step(Dt, Reload(true, 0.7f));
            Assert.That(state.MagazineDropped, Is.False, "한 Step만 켜진다");
        }

        [Test]
        public void State_ReloadCutBeforeTheReleasePoint_DoesNotDrop()
        {
            var state = new CharacterAnimationState(Settings);
            Sweep(state, 0f, Settings.magazineReleaseProgress * 0.5f, 5);
            // 쓰러짐·부활·새 판: 재장전이 끊긴다.
            state.Step(Dt, Reload(false, 0f));
            state.Step(Dt, Reload(false, 0f));
            Assert.That(state.TotalMagazineDrops, Is.EqualTo(0));
            Assert.That(state.MagazineHidden, Is.False);
        }

        [Test]
        public void State_ReloadCutWhileTheMagazineIsOut_ShowsItAgain()
        {
            var state = new CharacterAnimationState(Settings);
            Sweep(state, 0f, 0.3f, 20);
            Assert.That(state.MagazineHidden, Is.True);
            state.Step(Dt, Reload(false, 0f));
            Assert.That(state.MagazineHidden, Is.False, "끊기면 무기에 탄창을 다시 보인다");
        }

        [Test]
        public void State_NewWeaponView_OnlyTakesABaseline()
        {
            // 새 판이나 다시 연결로 무기 뷰가 바뀐 Step은 이미 진행된 재장전을 버린 것으로 세지 않는다.
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Reload(true, 0.5f, sourceChanged: true));
            Assert.That(state.MagazineDropped, Is.False);
            state.Step(Dt, Reload(true, 0.55f));
            Assert.That(state.TotalMagazineDrops, Is.EqualTo(0));
        }

        [Test]
        public void State_ProgressGoingBack_IsARestart()
        {
            // 같은 무기 뷰에서 진행이 줄면(끝나자마자 다시 시작) 0에서 새로 넘은 것으로 본다.
            var state = new CharacterAnimationState(Settings);
            Sweep(state, 0f, 0.9f, 30);
            Assert.That(state.TotalMagazineDrops, Is.EqualTo(1));
            state.Step(Dt, Reload(true, 0.05f));
            state.Step(Dt, Reload(true, 0.3f));
            Assert.That(state.TotalMagazineDrops, Is.EqualTo(2));
        }

        [Test]
        public void State_HiddenWindow_IsBetweenReleaseAndReseat()
        {
            var state = new CharacterAnimationState(Settings);
            var release = Settings.magazineReleaseProgress;
            var reseat = Settings.magazineReseatProgress;
            Assert.That(release, Is.LessThan(reseat));
            state.Step(Dt, Reload(true, release - 0.001f));
            Assert.That(state.MagazineHidden, Is.False);
            state.Step(Dt, Reload(true, release));
            Assert.That(state.MagazineHidden, Is.True);
            state.Step(Dt, Reload(true, reseat - 0.001f));
            Assert.That(state.MagazineHidden, Is.True);
            state.Step(Dt, Reload(true, reseat));
            Assert.That(state.MagazineHidden, Is.False, "새 탄창을 끼우면 다시 보인다");
        }

        [Test]
        public void State_ReloadTimeFollowsProgress_AndHoldsItsLastValueWhileBlendingOut()
        {
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Reload(true, 0.4f));
            Assert.That(state.ReloadTime, Is.EqualTo(0.4f).Within(1e-6f));
            state.Step(Dt, Reload(true, 0.97f));
            state.Step(Dt, Reload(false, 0f));
            Assert.That(state.ReloadTime, Is.EqualTo(0.97f).Within(1e-6f), "빠지는 동안 동작이 처음으로 튀지 않는다");
        }

        [Test]
        public void State_WeightBlendsInAndOut_AndChargingTakesItOut()
        {
            var state = new CharacterAnimationState(Settings);
            for (var t = 0f; t < Settings.reloadBlendInTime + 0.05f; t += Dt)
            {
                state.Step(Dt, Reload(true, 0.2f));
            }

            Assert.That(state.ReloadWeight, Is.EqualTo(1f));

            // 돌진 중에는 돌진 동작이 몸 전체를 쓴다.
            for (var t = 0f; t < Settings.chargeFireBlendOutTime + 0.05f; t += Dt)
            {
                state.Step(Dt, Reload(true, 0.3f, charging: true));
            }

            Assert.That(state.ReloadWeight, Is.EqualTo(0f));

            for (var t = 0f; t < Settings.reloadBlendInTime + 0.05f; t += Dt)
            {
                state.Step(Dt, Reload(true, 0.5f));
            }

            Assert.That(state.ReloadWeight, Is.EqualTo(1f));
            state.Step(Dt, Reload(false, 0f));
            Assert.That(state.ReloadWeight, Is.GreaterThan(0f).And.LessThan(1f), "끝나면 바로 끊지 않고 빠진다");
            for (var t = 0f; t < Settings.reloadBlendOutTime + 0.05f; t += Dt)
            {
                state.Step(Dt, Reload(false, 0f));
            }

            Assert.That(state.ReloadWeight, Is.EqualTo(0f), "끝나면 무게가 남지 않는다");
        }

        [Test]
        public void State_Reset_ClearsReloadAndMagazine()
        {
            var state = new CharacterAnimationState(Settings);
            Sweep(state, 0f, 0.3f, 20);
            state.Reset();
            Assert.That(state.ReloadWeight, Is.EqualTo(0f));
            Assert.That(state.ReloadTime, Is.EqualTo(0f));
            Assert.That(state.MagazineHidden, Is.False);
            Assert.That(state.MagazineDropped, Is.False);
            Assert.That(state.TotalMagazineDrops, Is.EqualTo(0));
        }

        private static void CallPrivate(object target, string method)
        {
            target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);
        }

        private static void SetPrivate(object target, string field, object value)
        {
            target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }

        private DroppedMagazine NewMagazinePrefab()
        {
            var gameObject = new GameObject("MagazinePrefab");
            created.Add(gameObject);
            gameObject.AddComponent<BoxCollider>();
            gameObject.AddComponent<Rigidbody>();
            return gameObject.AddComponent<DroppedMagazine>();
        }

        // 무기 뷰(PlayerWeapon)와 손에 든 탄창 렌더러가 있는 몸. 재장전할 수 있게 한 발 쏜 상태다.
        private CharacterAnimationDriver NewBody(out Attack attack, out Renderer magazine, int maxDropped = 4)
        {
            var gameObject = new GameObject("Player");
            created.Add(gameObject);
            var weapon = gameObject.AddComponent<PlayerWeapon>();
            var link = gameObject.GetComponent<UnitLink>();
            gameObject.AddComponent<PlayerLocality>();
            var magazineObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(magazineObject.GetComponent<Collider>());
            magazineObject.transform.SetParent(gameObject.transform, false);
            magazineObject.transform.localPosition = new Vector3(0.2f, 1.1f, 0.5f);
            magazine = magazineObject.GetComponent<Renderer>();

            var driver = gameObject.AddComponent<CharacterAnimationDriver>();
            SetPrivate(driver, "weaponMagazine", magazine);
            SetPrivate(driver, "droppedMagazine", NewMagazinePrefab());
            SetPrivate(driver, "maxDroppedMagazines", maxDropped);
            CallPrivate(driver, "Awake");
            CallPrivate(driver, "OnEnable");

            var registry = new UnitRegistry();
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Player, System.Numerics.Vector3.Zero);
            link.Bind(unit);
            attack = new Attack(unit, new AttackDefinition(10, 0.1f, 60f, 30, 2f));
            weapon.SetAttack(attack);
            Assert.That(attack.TryFire(), Is.True);
            driver.Tick(Dt);
            return driver;
        }

        // 재장전을 끝까지(또는 seconds만큼) 진행한다. 무기 뷰와 몸을 같은 프레임에 진행한다.
        private static void RunReload(CharacterAnimationDriver driver, Attack attack, float seconds)
        {
            for (var t = 0f; t < seconds; t += Dt)
            {
                attack.Tick(Dt);
                driver.Tick(Dt);
            }
        }

        private static int MagazinesInScene => Object.FindObjectsByType<DroppedMagazine>(FindObjectsSortMode.None)
            .Count(m => m.name.Contains("(Clone)"));

        [Test]
        public void Driver_OthersBody_DropsAMagazineAtTheWeaponMagazine_AndHidesTheWeaponMagazine()
        {
            CharacterAnimationDriver.HasGraphics = () => true;
            var driver = NewBody(out var attack, out var magazine);
            Assert.That(attack.StartReload(), Is.True);

            var hiddenSeen = false;
            DroppedMagazine spawned = null;
            for (var t = 0f; t < 2.2f; t += Dt)
            {
                attack.Tick(Dt);
                driver.Tick(Dt);
                hiddenSeen |= !magazine.enabled;
                if (spawned == null && driver.DroppedMagazineCount > 0)
                {
                    spawned = Object.FindObjectsByType<DroppedMagazine>(FindObjectsSortMode.None).Single(m => m.name.Contains("(Clone)"));
                    Assert.That(attack.ReloadProgress, Is.GreaterThanOrEqualTo(Settings.magazineReleaseProgress));
                    Assert.That(attack.ReloadProgress, Is.LessThan(Settings.magazineReleaseProgress + 0.05f));
                    Assert.That(Vector3.Distance(spawned.transform.position, magazine.transform.position), Is.LessThan(1e-4f));
                }
            }

            Assert.That(attack.IsReloading, Is.False);
            Assert.That(spawned, Is.Not.Null);
            Assert.That(driver.DroppedMagazineCount, Is.EqualTo(1));
            Assert.That(hiddenSeen, Is.True, "버린 동안 무기의 탄창을 숨긴다");
            Assert.That(magazine.enabled, Is.True, "끝나면 다시 보인다");
        }

        [Test]
        public void Driver_LocalPlayer_DoesNotDropMagazines()
        {
            // 내 화면은 1인칭 재장전이고 내 3인칭 몸은 내 카메라에 보이지 않는다.
            CharacterAnimationDriver.HasGraphics = () => true;
            var driver = NewBody(out var attack, out _);
            SetPrivate(driver.GetComponent<PlayerLocality>(), "isLocalPlayer", true);
            Assert.That(attack.StartReload(), Is.True);
            RunReload(driver, attack, 2.2f);
            Assert.That(driver.State.TotalMagazineDrops, Is.EqualTo(1), "상태는 버린 순간을 센다");
            Assert.That(driver.DroppedMagazineCount, Is.EqualTo(0));
            Assert.That(MagazinesInScene, Is.EqualTo(0));
        }

        [Test]
        public void Driver_WithoutGraphics_DoesNotDropMagazines()
        {
            // Dedicated Server처럼 그리지 않는 실행에서는 띄우지 않는다.
            CharacterAnimationDriver.HasGraphics = () => false;
            var driver = NewBody(out var attack, out _);
            Assert.That(attack.StartReload(), Is.True);
            RunReload(driver, attack, 2.2f);
            Assert.That(driver.DroppedMagazineCount, Is.EqualTo(0));
            Assert.That(MagazinesInScene, Is.EqualTo(0));
        }

        [Test]
        public void Driver_KeepsAtMostMaxDroppedMagazines_RemovingTheOldest()
        {
            CharacterAnimationDriver.HasGraphics = () => true;
            var driver = NewBody(out var attack, out _, maxDropped: 2);
            var first = new List<DroppedMagazine>();
            for (var i = 0; i < 3; i++)
            {
                attack.TryFire();
                Assert.That(attack.StartReload(), Is.True);
                RunReload(driver, attack, 2.2f);
                first.AddRange(Object.FindObjectsByType<DroppedMagazine>(FindObjectsSortMode.None).Where(m => m.name.Contains("(Clone)") && !first.Contains(m)));
            }

            Assert.That(first, Has.Count.EqualTo(3));
            Assert.That(driver.DroppedMagazineCount, Is.EqualTo(2));
            Assert.That(MagazinesInScene, Is.EqualTo(2));
            Assert.That(first[0] == null, Is.True, "가장 오래된 것부터 지운다");
        }

        [Test]
        public void Driver_Disable_ShowsTheWeaponMagazineAgain()
        {
            CharacterAnimationDriver.HasGraphics = () => false;
            var driver = NewBody(out var attack, out var magazine);
            Assert.That(attack.StartReload(), Is.True);
            RunReload(driver, attack, 0.6f);
            Assert.That(magazine.enabled, Is.False);
            CallPrivate(driver, "OnDisable");
            Assert.That(magazine.enabled, Is.True);
        }

        [Test]
        public void DroppedMagazine_HoldsThenShrinksAndDestroysItself()
        {
            var magazine = NewMagazinePrefab();
            magazine.transform.localScale = Vector3.one * 2f;
            Assert.That(magazine.HoldTime, Is.GreaterThan(0f));
            Assert.That(magazine.ShrinkTime, Is.GreaterThan(0f));

            Assert.That(magazine.Advance(magazine.HoldTime - 0.01f), Is.False);
            Assert.That(magazine.transform.localScale, Is.EqualTo(Vector3.one * 2f));
            Assert.That(magazine.Advance(0.01f + magazine.ShrinkTime * 0.5f), Is.False);
            Assert.That(magazine.transform.localScale.x, Is.EqualTo(2f * 0.75f).Within(1e-3f), "1 - t²로 줄어든다");
            Assert.That(magazine.Advance(magazine.ShrinkTime), Is.True);
            Assert.That(magazine == null, Is.True, "다 줄어들면 스스로 파괴된다");
        }

        [Test]
        public void Prefab_DroppedMagazine_IsIgnoreRaycastWithRigidbodyAndCollider()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Feedback/FB_DroppedMagazine.prefab");
            Assert.That(prefab, Is.Not.Null);
            // 사격·돌진·접지 판정(Physics.DefaultRaycastLayers)에 걸리지 않는다.
            foreach (var t in prefab.GetComponentsInChildren<Transform>(true))
            {
                Assert.That(t.gameObject.layer, Is.EqualTo(LayerMask.NameToLayer("Ignore Raycast")), t.name);
            }

            Assert.That(Physics.DefaultRaycastLayers & (1 << prefab.layer), Is.EqualTo(0));
            var body = prefab.GetComponent<Rigidbody>();
            Assert.That(body, Is.Not.Null);
            Assert.That(body.isKinematic, Is.False);
            Assert.That(body.useGravity, Is.True);
            var collider = prefab.GetComponent<Collider>();
            Assert.That(collider, Is.Not.Null);
            Assert.That(collider.isTrigger, Is.False);
            Assert.That(prefab.GetComponent<DroppedMagazine>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<MeshFilter>().sharedMesh, Is.Not.Null);
            Assert.That(prefab.GetComponent<MeshRenderer>().sharedMaterial, Is.Not.Null);
        }

        [Test]
        public void Prefab_EmberBody_IsWiredForReload()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/EmberPlayer.prefab");
            var driver = prefab.GetComponent<CharacterAnimationDriver>();
            Assert.That(driver.DroppedMagazinePrefab, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(driver.DroppedMagazinePrefab), Is.EqualTo("Assets/Game/Prefabs/Feedback/FB_DroppedMagazine.prefab"));

            // 손에 든 3인칭 무기의 탄창 부품을 숨긴다.
            var magazine = driver.WeaponMagazine;
            Assert.That(magazine, Is.Not.Null);
            Assert.That(magazine.name, Is.EqualTo("Magazine"));
            var socket = driver.Animator.GetComponentsInChildren<Transform>(true).Single(t => t.name == "WeaponSocket");
            Assert.That(magazine.transform.IsChildOf(socket), Is.True);

            // 층 순서: 쏘기 위, 호령 아래. 상체 마스크, 기본 무게 0, Reload 상태는 ReloadTime으로 위치를 정한다.
            var controller = (AnimatorController)driver.Animator.runtimeAnimatorController;
            var names = controller.layers.Select(l => l.name).ToList();
            var reload = names.IndexOf(driver.ReloadLayer);
            Assert.That(reload, Is.GreaterThan(names.IndexOf(driver.FireLayer)));
            Assert.That(reload, Is.LessThan(names.IndexOf(driver.GestureLayer)));
            var layer = controller.layers[reload];
            Assert.That(layer.defaultWeight, Is.EqualTo(0f));
            Assert.That(layer.blendingMode, Is.EqualTo(AnimatorLayerBlendingMode.Override));
            Assert.That(layer.avatarMask, Is.SameAs(controller.layers[names.IndexOf(driver.FireLayer)].avatarMask));
            Assert.That(controller.parameters.Any(p => p.name == "ReloadTime" && p.type == AnimatorControllerParameterType.Float), Is.True);
            var state = layer.stateMachine.defaultState;
            Assert.That(state.name, Is.EqualTo("Reload"));
            Assert.That(state.timeParameterActive, Is.True);
            Assert.That(state.timeParameter, Is.EqualTo("ReloadTime"));
            var clip = (AnimationClip)state.motion;
            Assert.That(clip.name, Is.EqualTo("Ember_Reload"));
            Assert.That(AssetDatabase.GetAssetPath(clip), Is.EqualTo(AnimationsPath + "Ember_Reload.fbx"));
            Assert.That(clip.length, Is.EqualTo(2.1f).Within(0.01f), "2-65프레임 @30fps");
            Assert.That(clip.isLooping, Is.False);
        }
    }
}
