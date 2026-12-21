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
        public void State_FirstPersonDrop_HasItsOwnPointAfterTheBodyDrop_OncePerReload()
        {
            var state = new CharacterAnimationState(Settings);
            Assert.That(Settings.firstPersonMagazineReleaseProgress, Is.GreaterThan(Settings.magazineReleaseProgress));
            var body = 0;
            var firstPerson = 0;
            var firstPersonAt = -1f;
            for (var i = 0; i <= 120; i++)
            {
                var p = i / 120f;
                state.Step(Dt, Reload(true, p));
                body += state.MagazineDropped ? 1 : 0;
                if (state.FirstPersonMagazineDropped)
                {
                    firstPerson++;
                    firstPersonAt = p;
                }
            }

            Assert.That(body, Is.EqualTo(1));
            Assert.That(firstPerson, Is.EqualTo(1));
            Assert.That(firstPersonAt, Is.GreaterThanOrEqualTo(Settings.firstPersonMagazineReleaseProgress));

            // 그 전에 끊기면 1인칭 탄창은 떨어뜨리지 않는다(전신 동작은 이미 버렸어도).
            state.Step(Dt, Reload(false, 0f));
            Sweep(state, 0f, Settings.firstPersonMagazineReleaseProgress - 0.01f, 20);
            state.Step(Dt, Reload(false, 0f));
            state.Step(Dt, Reload(false, 0f));
            Assert.That(state.FirstPersonMagazineDropped, Is.False);
        }

        [Test]
        public void State_FirstPersonDrop_IsCountedOnlyOnTheCrossingStep()
        {
            var state = new CharacterAnimationState(Settings);
            var p = Settings.firstPersonMagazineReleaseProgress;
            state.Step(Dt, Reload(true, p - 0.01f));
            Assert.That(state.FirstPersonMagazineDropped, Is.False);
            state.Step(Dt, Reload(true, p));
            Assert.That(state.FirstPersonMagazineDropped, Is.True);
            state.Step(Dt, Reload(true, p + 0.01f));
            Assert.That(state.FirstPersonMagazineDropped, Is.False);
            state.Step(Dt, Reload(true, 0.9f, sourceChanged: true));
            Assert.That(state.FirstPersonMagazineDropped, Is.False, "무기 뷰가 바뀐 Step은 기준만 잡는다");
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
            gameObject.AddComponent<MeshFilter>();
            gameObject.AddComponent<MeshRenderer>();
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

        // 내 캐릭터로 만들고 1인칭 무기의 탄창(3인칭 몸의 탄창과 다른 자리·크기·모양)을 붙인다.
        private Renderer MakeLocalWithFirstPersonMagazine(CharacterAnimationDriver driver)
        {
            SetPrivate(driver.GetComponent<PlayerLocality>(), "isLocalPlayer", true);
            var firstPerson = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(firstPerson.GetComponent<Collider>());
            firstPerson.transform.SetParent(driver.transform, false);
            firstPerson.transform.localPosition = new Vector3(0.1f, 1.5f, 0.4f);
            firstPerson.transform.localRotation = Quaternion.Euler(10f, 20f, 30f);
            firstPerson.transform.localScale = Vector3.one * 0.1f;
            var renderer = firstPerson.GetComponent<Renderer>();
            SetPrivate(driver, "firstPersonMagazine", renderer);
            return renderer;
        }

        private static List<DroppedMagazine> Spawned => Object.FindObjectsByType<DroppedMagazine>(FindObjectsSortMode.None)
            .Where(m => m.name.Contains("(Clone)")).ToList();

        [Test]
        public void Driver_LocalPlayer_DropsOneMagazineFromTheFirstPersonMagazine_WithoutHidingIt()
        {
            // 내 화면은 1인칭 재장전이다. 전신 동작의 버리는 순간에 1인칭 무기의 탄창 자리에서 하나 떨어지고, 3인칭 몸에서는 떨어지지 않는다.
            CharacterAnimationDriver.HasGraphics = () => true;
            var driver = NewBody(out var attack, out _);
            var firstPerson = MakeLocalWithFirstPersonMagazine(driver);
            Assert.That(attack.StartReload(), Is.True);
            var hiddenSeen = false;
            DroppedMagazine spawned = null;
            for (var t = 0f; t < 2.2f; t += Dt)
            {
                attack.Tick(Dt);
                driver.Tick(Dt);
                hiddenSeen |= !firstPerson.enabled;
                if (spawned == null && Spawned.Count > 0)
                {
                    spawned = Spawned[0];
                    // 전신 동작의 버리는 순간(8/63)이 아니라 1인칭 왼손이 화면 밖에 있는 순간에 떨어진다.
                    Assert.That(attack.ReloadProgress, Is.GreaterThanOrEqualTo(Settings.firstPersonMagazineReleaseProgress));
                    Assert.That(attack.ReloadProgress, Is.LessThan(Settings.firstPersonMagazineReleaseProgress + 0.05f));
                    Assert.That(Vector3.Distance(spawned.transform.position, firstPerson.transform.position), Is.LessThan(1e-4f));
                    Assert.That(Quaternion.Angle(spawned.transform.rotation, firstPerson.transform.rotation), Is.LessThan(0.01f));
                    Assert.That(spawned.transform.localScale.x, Is.EqualTo(0.1f).Within(1e-4f));
                    Assert.That(spawned.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(firstPerson.GetComponent<MeshFilter>().sharedMesh));
                    Assert.That(spawned.GetComponent<MeshRenderer>().sharedMaterial, Is.SameAs(firstPerson.sharedMaterial));
                    var box = spawned.GetComponent<BoxCollider>();
                    Assert.That(box.size, Is.EqualTo(firstPerson.GetComponent<MeshFilter>().sharedMesh.bounds.size));
                }
            }

            Assert.That(spawned, Is.Not.Null);
            Assert.That(Spawned, Has.Count.EqualTo(1), "재장전마다 하나");
            Assert.That(driver.DroppedMagazineCount, Is.EqualTo(1));
            Assert.That(hiddenSeen, Is.False, "1인칭 무기의 탄창은 숨기지 않는다");
        }

        [Test]
        public void Driver_LocalPlayerWithFirstPersonWeaponHidden_DropsFromTheThirdPersonBody()
        {
            // 개발용 3인칭 보기는 1인칭 렌더러를 끈다. 화면에 보이는 3인칭 몸의 탄창 자리에서 떨어진다.
            CharacterAnimationDriver.HasGraphics = () => true;
            var driver = NewBody(out var attack, out var magazine);
            MakeLocalWithFirstPersonMagazine(driver).enabled = false;
            Assert.That(attack.StartReload(), Is.True);
            var start = Vector3.zero;
            for (var t = 0f; t < 2.2f && Spawned.Count == 0; t += Dt)
            {
                attack.Tick(Dt);
                driver.Tick(Dt);
                start = magazine.transform.position;
            }

            Assert.That(Spawned, Has.Count.EqualTo(1));
            Assert.That(Vector3.Distance(Spawned[0].transform.position, start), Is.LessThan(1e-4f));
        }

        private static Unit UnitOf(CharacterAnimationDriver driver) => driver.GetComponent<UnitLink>().Unit;

        private static void DownUnit(CharacterAnimationDriver driver)
        {
            var unit = UnitOf(driver);
            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.TerrainDevice));
            Assert.That(unit.State, Is.EqualTo(UnitLifeState.Downed));
        }

        // 재장전 진행이 progress에 닿을 때까지 무기 뷰와 몸을 진행한다.
        private static void RunReloadTo(CharacterAnimationDriver driver, Attack attack, float progress)
        {
            for (var i = 0; i < 1000 && attack.IsReloading && attack.ReloadProgress < progress; i++)
            {
                attack.Tick(Dt);
                driver.Tick(Dt);
            }
        }

        [Test]
        public void Driver_DownedBeforeTheMagazineDrops_DropsNothingAndKeepsTheMagazineIn_UntilRevived()
        {
            // #269: 코어의 재장전은 쓰러진 동안에도 진행하지만, 쓰러진 몸(손을 놓은 총)은 재장전 표시를 하지 않는다.
            CharacterAnimationDriver.HasGraphics = () => true;
            var driver = NewBody(out var attack, out var magazine);
            Assert.That(attack.StartReload(), Is.True);
            RunReloadTo(driver, attack, 0.067f);
            Assert.That(attack.ReloadProgress, Is.LessThan(Settings.magazineReleaseProgress));
            DownUnit(driver);

            var hiddenSeen = false;
            var crossed = false;
            for (var t = 0f; t < 2.2f; t += Dt)
            {
                crossed |= attack.IsReloading && attack.ReloadProgress > Settings.magazineReleaseProgress + 0.1f;
                attack.Tick(Dt);
                driver.Tick(Dt);
                hiddenSeen |= !magazine.enabled;
            }

            Assert.That(crossed, Is.True, "코어의 재장전은 쓰러진 동안 버림 지점을 지났다");
            Assert.That(driver.DroppedMagazineCount, Is.EqualTo(0));
            Assert.That(MagazinesInScene, Is.EqualTo(0));
            Assert.That(hiddenSeen, Is.False);

            // 되살아나도 지나간 버림을 뒤늦게 하지 않고, 다음 재장전은 정상으로 한 번 떨어뜨린다.
            var unit = UnitOf(driver);
            unit.Revive(unit.Position, 100);
            RunReload(driver, attack, 2.2f);
            Assert.That(driver.DroppedMagazineCount, Is.EqualTo(0));
            Assert.That(magazine.enabled, Is.True);
            Assert.That(attack.TryFire(), Is.True);
            Assert.That(attack.StartReload(), Is.True);
            hiddenSeen = false;
            for (var t = 0f; t < 2.2f; t += Dt)
            {
                attack.Tick(Dt);
                driver.Tick(Dt);
                hiddenSeen |= !magazine.enabled;
            }

            Assert.That(driver.DroppedMagazineCount, Is.EqualTo(1));
            Assert.That(hiddenSeen, Is.True);
            Assert.That(magazine.enabled, Is.True);
        }

        [Test]
        public void Driver_DownedWhileTheMagazineIsOut_KeepsItHiddenWithoutAnotherDrop_AndRevivedShowsIt()
        {
            // 이미 탄창을 버려 숨긴 구간에 쓰러지면 숨긴 채 둔다(버린 탄창이 바닥에 있어 총에 다시 보이면 탄창이 둘이 된다).
            CharacterAnimationDriver.HasGraphics = () => true;
            var driver = NewBody(out var attack, out var magazine);
            Assert.That(attack.StartReload(), Is.True);
            RunReloadTo(driver, attack, Settings.magazineReleaseProgress + 0.05f);
            Assert.That(magazine.enabled, Is.False);
            Assert.That(driver.DroppedMagazineCount, Is.EqualTo(1));
            DownUnit(driver);

            var shownSeen = false;
            for (var t = 0f; t < 2.2f; t += Dt)
            {
                attack.Tick(Dt);
                driver.Tick(Dt);
                shownSeen |= magazine.enabled;
            }

            Assert.That(attack.IsReloading, Is.False, "코어의 재장전은 쓰러진 동안 끝났다");
            Assert.That(shownSeen, Is.False);
            Assert.That(driver.DroppedMagazineCount, Is.EqualTo(1));

            var unit = UnitOf(driver);
            unit.Revive(unit.Position, 100);
            driver.Tick(Dt);
            Assert.That(magazine.enabled, Is.True);
            Assert.That(driver.DroppedMagazineCount, Is.EqualTo(1));
        }

        [Test]
        public void Driver_RevivedWhileTheCoreReloadIsStillGoing_TakesABaselineAndDoesNotDropLate()
        {
            // 쓰러진 동안 버림 지점을 지난 재장전이 되살아난 뒤에도 이어지면(코어가 부활 때 끝내지 않는 경우) 뒤늦게 떨어뜨리지 않는다.
            CharacterAnimationDriver.HasGraphics = () => true;
            var driver = NewBody(out var attack, out var magazine);
            Assert.That(attack.StartReload(), Is.True);
            RunReloadTo(driver, attack, 0.05f);
            DownUnit(driver);
            RunReloadTo(driver, attack, Settings.magazineReleaseProgress + 0.1f);
            var unit = UnitOf(driver);
            unit.Revive(unit.Position, 100);
            RunReload(driver, attack, 2.2f);
            Assert.That(driver.DroppedMagazineCount, Is.EqualTo(0));
            Assert.That(magazine.enabled, Is.True);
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
        public void DroppedMagazine_SpinsWhenItStartsFalling()
        {
            var prefab = NewMagazinePrefab();
            var instance = Object.Instantiate(prefab, Vector3.zero, Quaternion.Euler(0f, 90f, 0f));
            CallPrivate(instance, "Awake"); // 에디트 모드에서는 Awake가 불리지 않는다.
            Assert.That(instance.SpinOnDrop.magnitude, Is.GreaterThan(1f));
            var expected = instance.transform.rotation * instance.SpinOnDrop;
            Assert.That(Vector3.Distance(instance.GetComponent<Rigidbody>().angularVelocity, expected), Is.LessThan(1e-3f));
        }

        // 열린 씬의 오브젝트와 겹치지 않게 멀리서 시험한다.
        private static readonly Vector3 Away = new Vector3(1000f, 0f, 1000f);

        // 바닥에 놓인 탄창과, 탄창 위를 지나가도록 놓은 캐릭터. 캐릭터는 탄창의 왼쪽 1m에서 출발한다.
        private (DroppedMagazine magazine, CharacterController controller) NewMagazineOnFloor(bool characterBeforeMagazine)
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            created.Add(floor);
            floor.transform.position = Away + new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(20f, 1f, 20f);

            CharacterController NewCharacter()
            {
                var gameObject = new GameObject("Character");
                created.Add(gameObject);
                gameObject.transform.position = Away + new Vector3(-1f, 0f, 0f);
                var controller = gameObject.AddComponent<CharacterController>();
                controller.center = new Vector3(0f, 0.9f, 0f);
                controller.height = 1.8f;
                controller.radius = 0.4f;
                controller.stepOffset = 0.3f;
                return controller;
            }

            var early = characterBeforeMagazine ? NewCharacter() : null;
            var prefab = NewMagazinePrefab();
            prefab.GetComponent<BoxCollider>().size = new Vector3(0.05f, 0.15f, 0.1f);
            prefab.GetComponent<Rigidbody>().isKinematic = true;
            prefab.transform.position = new Vector3(100f, 0f, 100f); // 원본은 멀리 둔다(씬에 있는 오브젝트라 부딪친다).
            var magazine = Object.Instantiate(prefab, Away + new Vector3(0f, 0.025f, 0f), Quaternion.Euler(0f, 0f, 90f));
            Physics.SyncTransforms();
            CallPrivate(magazine, "Awake"); // 생기는 순간(에디트 모드에서는 Awake가 불리지 않는다).
            var controller = early != null ? early : NewCharacter();
            Physics.SyncTransforms();
            return (magazine, controller);
        }

        // 캐릭터를 탄창 위로 2m 걸린 만큼 걸리고(아래로 누르며) 가장 높이 올라간 값을 돌려준다.
        private static float WalkAcross(CharacterController controller, float speed)
        {
            // 먼저 바닥에 내려 앉힌다(처음 옆으로 움직일 때 피부 두께만큼 떠오른다).
            for (var i = 0; i < 3; i++)
            {
                controller.Move(new Vector3(0.001f, -0.1f, 0f));
            }

            var startY = controller.transform.position.y;
            var rise = 0f;
            for (var t = 0f; t < 2f / speed; t += Dt)
            {
                controller.Move(new Vector3(speed * Dt, -0.1f, 0f));
                rise = Mathf.Max(rise, controller.transform.position.y - startY);
            }

            return rise;
        }

        [Test]
        public void DroppedMagazine_CharacterThatIsNotIgnored_StepsOntoIt()
        {
            // 아래 시험이 실제로 부딪침을 볼 수 있는지 확인하는 대조: 무시를 걸지 않은 캐릭터는 탄창에 올라탄다.
            var (magazine, controller) = NewMagazineOnFloor(characterBeforeMagazine: false);
            Assert.That(Physics.GetIgnoreCollision(magazine.GetComponent<Collider>(), controller), Is.False);
            Assert.That(WalkAcross(controller, 4f), Is.GreaterThan(0.02f));
        }

        [Test]
        public void DroppedMagazine_IgnoresCharactersMadeOrReEnabledLater_AndFastOnes()
        {
            // 탄창이 생긴 뒤에 생긴 캐릭터: 다음 검사에서 무시가 걸려 걷거나 돌진 속도로 지나가도 올라타지 않는다.
            var (magazine, controller) = NewMagazineOnFloor(characterBeforeMagazine: false);
            var collider = magazine.GetComponent<Collider>();
            magazine.IgnoreNearbyCharacters();
            Assert.That(Physics.GetIgnoreCollision(collider, controller), Is.True);
            Assert.That(WalkAcross(controller, 4f), Is.LessThan(1e-3f));

            // 껐다 켜면 무시가 풀린다. 다음 검사에서 다시 건다.
            controller.enabled = false;
            controller.transform.position = Away + new Vector3(-1f, 0f, 0f);
            controller.enabled = true;
            Physics.SyncTransforms();
            magazine.IgnoreNearbyCharacters();
            Assert.That(Physics.GetIgnoreCollision(collider, controller), Is.True);
            Assert.That(WalkAcross(controller, 20f), Is.LessThan(1e-3f), "돌진 속도(20 m/s)");

            // 반경은 돌진 20 m/s가 긴 프레임(0.1초)에 오는 2m보다 크다.
            Assert.That(magazine.CharacterScanRadius, Is.GreaterThan(20f * 0.1f + 0.5f));
        }

        [Test]
        public void DroppedMagazine_IgnoresEveryNearbyCharacter_EvenWhenMoreThanTheBufferHolds()
        {
            var (magazine, first) = NewMagazineOnFloor(characterBeforeMagazine: false);
            var controllers = new List<CharacterController> { first };
            for (var i = 0; i < 44; i++)
            {
                var gameObject = new GameObject("Crowd");
                created.Add(gameObject);
                var angle = i * Mathf.PI * 2f / 44f;
                gameObject.transform.position = Away + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (1.2f + (i % 4) * 0.45f);
                controllers.Add(gameObject.AddComponent<CharacterController>());
            }

            Physics.SyncTransforms();
            magazine.IgnoreNearbyCharacters();
            var collider = magazine.GetComponent<Collider>();
            Assert.That(controllers.Count(c => Physics.GetIgnoreCollision(collider, c)), Is.EqualTo(45));
        }

        [Test]
        public void DroppedMagazine_IgnoresCharactersThatAlreadyExist()
        {
            var (magazine, controller) = NewMagazineOnFloor(characterBeforeMagazine: true);
            Assert.That(Physics.GetIgnoreCollision(magazine.GetComponent<Collider>(), controller), Is.True, "생길 때 바로 건다");
            Assert.That(WalkAcross(controller, 4f), Is.LessThan(1e-3f));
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

            // 내 화면에서는 1인칭 무기(카메라 아래)의 탄창 자리에서 떨어진다.
            var firstPerson = driver.FirstPersonMagazine;
            Assert.That(firstPerson, Is.Not.Null);
            Assert.That(firstPerson.name, Is.EqualTo("Magazine"));
            Assert.That(firstPerson.transform.IsChildOf(prefab.GetComponentInChildren<Camera>(true).transform), Is.True);
            Assert.That(firstPerson.GetComponent<MeshFilter>().sharedMesh, Is.Not.Null);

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
