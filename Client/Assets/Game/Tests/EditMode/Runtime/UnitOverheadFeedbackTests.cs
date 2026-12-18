using Game.Core;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    // EditMode에서는 Awake·LateUpdate가 불리지 않는다. Initialize, UpdatePersistent, Refresh를 직접 부른다.
    public class UnitOverheadFeedbackTests
    {
        private FeedbackTestObjects objects;
        private UnitRegistry registry;

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
            registry = new UnitRegistry();
            UnitHealthBar.HideAll = false;
        }

        [TearDown]
        public void TearDown()
        {
            UnitHealthBar.HideAll = false;
            objects.DestroyAll();
        }

        [Test]
        public void Bind_ShowsAlivePrefab_AtOffset_AndHandsOverUnit()
        {
            var feedback = CreateFeedback(out var link);
            var prefab = HealthBarPrefab(out _, out _, out _);
            FeedbackTestObjects.Set(feedback, "alivePrefab", prefab);
            FeedbackTestObjects.Set(feedback, "offset", new Vector3(0f, 2f, 0f));
            var unit = CreateUnit();
            unit.TakeDamage(new DamageInfo(25, DamageKind.NormalAttack));

            link.Bind(unit);

            var instance = feedback.AliveInstance;
            Assert.That(instance, Is.Not.Null);
            Assert.That(instance.transform.parent, Is.SameAs(link.transform));
            Assert.That(Vector3.Distance(instance.transform.position, new Vector3(0f, 2f, 0f)), Is.LessThan(1e-4f));
            Assert.That(instance.GetComponent<UnitHealthBar>().FillRatio, Is.EqualTo(0.75f));
            feedback.UpdatePersistent();
            Assert.That(FeedbackTestObjects.InstancesOf(prefab), Has.Count.EqualTo(1), "프레임마다 다시 띄우지 않는다");
        }

        [Test]
        public void Downed_RemovesAlive_AndRevivedShowsItAgain()
        {
            var feedback = CreateFeedback(out var link);
            var prefab = objects.NewPrefab("Alive");
            FeedbackTestObjects.Set(feedback, "alivePrefab", prefab);
            var unit = CreateUnit();
            link.Bind(unit);

            unit.TakeDamage(new DamageInfo(100, DamageKind.NormalAttack));
            feedback.UpdatePersistent();
            Assert.That(FeedbackTestObjects.InstancesOf(prefab), Is.Empty, "쓰러진 몸에는 체력바가 없다");

            unit.Revive(System.Numerics.Vector3.Zero, 100);
            feedback.UpdatePersistent();
            Assert.That(FeedbackTestObjects.InstancesOf(prefab), Has.Count.EqualTo(1));
        }

        [Test]
        public void Rebind_ReplacesBar_WithFullOne()
        {
            var feedback = CreateFeedback(out var link);
            var prefab = HealthBarPrefab(out _, out _, out _);
            FeedbackTestObjects.Set(feedback, "alivePrefab", prefab);
            var oldUnit = CreateUnit();
            link.Bind(oldUnit);
            oldUnit.TakeDamage(new DamageInfo(60, DamageKind.NormalAttack));
            feedback.AliveInstance.GetComponent<UnitHealthBar>().Refresh(0f);

            link.Unbind();
            Assert.That(FeedbackTestObjects.InstancesOf(prefab), Is.Empty, "연결이 풀리면 지운다(풀에 넣을 때)");
            link.Bind(CreateUnit());

            var bar = FeedbackTestObjects.SingleInstanceOf(prefab).GetComponent<UnitHealthBar>();
            Assert.That(bar.FillRatio, Is.EqualTo(1f));
            Assert.That(bar.LagRatio, Is.EqualTo(1f));
        }

        [Test]
        public void Removed_ClearsEverything()
        {
            var feedback = CreateFeedback(out var link);
            var prefab = objects.NewPrefab("Alive");
            var stunPrefab = objects.NewPrefab("Stunned");
            FeedbackTestObjects.Set(feedback, "alivePrefab", prefab);
            FeedbackTestObjects.Set(feedback, "stunnedPrefab", stunPrefab);
            var unit = CreateUnit();
            link.Bind(unit);
            unit.Stun(2f);
            feedback.UpdatePersistent();

            unit.Remove();
            feedback.UpdatePersistent();

            Assert.That(FeedbackTestObjects.InstancesOf(prefab), Is.Empty);
            Assert.That(FeedbackTestObjects.InstancesOf(stunPrefab), Is.Empty);
        }

        [Test]
        public void Stunned_ShowsWhileStunned_AndTimerFollowsRemaining()
        {
            var feedback = CreateFeedback(out var link);
            var prefab = objects.NewPrefab("Stunned");
            var fill = objects.NewGameObject("Fill").transform;
            fill.SetParent(prefab.transform, false);
            FeedbackTestObjects.Set(prefab.AddComponent<UnitStunTimer>(), "fill", fill);
            FeedbackTestObjects.Set(feedback, "stunnedPrefab", prefab);
            var unit = CreateUnit();
            link.Bind(unit);
            feedback.UpdatePersistent();
            Assert.That(feedback.StunnedInstance, Is.Null);

            unit.Stun(2f);
            feedback.UpdatePersistent();
            var timer = feedback.StunnedInstance.GetComponent<UnitStunTimer>();
            Assert.That(timer.Ratio, Is.EqualTo(1f));

            registry.Tick(0.5f);
            timer.Refresh();
            Assert.That(timer.Ratio, Is.EqualTo(0.75f).Within(1e-5f));
            Assert.That(timer.transform.GetChild(0).localScale.x, Is.EqualTo(0.75f).Within(1e-5f));

            unit.Stun(3f);
            timer.Refresh();
            Assert.That(timer.Ratio, Is.EqualTo(1f), "더 길게 다시 걸리면 다시 가득 찬다");

            registry.Tick(3f);
            feedback.UpdatePersistent();
            Assert.That(FeedbackTestObjects.InstancesOf(prefab), Is.Empty, "기절이 풀리면 지운다");
        }

        [Test]
        public void Held_ShowsWhileHeld()
        {
            var feedback = CreateFeedback(out var link);
            var prefab = objects.NewPrefab("Held");
            FeedbackTestObjects.Set(feedback, "heldPrefab", prefab);
            var unit = CreateUnit();
            link.Bind(unit);

            var hold = unit.Hold();
            feedback.UpdatePersistent();
            Assert.That(FeedbackTestObjects.InstancesOf(prefab), Has.Count.EqualTo(1));

            hold.End();
            feedback.UpdatePersistent();
            Assert.That(FeedbackTestObjects.InstancesOf(prefab), Is.Empty);
        }

        [Test]
        public void LocalPlayer_ShowsNothing_UntilSwitchedOff()
        {
            var feedback = CreateFeedback(out var link);
            var prefab = objects.NewPrefab("Alive");
            var stunPrefab = objects.NewPrefab("Stunned");
            FeedbackTestObjects.Set(feedback, "alivePrefab", prefab);
            FeedbackTestObjects.Set(feedback, "stunnedPrefab", stunPrefab);
            feedback.IsLocalPlayer = true;
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Player, System.Numerics.Vector3.Zero);
            link.Bind(unit);
            unit.Stun(2f);
            feedback.UpdatePersistent();
            Assert.That(FeedbackTestObjects.InstancesOf(prefab), Is.Empty, "내 캐릭터에는 띄우지 않는다");
            Assert.That(FeedbackTestObjects.InstancesOf(stunPrefab), Is.Empty);

            feedback.IsLocalPlayer = false;
            feedback.UpdatePersistent();
            Assert.That(FeedbackTestObjects.InstancesOf(prefab), Has.Count.EqualTo(1), "남의 캐릭터로 바꾸면 띄운다");
            Assert.That(FeedbackTestObjects.InstancesOf(stunPrefab), Has.Count.EqualTo(1));

            feedback.IsLocalPlayer = true;
            feedback.UpdatePersistent();
            Assert.That(FeedbackTestObjects.InstancesOf(prefab), Is.Empty);
        }

        [Test]
        public void HealthBar_FillFollowsHealth_LagTrailsBehind()
        {
            var prefab = HealthBarPrefab(out var fill, out var lag, out _);
            var bar = prefab.GetComponent<UnitHealthBar>();
            var unit = CreateUnit();
            bar.SetUnit(new CoreUnitView(unit));
            Assert.That(fill.localScale.x, Is.EqualTo(1f));

            unit.TakeDamage(new DamageInfo(30, DamageKind.NormalAttack));
            bar.Refresh(0.016f);
            Assert.That(fill.localScale.x, Is.EqualTo(0.7f).Within(1e-5f));
            Assert.That(lag.localScale.x, Is.EqualTo(1f), "방금 깎인 30이 띠로 남는다");

            bar.Refresh(100f);
            Assert.That(lag.localScale.x, Is.EqualTo(0.7f).Within(1e-5f));
        }

        [Test]
        public void HealthBar_PlacesTickEvery25Health()
        {
            var prefab = HealthBarPrefab(out _, out _, out var tickTemplate);
            var bar = prefab.GetComponent<UnitHealthBar>();

            bar.SetUnit(new CoreUnitView(CreateUnit(100)));
            Assert.That(bar.TickCount, Is.EqualTo(3), "25, 50, 75. 끝(100)에는 놓지 않는다");
            Assert.That(tickTemplate.gameObject.activeSelf, Is.False);
            var parent = tickTemplate.parent;
            Assert.That(parent.GetChild(parent.childCount - 1).localPosition.x, Is.EqualTo(0.75f).Within(1e-5f));

            var small = HealthBarPrefab(out _, out _, out _).GetComponent<UnitHealthBar>();
            small.SetUnit(new CoreUnitView(CreateUnit(60)));
            Assert.That(small.TickCount, Is.EqualTo(2), "25, 50");
        }

        [Test]
        public void HealthBar_HideAll_AndShowWhenFullOff_HideVisual()
        {
            var prefab = HealthBarPrefab(out _, out _, out _);
            var bar = prefab.GetComponent<UnitHealthBar>();
            var visual = prefab.transform.GetChild(0).gameObject;
            var unit = CreateUnit();
            bar.SetUnit(new CoreUnitView(unit));
            Assert.That(visual.activeSelf, Is.True, "기본은 가득 차 있어도 보인다");

            UnitHealthBar.HideAll = true;
            bar.Refresh(0f);
            Assert.That(visual.activeSelf, Is.False);
            UnitHealthBar.HideAll = false;
            bar.Refresh(0f);
            Assert.That(visual.activeSelf, Is.True);

            var serialized = new UnityEditor.SerializedObject(bar);
            serialized.FindProperty("showWhenFull").boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            bar.Refresh(0f);
            Assert.That(visual.activeSelf, Is.False, "끄면 가득 찬 동안 감춘다");
            unit.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));
            bar.Refresh(0f);
            Assert.That(visual.activeSelf, Is.True);
        }

        [Test]
        public void Billboard_ScaleFor_KeepsSizeNear_GrowsWithDistance_UpToMax()
        {
            Assert.That(FeedbackBillboard.ScaleFor(5f, 12f, 3f), Is.EqualTo(1f));
            Assert.That(FeedbackBillboard.ScaleFor(12f, 12f, 3f), Is.EqualTo(1f));
            Assert.That(FeedbackBillboard.ScaleFor(24f, 12f, 3f), Is.EqualTo(2f));
            Assert.That(FeedbackBillboard.ScaleFor(60f, 12f, 3f), Is.EqualTo(3f));
        }

        [Test]
        public void Billboard_Face_TurnsToCamera_AndScales()
        {
            var cameraObject = objects.NewGameObject("Camera");
            var camera = cameraObject.AddComponent<Camera>();
            cameraObject.transform.SetPositionAndRotation(new Vector3(0f, 0f, -30f), Quaternion.Euler(10f, 20f, 0f));
            var billboard = objects.NewGameObject("Billboard").AddComponent<FeedbackBillboard>();

            billboard.Face(camera);
            billboard.Face(camera);

            Assert.That(Quaternion.Angle(billboard.transform.rotation, cameraObject.transform.rotation), Is.LessThan(1e-3f));
            Assert.That(billboard.transform.localScale.x, Is.EqualTo(2f).Within(1e-4f), "거듭 불러도 배율이 쌓이지 않는다");
        }

        [TestCase("Assets/Game/Prefabs/Enemies/Potbelly.prefab", "FB_Unit_HealthBar_Enemy", false)]
        [TestCase("Assets/Game/Prefabs/Enemies/Lanky.prefab", "FB_Unit_HealthBar_Enemy", false)]
        // 플레이어 프리팹은 누구의 것도 아니다. 내 캐릭터인지는 실행 중에 PlayerLocality가 정해 IsLocalPlayer를 바꾼다.
        [TestCase("Assets/Game/Prefabs/EmberPlayer.prefab", "FB_Unit_HealthBar_Ally", false)]
        public void UnitPrefab_HasOverheadFeedback_WithTeamBar(string path, string barName, bool localPlayer)
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);
            var feedback = prefab.GetComponent<UnitOverheadFeedback>();
            Assert.That(feedback, Is.Not.Null, "맨 위 오브젝트(UnitLink가 있는 곳)에 붙어 있어야 한다");
            var serialized = new UnityEditor.SerializedObject(feedback);
            Assert.That(serialized.FindProperty("alivePrefab").objectReferenceValue.name, Is.EqualTo(barName));
            Assert.That(serialized.FindProperty("stunnedPrefab").objectReferenceValue, Is.Not.Null);
            Assert.That(serialized.FindProperty("heldPrefab").objectReferenceValue, Is.Not.Null);
            Assert.That(serialized.FindProperty("offset").vector3Value.y, Is.GreaterThan(1.5f), "머리 위");
            Assert.That(feedback.IsLocalPlayer, Is.EqualTo(localPlayer), "프리팹에서는 꺼 둔다(내 캐릭터인지는 실행 중에 정한다)");
        }

        [TestCase("FB_Unit_HealthBar_Enemy")]
        [TestCase("FB_Unit_HealthBar_Ally")]
        [TestCase("FB_Unit_HealthBar_Boss")]
        public void HealthBarPrefab_IsWired_AndHasNoCollider(string name)
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Prefabs/Feedback/" + name + ".prefab");
            Assert.That(prefab, Is.Not.Null, name);
            var serialized = new UnityEditor.SerializedObject(prefab.GetComponent<UnitHealthBar>());
            foreach (var property in new[] { "visual", "fill", "lag", "tickTemplate" })
            {
                Assert.That(serialized.FindProperty(property).objectReferenceValue, Is.Not.Null, property);
            }

            Assert.That(prefab.GetComponentInChildren<FeedbackBillboard>(true), Is.Not.Null);
            Assert.That(prefab.GetComponent<FeedbackKeepInView>(), Is.Not.Null);
            Assert.That(prefab.GetComponentInChildren<Collider>(true), Is.Null, "사격 레이캐스트를 막으면 안 된다");
        }

        [TestCase("FB_Unit_Stunned")]
        [TestCase("FB_Unit_Held")]
        public void StatusPrefab_HasNoCollider(string name)
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Prefabs/Feedback/" + name + ".prefab");
            Assert.That(prefab, Is.Not.Null, name);
            Assert.That(prefab.GetComponentInChildren<Collider>(true), Is.Null);
            Assert.That(prefab.GetComponent<FeedbackKeepInView>(), Is.Not.Null, "체력바와 함께 움직여야 한다");
        }

        [Test]
        public void KeepInView_NearScale_ShrinksOnlyWhenCloserThanFullSizeDistance()
        {
            Assert.That(FeedbackKeepInView.NearScale(10f, 4f), Is.EqualTo(1f));
            Assert.That(FeedbackKeepInView.NearScale(4f, 4f), Is.EqualTo(1f));
            Assert.That(FeedbackKeepInView.NearScale(1f, 4f), Is.EqualTo(0.25f));
        }

        [Test]
        public void KeepInView_DropFor_BringsTopDownToLimit_WithinMaxDrop()
        {
            // 수평 시선(월드 위 = 카메라 위). 앞 2m에서 상한 기울기 0.5면 높이 1까지 보인다.
            Assert.That(FeedbackKeepInView.DropFor(0.8f, 2f, 1f, 0f, 0.5f, 1f), Is.EqualTo(0f), "상한 아래면 그대로");
            Assert.That(FeedbackKeepInView.DropFor(1.3f, 2f, 1f, 0f, 0.5f, 1f), Is.EqualTo(0.3f).Within(1e-5f));
            Assert.That(FeedbackKeepInView.DropFor(5f, 2f, 1f, 0f, 0.5f, 1f), Is.EqualTo(1f), "Max Drop에서 멈춘다");
            Assert.That(FeedbackKeepInView.DropFor(1.3f, -2f, 1f, 0f, 0.5f, 1f), Is.EqualTo(0f), "카메라 뒤는 건드리지 않는다");
            Assert.That(FeedbackKeepInView.DropFor(1.3f, 2f, 0.2f, 0.98f, 0.5f, 1f), Is.EqualTo(0f), "가파르게 올려다보면 내리지 않는다");
        }

        [TestCase(0f)]
        [TestCase(-20f)]
        [TestCase(40f)]
        public void KeepInView_Apply_CloseUnitAboveView_PutsTopAtLimit_AndShrinks(float pitch)
        {
            var cameraObject = objects.NewGameObject("Camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 60f;
            camera.aspect = 16f / 9f;
            cameraObject.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, 0f), Quaternion.Euler(pitch, 0f, 0f));
            var unit = objects.NewGameObject("Unit").transform;
            unit.position = new Vector3(0f, 0f, 1.2f);
            var display = objects.NewGameObject("Display").transform;
            display.SetParent(unit, false);
            display.localPosition = new Vector3(0f, 2.3f, 0f);
            var keep = display.gameObject.AddComponent<FeedbackKeepInView>();

            keep.Apply(camera);
            keep.Apply(camera);

            var size = display.lossyScale.y;
            Assert.That(size, Is.LessThan(0.5f), "가까우면 줄어든다");
            var top = camera.WorldToViewportPoint(display.position + Vector3.up * (0.6f * size));
            Assert.That(top.z, Is.GreaterThan(0.3f));
            if (pitch < 0f)
            {
                Assert.That(top.y, Is.LessThan(0.92f), "올려다봐서 이미 화면 안이면 내리지 않는다");
                Assert.That(Vector3.Distance(display.position, new Vector3(0f, 2.3f, 1.2f)), Is.LessThan(1e-4f));
            }
            else if (pitch > 0f)
            {
                Assert.That(top.y, Is.GreaterThan(1f), "내려다봐서 Max Drop으로도 모자라면 화면 밖에 남는다");
            }
            else
            {
                Assert.That(top.y, Is.EqualTo(0.92f).Within(1e-3f), "꼭대기가 화면 상한에 온다");
            }
        }

        [Test]
        public void KeepInView_Apply_FarOrBehind_LeavesDisplayAtRest()
        {
            var cameraObject = objects.NewGameObject("Camera");
            var camera = cameraObject.AddComponent<Camera>();
            cameraObject.transform.position = new Vector3(0f, 1.6f, 0f);
            foreach (var z in new[] { 10f, -1.2f })
            {
                var unit = objects.NewGameObject("Unit").transform;
                unit.position = new Vector3(0f, 0f, z);
                var display = objects.NewGameObject("Display").transform;
                display.SetParent(unit, false);
                display.localPosition = new Vector3(0f, 2.3f, 0f);
                var keep = display.gameObject.AddComponent<FeedbackKeepInView>();

                keep.Apply(camera);

                Assert.That(Vector3.Distance(display.position, new Vector3(0f, 2.3f, z)), Is.LessThan(1e-4f), "z=" + z);
            }
        }

        [Test]
        public void Spawn_AppliesKeepInViewAndBillboard_InTheSameFrame()
        {
            // 뜬 프레임에 새 인스턴스의 LateUpdate가 돌지 않아도 자리·방향·크기가 맞아 있어야 한다(#156).
            var cameraObject = objects.NewGameObject("Camera");
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 60f;
            cameraObject.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, -2.4f), Quaternion.Euler(5f, 15f, 0f));
            Assert.That(Camera.main, Is.SameAs(camera));

            var feedback = CreateFeedback(out var link);
            link.transform.rotation = Quaternion.Euler(0f, 70f, 0f);
            var prefab = objects.NewPrefab("Stunned");
            prefab.AddComponent<FeedbackKeepInView>();
            var billboardObject = objects.NewGameObject("Billboard");
            billboardObject.transform.SetParent(prefab.transform, false);
            billboardObject.AddComponent<FeedbackBillboard>();
            FeedbackTestObjects.Set(feedback, "stunnedPrefab", prefab);
            FeedbackTestObjects.Set(feedback, "offset", new Vector3(0f, 2.3f, 0f));
            var unit = CreateUnit();
            link.Bind(unit);
            unit.Stun(3f);

            feedback.UpdatePersistent();

            var instance = feedback.StunnedInstance;
            var position = instance.transform.position;
            var scale = instance.transform.localScale;
            var billboard = instance.GetComponentInChildren<FeedbackBillboard>().transform;
            Assert.That(Quaternion.Angle(billboard.rotation, cameraObject.transform.rotation), Is.LessThan(0.01f),
                "뜬 프레임에 이미 화면을 향한다");
            Assert.That(scale.x, Is.LessThan(0.9f), "뜬 프레임에 이미 가까운 거리 크기로 줄어 있다");
            Assert.That(Vector3.Distance(position, new Vector3(0f, 2.3f, 0f)), Is.GreaterThan(0.05f),
                "뜬 프레임에 이미 화면 안으로 내려와 있다");

            // 다음 프레임의 LateUpdate가 다시 맞춰도 달라지지 않는다.
            instance.GetComponent<FeedbackKeepInView>().Apply(camera);
            billboard.GetComponent<FeedbackBillboard>().Face(camera);
            Assert.That(Vector3.Distance(instance.transform.position, position), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(instance.transform.localScale, scale), Is.LessThan(1e-4f));
        }

        // 체력바 프리팹 대신 쓸 원본: 맨 위에 UnitHealthBar, 자식 Visual 아래에 Fill, Lag, Ticks/Tick.
        private GameObject HealthBarPrefab(out Transform fill, out Transform lag, out Transform tickTemplate)
        {
            var prefab = objects.NewPrefab("HealthBar");
            var visual = objects.NewGameObject("Visual").transform;
            visual.SetParent(prefab.transform, false);
            fill = objects.NewGameObject("Fill").transform;
            fill.SetParent(visual, false);
            lag = objects.NewGameObject("Lag").transform;
            lag.SetParent(visual, false);
            var ticks = objects.NewGameObject("Ticks").transform;
            ticks.SetParent(visual, false);
            tickTemplate = objects.NewGameObject("Tick").transform;
            tickTemplate.SetParent(ticks, false);
            var bar = prefab.AddComponent<UnitHealthBar>();
            FeedbackTestObjects.Set(bar, "visual", visual.gameObject);
            FeedbackTestObjects.Set(bar, "fill", fill);
            FeedbackTestObjects.Set(bar, "lag", lag);
            FeedbackTestObjects.Set(bar, "tickTemplate", tickTemplate);
            return prefab;
        }

        private UnitOverheadFeedback CreateFeedback(out UnitLink link)
        {
            var gameObject = objects.NewGameObject("Unit");
            var feedback = gameObject.AddComponent<UnitOverheadFeedback>();
            link = gameObject.GetComponent<UnitLink>();
            feedback.Initialize();
            return feedback;
        }

        private Unit CreateUnit(int maxHealth = 100)
        {
            var definition = new UnitDefinition(maxHealth, removeOnDowned: false, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            return registry.Create(definition, Team.Enemy, System.Numerics.Vector3.Zero);
        }
    }
}
