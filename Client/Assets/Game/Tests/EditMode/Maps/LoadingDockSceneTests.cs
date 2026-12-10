using System.Linq;
using Game.Core;
using Game.Data;
using Game.Enemies;
using Game.Hud;
using Game.MatchFlow;
using Game.MatchScene;
using Game.Maps.Editor;
using Game.Pooling;
using Game.Waves;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.Maps.Tests
{
    /// <summary>하역장 개발 씬(#54): 맵 프리팹 위에 판·웨이브·적·풀·HUD·재시작 키가 Match 씬처럼 이어져 있다.</summary>
    public class LoadingDockSceneTests
    {
        private const float PositionTolerance = 1e-3f;

        private Scene scene;
        private bool openedHere;

        [OneTimeSetUp]
        public void OpenScene()
        {
            // 이미 열어 둔 씬이면 그대로 쓰고 닫지 않는다(편집 중인 내용을 잃지 않게).
            scene = SceneManager.GetSceneByPath(LoadingDockBuilder.ScenePath);
            openedHere = !scene.isLoaded;
            if (openedHere)
            {
                scene = EditorSceneManager.OpenScene(LoadingDockBuilder.ScenePath, OpenSceneMode.Additive);
            }
        }

        [OneTimeTearDown]
        public void CloseScene()
        {
            if (openedHere && scene.IsValid())
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void Map_IsInstanceOfMapPrefab()
        {
            var surface = Single<LevelNavMeshBaker>();
            var source = PrefabUtility.GetCorrespondingObjectFromSource(surface.gameObject);

            Assert.That(source, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(source), Is.EqualTo(LoadingDockBuilder.MapPrefabPath));
        }

        [Test]
        public void WaveSpawner_UsesRunnerPoolAndMapEntrancesInOrder()
        {
            var runner = Single<MatchRunner>();
            var data = new SerializedObject(Single<WaveSpawner>());

            Assert.That(data.FindProperty("runner").objectReferenceValue, Is.SameAs(runner));
            Assert.That(data.FindProperty("pool").objectReferenceValue, Is.SameAs(Single<PoolService>()));
            Assert.That(data.FindProperty("spawnSpread").floatValue, Is.EqualTo(LoadingDockLayout.EntranceSpawnSpread),
                "흩기 반경은 배치 데이터(프리팹 스폰 테스트가 쓰는 값)와 같다.");
            var entrances = data.FindProperty("entrances");
            Assert.That(entrances.arraySize, Is.EqualTo(LoadingDockLayout.Entrances.Length));
            for (var i = 0; i < entrances.arraySize; i++)
            {
                var layout = LoadingDockLayout.Entrances[i];
                var entrance = (Transform)entrances.GetArrayElementAtIndex(i).objectReferenceValue;
                Assert.That(entrance, Is.Not.Null, $"입구 {layout.Number}");
                var expected = LoadingDockLayout.ToUnity(LoadingDockLayout.EntranceSpawnX, layout.CenterY, layout.Floor);
                Assert.That(Vector3.Distance(entrance.position, expected), Is.LessThan(PositionTolerance), $"입구 {layout.Number}");
            }
        }

        [Test]
        public void Round_IsDevAssetThatUsesEveryEntrance()
        {
            var round = (RoundWavesAsset)new SerializedObject(Single<WaveSpawner>()).FindProperty("round").objectReferenceValue;

            Assert.That(round, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(round), Is.EqualTo(LoadingDockBuilder.RoundPath));
            Assert.That(round.Validate(), Is.Empty);
            Assert.That(round.EntranceCount, Is.EqualTo(LoadingDockLayout.Entrances.Length));

            // 표시(AllEntrances)가 아니라 실제로 펼친 스폰 일정에 입구 번호가 모두 나온다.
            var used = WaveSchedule.Build(round.ToDefinition()).Select(spawn => spawn.Entrance).Distinct().OrderBy(i => i);
            Assert.That(used, Is.EqualTo(Enumerable.Range(0, LoadingDockLayout.Entrances.Length)));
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
        public void NavMeshSurface_IsBakedOnStartAndCollectsMapWithBase()
        {
            var surface = Single<LevelNavMeshBaker>().Surface;

            Assert.That(surface, Is.Not.Null);
            Assert.That(Single<MatchRunner>().BaseLink.transform.IsChildOf(surface.transform), Is.True);
            Assert.That(Single<EmberPlayer>().transform.IsChildOf(surface.transform), Is.False);
        }

        [Test]
        public void Player_StartsAndRevivesInRespawnZoneOn2F()
        {
            var runner = new SerializedObject(Single<MatchRunner>());
            var expected = LoadingDockLayout.ToUnity(LoadingDockLayout.RespawnX, LoadingDockLayout.RespawnY,
                LoadingDockLayout.Floor2);

            Assert.That(Vector3.Distance(runner.FindProperty("playerSpawnPosition").vector3Value, expected),
                Is.LessThan(PositionTolerance));
            Assert.That(Vector3.Distance(runner.FindProperty("playerRevivePoint").vector3Value, expected),
                Is.LessThan(PositionTolerance));
            Assert.That(runner.FindProperty("playerDefinition").objectReferenceValue, Is.Not.Null);
            var player = Single<EmberPlayer>();
            Assert.That(new SerializedObject(player).FindProperty("runner").objectReferenceValue,
                Is.SameAs(Single<MatchRunner>()));
        }

        [Test]
        public void RestartInputAndHud_PointAtRunnerAndSpawner()
        {
            var runner = Single<MatchRunner>();

            Assert.That(new SerializedObject(Single<MatchRestartInput>()).FindProperty("runner").objectReferenceValue,
                Is.SameAs(runner));
            var hud = new SerializedObject(Single<MatchHud>());
            Assert.That(hud.FindProperty("matchRunner").objectReferenceValue, Is.SameAs(runner));
            Assert.That(hud.FindProperty("waveSpawner").objectReferenceValue, Is.SameAs(Single<WaveSpawner>()));
        }

        [Test]
        public void Scene_IsNotInBuildList()
        {
            Assert.That(EditorBuildSettings.scenes.Select(entry => entry.path), Has.No.Member(LoadingDockBuilder.ScenePath));
        }

        private T Single<T>() where T : Component
        {
            var found = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();
            Assert.That(found, Has.Length.EqualTo(1), typeof(T).Name);
            return found[0];
        }
    }
}
