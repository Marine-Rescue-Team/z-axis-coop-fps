using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Game.Core;
using Game.Data;
using Game.MatchFlow;
using Game.Pooling;
using Game.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Game.Waves.Tests
{
    public class WaveSpawnerTests
    {
        private readonly List<Object> objects = new List<Object>();
        private readonly List<UnitLink> spawned = new List<UnitLink>();
        private MatchRunner matchRunner;
        private WaveSpawner spawner;
        private RoundWavesAsset round;
        private EnemyTypeAsset enemy;
        private UnitDefinitionAsset unit;
        private Transform[] entrances;

        [SetUp]
        public void SetUp()
        {
            matchRunner = NewObject("MatchRunner").AddComponent<MatchRunner>();
            var pool = NewObject("Pool").AddComponent<PoolService>();
            spawner = NewObject("WaveSpawner").AddComponent<WaveSpawner>();
            entrances = new Transform[3];
            for (var index = 0; index < entrances.Length; index++)
            {
                var entrance = NewObject($"Entrance {index}").transform;
                entrance.position = new Vector3(4f, 0f, index * 3f);
                entrances[index] = entrance;
            }

            var prefab = NewObject("Enemy");
            prefab.AddComponent<CharacterController>();
            prefab.AddComponent<UnitMotorDriver>();
            prefab.AddComponent<UnitLink>();
            unit = NewAsset<UnitDefinitionAsset>();
            SetRemoveOnDowned(true);
            enemy = CreateEnemy("enemy", prefab);
            round = NewAsset<RoundWavesAsset>();

            var serialized = new SerializedObject(spawner);
            serialized.FindProperty("runner").objectReferenceValue = matchRunner;
            serialized.FindProperty("pool").objectReferenceValue = pool;
            serialized.FindProperty("round").objectReferenceValue = round;
            serialized.FindProperty("spawnSpread").floatValue = 0f;
            var entrancesProperty = serialized.FindProperty("entrances");
            entrancesProperty.arraySize = entrances.Length;
            for (var index = 0; index < entrances.Length; index++)
            {
                entrancesProperty.GetArrayElementAtIndex(index).objectReferenceValue = entrances[index];
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            spawner.EnemySpawned += (_, link, _) =>
            {
                spawned.Add(link);
                objects.Add(link.gameObject);
            };
        }

        [TearDown]
        public void TearDown()
        {
            if (spawner != null)
            {
                Object.DestroyImmediate(spawner.gameObject);
            }

            for (var index = objects.Count - 1; index >= 0; index--)
            {
                if (objects[index] != null)
                {
                    Object.DestroyImmediate(objects[index]);
                }
            }

            objects.Clear();
            spawned.Clear();
        }

        [Test]
        public void Tick_UsesAllEntrancesAndBindsBeforeNotification()
        {
            SetWave((enemy, WaveSpawnEntry.AllEntrances, 3, 0f));
            var notified = new List<EnemyTypeAsset>();
            spawner.EnemySpawned += (source, link, type) =>
            {
                Assert.That(source, Is.SameAs(spawner));
                Assert.That(link.Unit.Team, Is.EqualTo(Team.Enemy));
                Assert.That(matchRunner.Current.Registry.TryGet(link.Unit.Id, out var registered), Is.True);
                Assert.That(registered, Is.SameAs(link.Unit));
                Assert.That(source.AliveEnemyCount, Is.EqualTo(notified.Count + 1));
                notified.Add(type);
            };

            StartMatch();
            spawner.Tick(0.1f);

            Assert.That(notified, Is.EqualTo(new[] { enemy, enemy, enemy }));
            for (var index = 0; index < entrances.Length; index++)
            {
                Assert.That(spawned[index].transform.position, Is.EqualTo(entrances[index].position));
                Assert.That(spawned[index].Unit.Position, Is.EqualTo(entrances[index].position.ToNumerics()));
                Assert.That(spawned[index].Unit.Definition, Is.SameAs(spawned[0].Unit.Definition));
            }
        }

        [Test]
        public void Attach_FindsExistingMatchAndTickStopsAfterLoss()
        {
            SetWave((enemy, 0, 2, 1f));
            matchRunner.Restart();
            Assert.That(spawner.Runner, Is.Null);

            spawner.Attach(matchRunner);
            spawner.Tick(0.1f);
            var gate = matchRunner.Current.Base;
            gate.TakeDamage(new DamageInfo(gate.MaxDurability, DamageKind.NormalAttack));
            spawner.Tick(10f);

            Assert.That(spawned.Count, Is.EqualTo(1));
            Assert.That(spawner.Runner.Elapsed, Is.EqualTo(0.1f));
        }

        [Test]
        public void RemovedEnemy_UnbindsAndReturnsToPoolForNextSpawn()
        {
            SetWave((enemy, 0, 2, 1f));
            StartMatch();
            spawner.Tick(0.1f);
            var link = spawned[0];
            var firstUnit = link.Unit;

            firstUnit.TakeDamage(new DamageInfo(firstUnit.MaxHealth, DamageKind.NormalAttack));

            Assert.That(firstUnit.IsRemoved, Is.True);
            Assert.That(link.Unit, Is.Null);
            Assert.That(link.gameObject.activeSelf, Is.False);
            Assert.That(spawner.AliveEnemyCount, Is.Zero);

            spawner.Tick(1f);

            Assert.That(spawned[1], Is.SameAs(link));
            Assert.That(link.gameObject.activeSelf, Is.True);
            Assert.That(link.Unit, Is.Not.SameAs(firstUnit));
            Assert.That(link.Unit.Definition, Is.SameAs(firstUnit.Definition));
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(1));
        }

        [Test]
        public void Restart_ReleasesPreviousEnemiesAndRaisesRunnerChanged()
        {
            SetWave((enemy, 0, 3, 1f));
            var notified = new List<WaveRunner>();
            spawner.RunnerChanged += source => notified.Add(source.Runner);
            StartMatch();
            spawner.Tick(1.1f);
            var previousMatch = matchRunner.Current;
            var previousRunner = spawner.Runner;
            var firstLink = spawned[0];
            var secondLink = spawned[1];

            matchRunner.Restart();
            previousRunner.Tick(10f);

            Assert.That(notified, Is.EqualTo(new[] { previousRunner, spawner.Runner }));
            Assert.That(spawner.Runner, Is.Not.SameAs(previousRunner));
            Assert.That(spawner.Runner.Elapsed, Is.Zero);
            Assert.That(spawned.Count, Is.EqualTo(2));
            Assert.That(firstLink.Unit, Is.Null);
            Assert.That(secondLink.Unit, Is.Null);
            Assert.That(firstLink.gameObject.activeSelf, Is.False);
            Assert.That(secondLink.gameObject.activeSelf, Is.False);
            Assert.That(previousMatch.Registry.CountAlive(Team.Enemy), Is.Zero);
            Assert.That(spawner.AliveEnemyCount, Is.Zero);

            spawner.Tick(0.1f);

            Assert.That(spawned[2], Is.EqualTo(firstLink).Or.EqualTo(secondLink));
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(1));
        }

        [Test]
        public void RestartDuringSpawn_StopsDispatchingEnemiesFromOldRunner()
        {
            SetWave((enemy, 0, 3, 0f));
            StartMatch();
            spawner.EnemySpawned += (_, _, _) =>
            {
                if (spawned.Count == 1)
                {
                    matchRunner.Restart();
                }
            };

            spawner.Tick(1f);

            Assert.That(spawned.Count, Is.EqualTo(1));
            Assert.That(spawner.AliveEnemyCount, Is.Zero);
            Assert.That(spawner.Runner.SpawnedCount, Is.Zero);

            spawner.Tick(1f);

            Assert.That(spawned.Count, Is.EqualTo(4));
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(3));
        }

        [Test]
        public void Restart_WhenUnboundListenerThrows_ReleasesAllEnemies()
        {
            SetWave((enemy, 0, 2, 0f));
            StartMatch();
            spawner.Tick(0.1f);
            var previousMatch = matchRunner.Current;
            spawned[0].Unbound += _ => throw new InvalidOperationException("연결 해제 테스트 예외");
            LogAssert.Expect(LogType.Exception, new Regex("연결 해제 테스트 예외"));

            matchRunner.Restart();

            Assert.That(previousMatch.Registry.CountAlive(Team.Enemy), Is.Zero);
            Assert.That(spawner.Runner.Elapsed, Is.Zero);
            foreach (var link in spawned)
            {
                Assert.That(link.Unit, Is.Null);
                Assert.That(link.gameObject.activeSelf, Is.False);
            }

            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void SpawnSpread_IsDeterministicAcrossRestarts()
        {
            SetWave((enemy, 0, 2, 0f));
            var serialized = new SerializedObject(spawner);
            serialized.FindProperty("spawnSpread").floatValue = 2f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            StartMatch();
            spawner.Tick(0.1f);
            var first = spawned[0].transform.position;
            var second = spawned[1].transform.position;

            matchRunner.Restart();
            spawner.Tick(0.1f);

            Assert.That(first, Is.Not.EqualTo(second));
            Assert.That(Vector3.Distance(first, entrances[0].position), Is.EqualTo(2f).Within(0.001f));
            Assert.That(spawned[2].transform.position, Is.EqualTo(first));
            Assert.That(spawned[3].transform.position, Is.EqualTo(second));
        }

        [Test]
        public void MissingEntranceOrPrefab_SkipsOnlyThoseSpawns()
        {
            var missing = CreateEnemy("missing", null);
            var serialized = new SerializedObject(spawner);
            serialized.FindProperty("entrances").GetArrayElementAtIndex(1).objectReferenceValue = null;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            SetWave((enemy, 1, 2, 0f), (missing, 0, 2, 0f), (enemy, 2, 1, 0f));
            LogAssert.Expect(LogType.Warning, "WaveSpawner: 입구 1번이 비어 있다.");
            LogAssert.Expect(LogType.Warning, "WaveSpawner: 적 'missing'의 프리팹이 비어 있다.");

            StartMatch();
            spawner.Tick(0.1f);

            Assert.That(spawner.Runner.SpawnedCount, Is.EqualTo(5));
            Assert.That(spawned.Count, Is.EqualTo(1));
            Assert.That(spawned[0].transform.position, Is.EqualTo(entrances[2].position));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void WithoutRemoveOnDowned_LogsAndKeepsDownedEnemy()
        {
            SetRemoveOnDowned(false);
            SetWave((enemy, 0, 2, 0f));
            LogAssert.Expect(LogType.Warning, "WaveSpawner: 적 'enemy'는 RemoveOnDowned가 꺼져 있어 쓰러진 채 남는다.");
            StartMatch();
            spawner.Tick(0.1f);
            var link = spawned[0];

            link.Unit.TakeDamage(new DamageInfo(link.Unit.MaxHealth, DamageKind.NormalAttack));

            Assert.That(link.Unit.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(link.gameObject.activeSelf, Is.True);
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(1));
            LogAssert.NoUnexpectedReceived();
        }

        private void StartMatch()
        {
            spawner.Attach(matchRunner);
            matchRunner.Restart();
        }

        private void SetWave(params (EnemyTypeAsset Enemy, int Entrance, int Count, float Interval)[] entries)
        {
            var serialized = new SerializedObject(round);
            var waves = serialized.FindProperty("waves");
            waves.arraySize = 1;
            var wave = waves.GetArrayElementAtIndex(0);
            wave.FindPropertyRelative("startTime").floatValue = 0f;
            var entriesProperty = wave.FindPropertyRelative("entries");
            entriesProperty.arraySize = entries.Length;
            for (var index = 0; index < entries.Length; index++)
            {
                var entry = entriesProperty.GetArrayElementAtIndex(index);
                entry.FindPropertyRelative("enemy").objectReferenceValue = entries[index].Enemy;
                entry.FindPropertyRelative("entrance").intValue = entries[index].Entrance;
                entry.FindPropertyRelative("count").intValue = entries[index].Count;
                entry.FindPropertyRelative("interval").floatValue = entries[index].Interval;
                entry.FindPropertyRelative("startDelay").floatValue = 0f;
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private EnemyTypeAsset CreateEnemy(string id, GameObject source)
        {
            var type = NewAsset<EnemyTypeAsset>();
            var serialized = new SerializedObject(type);
            serialized.FindProperty("id").stringValue = id;
            serialized.FindProperty("prefab").objectReferenceValue = source;
            serialized.FindProperty("unit").objectReferenceValue = unit;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return type;
        }

        private void SetRemoveOnDowned(bool value)
        {
            var serialized = new SerializedObject(unit);
            serialized.FindProperty("removeOnDowned").boolValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private GameObject NewObject(string name)
        {
            var gameObject = new GameObject(name);
            objects.Add(gameObject);
            return gameObject;
        }

        private T NewAsset<T>() where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            objects.Add(asset);
            return asset;
        }
    }
}
