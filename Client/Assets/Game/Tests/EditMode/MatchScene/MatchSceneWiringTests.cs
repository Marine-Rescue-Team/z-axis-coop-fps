using System.Linq;
using Game.Data;
using Game.Enemies;
using Game.Hud;
using Game.MatchFlow;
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
    /// <summary>한 판 씬(#114): 적·웨이브·풀·NavMesh·재시작 키·최소 HUD(#166)가 이어져 있고, 개발 씬의 웨이브 데이터를 쓰지 않는다.</summary>
    public class MatchSceneWiringTests
    {
        private const string MatchScenePath = "Assets/Game/Scenes/Match/Match.unity";
        private const string MatchRoundPath = "Assets/Game/Data/Waves/MatchRound1.asset";
        private const string HudPrefabPath = "Assets/Game/Prefabs/UI/MatchHud.prefab";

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

        [Test]
        public void WaveSpawner_UsesMatchRoundAsset_NotDevSceneAsset()
        {
            var round = (RoundWavesAsset)new SerializedObject(Single<WaveSpawner>()).FindProperty("round").objectReferenceValue;

            Assert.That(round, Is.Not.Null);
            var path = AssetDatabase.GetAssetPath(round);
            Assert.That(path, Is.EqualTo(MatchRoundPath));
            Assert.That(path, Does.Not.StartWith("Assets/Game/Scenes/Dev/"));
            Assert.That(round.EntranceCount, Is.EqualTo(3));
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

        // 최소 HUD(#36)를 붙인다(#166). HUD는 그릴 때마다 MatchRunner와 WaveSpawner의 지금 값을 읽으므로
        // 이 둘에 이어져 있으면 재시작한 판의 값도 따라간다(Game.Hud.Tests의 Read_AfterRestart_*).
        [Test]
        public void Hud_IsPrefabInstanceWiredToRunnerAndSpawner()
        {
            var hud = Single<MatchHud>();
            var data = new SerializedObject(hud);

            Assert.That(hud.isActiveAndEnabled, Is.True);
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(hud.gameObject), Is.EqualTo(HudPrefabPath));
            Assert.That(data.FindProperty("matchRunner").objectReferenceValue, Is.SameAs(Single<MatchRunner>()));
            Assert.That(data.FindProperty("waveSpawner").objectReferenceValue, Is.SameAs(Single<WaveSpawner>()));
        }

        // HUD의 모양과 배치는 프리팹(클라 2)의 것을 그대로 쓴다. 씬에서 덮어쓰는 것은 두 참조뿐이다.
        [Test]
        public void Hud_OverridesOnlyReferences()
        {
            var hud = Single<MatchHud>();
            var overridden = PrefabUtility.GetPropertyModifications(hud.gameObject)
                .Where(modification => modification.target is MatchHud)
                .Select(modification => modification.propertyPath)
                .ToArray();

            Assert.That(overridden, Is.EquivalentTo(new[] { "matchRunner", "waveSpawner" }));
        }

        [Test]
        public void Layout_EntrancesFaceBaseFromOppositeWall()
        {
            var runner = Single<MatchRunner>();
            var entrances = new SerializedObject(Single<WaveSpawner>()).FindProperty("entrances");
            var baseZ = runner.BaseLink.transform.position.z;
            var playerZ = new SerializedObject(runner).FindProperty("playerSpawnPosition").vector3Value.z;

            Assert.That(playerZ, Is.GreaterThan(baseZ));
            var xs = new float[entrances.arraySize];
            for (var i = 0; i < entrances.arraySize; i++)
            {
                var entrance = (Transform)entrances.GetArrayElementAtIndex(i).objectReferenceValue;
                Assert.That(entrance.position.z, Is.GreaterThan(playerZ), $"입구 {i}");
                xs[i] = entrance.position.x;
            }

            Assert.That(xs.Distinct().Count(), Is.EqualTo(xs.Length));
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

        private T Single<T>() where T : Component
        {
            var found = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();
            Assert.That(found, Has.Length.EqualTo(1), typeof(T).Name);
            return found[0];
        }
    }
}
