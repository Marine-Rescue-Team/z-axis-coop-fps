using System.Linq;
using Game.Data;
using Game.Enemies;
using Game.Hud;
using Game.Maps.Editor;
using Game.MatchFlow;
using Game.MatchFlow.Dev;
using Game.Pooling;
using Game.Waves;
using NUnit.Framework;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.MatchScene.Tests
{
    /// <summary>
    /// 한 판 씬(#114): 적·웨이브·풀·NavMesh·재시작 키·최소 HUD(#166)가 이어져 있고, 개발 씬의 웨이브 데이터를 쓰지 않는다.
    /// 경기장은 하역장 맵 프리팹(#54)의 인스턴스이고(#84), 시작·부활 자리와 입구·거점은 그 맵의 것을 쓴다.
    /// </summary>
    public class MatchSceneWiringTests
    {
        private const string MatchScenePath = "Assets/Game/Scenes/Match/Match.unity";
        private const string MatchRoundPath = "Assets/Game/Data/Waves/MatchRound1.asset";
        private const string MatchPlanPath = "Assets/Game/Data/Waves/MatchPlanPlaceholder.asset";
        private const string HudPrefabPath = "Assets/Game/Prefabs/UI/MatchHud.prefab";
        private const float PositionTolerance = 1e-3f;

        private Scene scene;

        [OneTimeSetUp]
        public void OpenScene()
        {
            scene = EditorSceneManager.OpenScene(MatchScenePath, OpenSceneMode.Additive);
        }

        [OneTimeTearDown]
        public void CloseScene()
        {
            if (scene.IsValid())
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void WaveSpawner_UsesRunnerPoolAndThreeEntrances()
        {
            var runner = Single<MatchRunner>();
            var spawner = Single<WaveSpawner>();
            var data = new SerializedObject(spawner);

            Assert.That(data.FindProperty("runner").objectReferenceValue, Is.SameAs(runner));
            Assert.That(data.FindProperty("pool").objectReferenceValue, Is.SameAs(Single<PoolService>()));
            var entrances = data.FindProperty("entrances");
            Assert.That(entrances.arraySize, Is.EqualTo(3));
            for (var i = 0; i < entrances.arraySize; i++)
            {
                Assert.That(entrances.GetArrayElementAtIndex(i).objectReferenceValue, Is.Not.Null, $"입구 {i}");
            }
        }

        // 한 판 전체의 흐름(#196): MatchRunner의 판 계획이 라운드를 정하고, 스포너의 단일 웨이브 구성과 반복(#129)은 쓰지 않는다.
        // 어느 계획을 쓰는지는 기획자가 웨이브 툴(#203)로 바꾸므로 경로는 보지 않고, 지정돼 있고 게임이 읽을 수 있는지만 본다.
        [Test]
        public void MatchRunner_UsesReadablePlan_AndSpawnerDoesNotRepeatOneRound()
        {
            var plan = Single<MatchRunner>().Plan;
            var spawnerData = new SerializedObject(Single<WaveSpawner>());

            Assert.That(plan, Is.Not.Null);
            Assert.That(plan.ToRounds(), Is.Not.Empty);
            Assert.That(spawnerData.FindProperty("repeatRound").boolValue, Is.False);
            Assert.That(spawnerData.FindProperty("round").objectReferenceValue, Is.Null);
        }

        // 임시 계획: 세 라운드 모두 MatchRound1 웨이브 구성(#206에서 바꾼다). 보스는 임시 보스(#198):
        // 1라운드 장난감 병정, 2라운드 트리 맨, 최종전 가짜 산타 + 장난감 병정 + 트리 맨(기획서: 보스 3 + 보스 1, 2 재소환).
        [Test]
        public void PlaceholderPlan_HasThreeRoundsOfMatchRound1WithTemporaryBosses()
        {
            var plan = AssetDatabase.LoadAssetAtPath<MatchPlanAsset>(MatchPlanPath);

            Assert.That(plan, Is.Not.Null);
            Assert.That(plan.RoundCount, Is.EqualTo(3));
            var rounds = plan.ToRounds();
            for (var index = 0; index < plan.RoundCount; index++)
            {
                var waves = plan.GetWaves(index);
                Assert.That(AssetDatabase.GetAssetPath(waves), Is.EqualTo(MatchRoundPath), $"{index + 1}라운드");
                Assert.That(AssetDatabase.GetAssetPath(waves), Does.Not.StartWith("Assets/Game/Scenes/Dev/"));
                Assert.That(waves.EntranceCount, Is.EqualTo(3));
            }

            Assert.That(rounds.Select(round => round.Bosses.Select(boss => boss.EnemyId).ToArray()), Is.EqualTo(new[]
            {
                new[] { "toy-soldier" },
                new[] { "tree-man" },
                new[] { "fake-santa", "toy-soldier", "tree-man" },
            }));

            // 최종전의 셋은 서로 다른 입구에서 나온다.
            Assert.That(rounds[2].Bosses.Select(boss => boss.Entrance), Is.EquivalentTo(new[] { 0, 1, 2 }));
            foreach (var boss in rounds.SelectMany(round => round.Bosses))
            {
                Assert.That(plan.TryFindEnemy(boss.EnemyId, out var enemy), Is.True, boss.EnemyId);
                Assert.That(AssetDatabase.GetAssetPath(enemy), Does.StartWith("Assets/Game/Data/Enemies/"));
                Assert.That(boss.Entrance, Is.InRange(0, 2));
            }
        }

        // 개발용 건너뛰기 키(#196)는 MatchRunner와 같은 오브젝트에 있고 그 MatchRunner를 가리킨다.
        [Test]
        public void RoundSkipInput_IsOnRunner()
        {
            var runner = Single<MatchRunner>();
            var input = Single<RoundSkipInput>();

            Assert.That(input.gameObject, Is.SameAs(runner.gameObject));
            Assert.That(new SerializedObject(input).FindProperty("runner").objectReferenceValue, Is.SameAs(runner));
        }

        // 개발용 키(#258): 씬에 저장된 건너뛰기 입력에서도 F9(건너뛰기)와 F10(플레이어 쓰러뜨리기)이 잡혀 있다.
        // F10 칸은 씬 파일에 없어도 필드 초기값으로 채워진다. 이 어셈블리는 입력 시스템을 참조하지 않아 직렬화된 값으로 본다.
        [TestCase("skipAction", "<Keyboard>/f9")]
        [TestCase("downPlayerAction", "<Keyboard>/f10")]
        public void RoundSkipInput_ActionIsBoundInScene(string action, string path)
        {
            var bindings = new SerializedObject(Single<RoundSkipInput>()).FindProperty(action + ".m_SingletonActionBindings");

            Assert.That(bindings, Is.Not.Null);
            Assert.That(bindings.arraySize, Is.EqualTo(1));
            Assert.That(bindings.GetArrayElementAtIndex(0).FindPropertyRelative("m_Path").stringValue, Is.EqualTo(path));
        }

        [Test]
        public void EnemyInitializerAndContext_PointAtRunnerBaseAndSharedPool()
        {
            var runner = Single<MatchRunner>();
            var context = Single<EnemyContext>();
            var data = new SerializedObject(Single<WaveEnemyInitializer>());

            Assert.That(runner.BaseLink, Is.Not.Null);
            Assert.That(context.Gate, Is.SameAs(runner.BaseLink));
            Assert.That(context.GateCollider, Is.SameAs(runner.BaseLink.GetComponent<Collider>()));
            Assert.That(data.FindProperty("spawner").objectReferenceValue, Is.SameAs(Single<WaveSpawner>()));
            Assert.That(data.FindProperty("runner").objectReferenceValue, Is.SameAs(runner));
            Assert.That(data.FindProperty("context").objectReferenceValue, Is.SameAs(context));
            Assert.That(data.FindProperty("pool").objectReferenceValue, Is.SameAs(Single<PoolService>()));
        }

        [Test]
        public void NavMeshSurface_IsBakedOnStartAndCollectsLevelWithBase()
        {
            var baker = Single<LevelNavMeshBaker>();
            var surface = baker.Surface;

            Assert.That(surface, Is.Not.Null);
            Assert.That(surface.collectObjects, Is.EqualTo(CollectObjects.Children));
            Assert.That(surface.useGeometry, Is.EqualTo(UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders));
            Assert.That(Single<MatchRunner>().BaseLink.transform.IsChildOf(surface.transform), Is.True);
            Assert.That(Single<EmberPlayer>().transform.IsChildOf(surface.transform), Is.False);
        }

        [Test]
        public void RestartInput_IsOnRunner()
        {
            var runner = Single<MatchRunner>();
            var input = Single<MatchRestartInput>();

            Assert.That(new SerializedObject(input).FindProperty("runner").objectReferenceValue, Is.SameAs(runner));
        }

        // 최소 HUD(#36)를 붙인다(#166). HUD는 그릴 때마다 MatchViews(MatchRunner와 WaveSpawner가 채운다)의 지금 값을 읽으므로
        // 재시작한 판의 값도 따라간다(#192, Game.Hud.Tests의 Read_AfterRestart_*).
        [Test]
        public void Hud_IsPrefabInstance()
        {
            var hud = Single<MatchHud>();

            Assert.That(hud.isActiveAndEnabled, Is.True);
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(hud.gameObject), Is.EqualTo(HudPrefabPath));
            Assert.That(Single<MatchRunner>(), Is.Not.Null);
            Assert.That(Single<WaveSpawner>(), Is.Not.Null);
        }

        // HUD의 모양과 배치는 프리팹(클라 2)의 것을 그대로 쓴다. 이을 참조도 없어 씬에서 덮어쓰는 값이 없다.
        [Test]
        public void Hud_OverridesNothing()
        {
            var hud = Single<MatchHud>();
            var overridden = PrefabUtility.GetPropertyModifications(hud.gameObject)
                .Where(modification => modification.target is MatchHud)
                .Select(modification => modification.propertyPath)
                .ToArray();

            Assert.That(overridden, Is.Empty);
        }

        // 임시 평지 경기장의 z축 배치 검사를 하역장 맵의 x축 배치로 바꿨다(#84): 거점(서쪽) - 시작 자리 - 입구(동쪽 벽).
        [Test]
        public void Layout_EntrancesFaceBaseFromOppositeWall()
        {
            var runner = Single<MatchRunner>();
            var entrances = new SerializedObject(Single<WaveSpawner>()).FindProperty("entrances");
            var baseX = runner.BaseLink.transform.position.x;
            var playerX = new SerializedObject(runner).FindProperty("playerSpawnPosition").vector3Value.x;

            Assert.That(playerX, Is.GreaterThan(baseX));
            var zs = new float[entrances.arraySize];
            for (var i = 0; i < entrances.arraySize; i++)
            {
                var entrance = (Transform)entrances.GetArrayElementAtIndex(i).objectReferenceValue;
                Assert.That(entrance.position.x, Is.GreaterThan(playerX), $"입구 {i}");
                zs[i] = entrance.position.z;
            }

            Assert.That(zs.Distinct().Count(), Is.EqualTo(zs.Length));
        }

        // 맵은 프리팹 인스턴스 그대로다. 씬에서 고친 것이 없어야 빌더가 맵을 다시 만들 때 한 판 씬이 따라간다.
        [Test]
        public void Map_IsUnmodifiedInstanceOfLoadingDockPrefab()
        {
            var map = Map();

            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(map), Is.EqualTo(LoadingDockBuilder.MapPrefabPath));
            Assert.That(PrefabUtility.GetOutermostPrefabInstanceRoot(map), Is.SameAs(map));
            Assert.That(map.transform.parent, Is.Null);
            Assert.That(map.transform.position, Is.EqualTo(Vector3.zero));
            Assert.That(map.transform.rotation, Is.EqualTo(Quaternion.identity));
            Assert.That(map.transform.localScale, Is.EqualTo(Vector3.one));
            Assert.That(PrefabUtility.GetObjectOverrides(map), Is.Empty);
            Assert.That(PrefabUtility.GetAddedComponents(map), Is.Empty);
            Assert.That(PrefabUtility.GetRemovedComponents(map), Is.Empty);
            Assert.That(PrefabUtility.GetAddedGameObjects(map), Is.Empty);
            Assert.That(PrefabUtility.GetRemovedGameObjects(map), Is.Empty);
        }

        // 임시 경기장(바닥·벽·임시 거점·임시 입구)이 남아 있지 않다: 씬의 지형은 맵뿐이다.
        [Test]
        public void Level_IsOnlyTheMap()
        {
            var map = Map().transform;
            var player = Single<EmberPlayer>().transform;
            var strays = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Collider>(true))
                .Where(collider => !collider.transform.IsChildOf(map) && !collider.transform.IsChildOf(player))
                .Select(collider => collider.name)
                .ToArray();

            Assert.That(strays, Is.Empty);
            Assert.That(Single<MatchRunner>().BaseLink.transform, Is.SameAs(map.Find("Gate/Base")));
        }

        // 입구 번호 0~2 = 맵의 입구 1~3(기획서 번호). 흩기 반경은 입구 밖 공간에 맞춘 배치 데이터 값이다.
        [Test]
        public void WaveSpawner_UsesMapEntrancesInOrderWithLayoutSpread()
        {
            var map = Map().transform;
            var data = new SerializedObject(Single<WaveSpawner>());
            var entrances = data.FindProperty("entrances");
            var layout = LoadingDockLayoutFile.Load();

            Assert.That(data.FindProperty("spawnSpread").floatValue, Is.EqualTo(layout.EntranceSpawnSpread));
            Assert.That(entrances.arraySize, Is.EqualTo(layout.Entrances.Count));
            for (var i = 0; i < entrances.arraySize; i++)
            {
                var number = layout.Entrances[i].Number;
                Assert.That(entrances.GetArrayElementAtIndex(i).objectReferenceValue,
                    Is.SameAs(map.Find($"Entrances/Entrance {number}")), $"입구 {number}");
            }
        }

        // 시작과 부활 자리는 씬에 값으로 저장된다. 맵의 부활 지점이 옮겨지면 이 시험이 알려 준다.
        [Test]
        public void Player_StartsAndRevivesAtMapRevivePoint()
        {
            var revivePoint = Map().transform.Find("RevivePoint").position;
            var runner = new SerializedObject(Single<MatchRunner>());
            var player = Single<EmberPlayer>();

            Assert.That(Vector3.Distance(runner.FindProperty("playerSpawnPosition").vector3Value, revivePoint),
                Is.LessThan(PositionTolerance));
            Assert.That(Vector3.Distance(runner.FindProperty("playerRevivePoint").vector3Value, revivePoint),
                Is.LessThan(PositionTolerance));
            Assert.That(Vector3.Distance(player.transform.position, revivePoint), Is.LessThan(PositionTolerance));
            Assert.That(runner.FindProperty("playerDefinition").objectReferenceValue, Is.Not.Null);
            Assert.That(new SerializedObject(player).FindProperty("runner").objectReferenceValue,
                Is.SameAs(Single<MatchRunner>()));
        }

        [Test]
        public void MatchRound_IsValidAndHasBothEnemiesWithinPotbellyCap()
        {
            var round = AssetDatabase.LoadAssetAtPath<RoundWavesAsset>(MatchRoundPath);

            Assert.That(round, Is.Not.Null);
            Assert.That(round.Validate(), Is.Empty);
            var definition = round.ToDefinition();
            Assert.That(definition.Duration, Is.EqualTo(240f));
            var entries = definition.Waves.SelectMany(wave => wave.Entries).ToArray();
            var potbelly = entries.Where(entry => entry.EnemyId == "potbelly").Sum(entry => entry.Count);
            var lanky = entries.Where(entry => entry.EnemyId == "lanky").Sum(entry => entry.Count);
            Assert.That(lanky, Is.GreaterThan(0));
            Assert.That(potbelly, Is.GreaterThan(lanky));
            // 기획서의 배불뚝이 동시 상한 30. 스포너가 상한을 세지 않으므로 한 라운드 전체 수를 30 이하로 둔다.
            Assert.That(potbelly, Is.LessThanOrEqualTo(30));
        }

        private GameObject Map()
        {
            return Single<LevelNavMeshBaker>().gameObject;
        }

        private T Single<T>() where T : Component
        {
            var found = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();
            Assert.That(found, Has.Length.EqualTo(1), typeof(T).Name);
            return found[0];
        }
    }
}
