using System.Collections.Generic;
using System.Text.RegularExpressions;
using Game.Data;
using Game.Enemies;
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
    public class WaveEnemyInitializerTests
    {
        private const string MissingAttackWarning = "WaveEnemyInitializer: 적 'potbelly'의 공격 데이터가 비어 있다.";

        private static readonly Regex InvalidAttackWarning =
            new Regex("^WaveEnemyInitializer: 적 'potbelly'의 공격 수치를 읽을 수 없다");

        private readonly List<Object> objects = new List<Object>();
        private readonly List<UnitLink> spawned = new List<UnitLink>();
        private MatchRunner matchRunner;
        private WaveSpawner spawner;
        private WaveEnemyInitializer initializer;
        private EnemyContext context;
        private RoundWavesAsset round;
        private EnemyTypeAsset enemy;
        private AttackDefinitionAsset attack;

        [SetUp]
        public void SetUp()
        {
            matchRunner = NewObject("MatchRunner").AddComponent<MatchRunner>();
            var pool = NewObject("Pool").AddComponent<PoolService>();
            spawner = NewObject("WaveSpawner").AddComponent<WaveSpawner>();
            context = NewObject("EnemyContext").AddComponent<EnemyContext>();
            initializer = NewObject("WaveEnemyInitializer").AddComponent<WaveEnemyInitializer>();

            var entrances = new Transform[3];
            for (var index = 0; index < entrances.Length; index++)
            {
                entrances[index] = NewObject($"Entrance {index}").transform;
                entrances[index].position = new Vector3(4f, 0f, index * 3f);
            }

            var unit = NewAsset<UnitDefinitionAsset>();
            var unitData = new SerializedObject(unit);
            unitData.FindProperty("removeOnDowned").boolValue = true;
            unitData.ApplyModifiedPropertiesWithoutUndo();

            attack = NewAsset<AttackDefinitionAsset>();
            var attackData = new SerializedObject(attack);
            attackData.FindProperty("damage").intValue = 20;
            attackData.FindProperty("fireInterval").floatValue = 2f;
            attackData.FindProperty("range").floatValue = 1.6f;
            attackData.FindProperty("magazineSize").intValue = 0;
            attackData.FindProperty("reloadTime").floatValue = 0f;
            attackData.ApplyModifiedPropertiesWithoutUndo();

            enemy = NewAsset<EnemyTypeAsset>();
            var enemyData = new SerializedObject(enemy);
            enemyData.FindProperty("id").stringValue = "potbelly";
            enemyData.FindProperty("unit").objectReferenceValue = unit;
            enemyData.FindProperty("prefab").objectReferenceValue = CreateEnemyPrefab(withDriver: true);
            enemyData.FindProperty("attack").objectReferenceValue = attack;
            enemyData.FindProperty("gateArrivalDelay").floatValue = 1.5f;
            enemyData.ApplyModifiedPropertiesWithoutUndo();

            round = NewAsset<RoundWavesAsset>();
            var spawnerData = new SerializedObject(spawner);
            spawnerData.FindProperty("runner").objectReferenceValue = matchRunner;
            spawnerData.FindProperty("pool").objectReferenceValue = pool;
            spawnerData.FindProperty("round").objectReferenceValue = round;
            spawnerData.FindProperty("spawnSpread").floatValue = 0f;
            var entrancesProperty = spawnerData.FindProperty("entrances");
            entrancesProperty.arraySize = entrances.Length;
            for (var index = 0; index < entrances.Length; index++)
            {
                entrancesProperty.GetArrayElementAtIndex(index).objectReferenceValue = entrances[index];
            }

            spawnerData.ApplyModifiedPropertiesWithoutUndo();
            spawner.EnemySpawned += (_, link, _) =>
            {
                spawned.Add(link);
                objects.Add(link.gameObject);
            };
        }

        [TearDown]
        public void TearDown()
        {
            if (initializer != null)
            {
                initializer.Detach();
            }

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

        // ---- 적 초기화 ----

        [Test]
        public void SpawnedGateAttacker_IsInitializedWithEnemyTypeValues()
        {
            SetWave(1);
            initializer.Attach(spawner, matchRunner, context);
            StartMatch();

            spawner.Tick(0.1f);

            Assert.That(spawned, Has.Count.EqualTo(1));
            var driver = spawned[0].GetComponent<GateAttackerDriver>();
            Assert.That(driver.Context, Is.SameAs(context));
            Assert.That(driver.Brain, Is.Not.Null);
            Assert.That(driver.Brain.Owner, Is.SameAs(spawned[0].Unit));
            Assert.That(driver.Brain.Attack.Definition.Damage, Is.EqualTo(20));
            Assert.That(driver.Brain.Attack.Definition.FireInterval, Is.EqualTo(2f));
            Assert.That(driver.Brain.Attack.Definition.Range, Is.EqualTo(1.6f));
            Assert.That(driver.Brain.Attack.Definition.MagazineSize, Is.Zero);
            Assert.That(driver.Brain.Settings.ArrivalDelay, Is.EqualTo(1.5f));
        }

        [Test]
        public void SameEnemyType_SharesOneAttackDefinition()
        {
            SetWave(2);
            initializer.Attach(spawner, matchRunner, context);
            StartMatch();

            spawner.Tick(0.1f);

            Assert.That(spawned, Has.Count.EqualTo(2));
            var first = spawned[0].GetComponent<GateAttackerDriver>().Brain;
            var second = spawned[1].GetComponent<GateAttackerDriver>().Brain;
            Assert.That(first, Is.Not.SameAs(second));
            Assert.That(first.Attack, Is.Not.SameAs(second.Attack));
            Assert.That(first.Attack.Definition, Is.SameAs(second.Attack.Definition));
            Assert.That(first.Settings, Is.SameAs(second.Settings));
        }

        [Test]
        public void EnemyWithoutGateAttackerDriver_IsLeftAlone()
        {
            SetPrefab(CreateEnemyPrefab(withDriver: false));
            SetWave(1);
            initializer.Attach(spawner, matchRunner, context);
            StartMatch();

            spawner.Tick(0.1f);

            Assert.That(spawned, Has.Count.EqualTo(1));
            Assert.That(spawned[0].GetComponent<GateAttackerDriver>(), Is.Null);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void MissingAttackAsset_WarnsOnceAndDoesNotInitialize()
        {
            SetAttack(null);
            SetWave(2);
            initializer.Attach(spawner, matchRunner, context);
            StartMatch();
            LogAssert.Expect(LogType.Warning, MissingAttackWarning);

            spawner.Tick(0.1f);

            Assert.That(spawned, Has.Count.EqualTo(2));
            Assert.That(spawned[0].GetComponent<GateAttackerDriver>().Brain, Is.Null);
            Assert.That(spawned[1].GetComponent<GateAttackerDriver>().Brain, Is.Null);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void InvalidAttackValues_WarnsOnceAndDoesNotInitialize()
        {
            var attackData = new SerializedObject(attack);
            attackData.FindProperty("damage").intValue = 0;
            attackData.ApplyModifiedPropertiesWithoutUndo();
            SetWave(2);
            initializer.Attach(spawner, matchRunner, context);
            StartMatch();
            LogAssert.Expect(LogType.Warning, InvalidAttackWarning);

            spawner.Tick(0.1f);

            Assert.That(spawned, Has.Count.EqualTo(2));
            Assert.That(spawned[0].GetComponent<GateAttackerDriver>().Brain, Is.Null);
            Assert.That(spawned[1].GetComponent<GateAttackerDriver>().Brain, Is.Null);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void InvalidArrivalDelay_WarnsOnceAndDoesNotInitialize()
        {
            var enemyData = new SerializedObject(enemy);
            enemyData.FindProperty("gateArrivalDelay").floatValue = -1f;
            enemyData.ApplyModifiedPropertiesWithoutUndo();
            SetWave(2);
            initializer.Attach(spawner, matchRunner, context);
            StartMatch();
            LogAssert.Expect(LogType.Warning, InvalidAttackWarning);

            spawner.Tick(0.1f);

            Assert.That(spawned[0].GetComponent<GateAttackerDriver>().Brain, Is.Null);
            Assert.That(spawned[1].GetComponent<GateAttackerDriver>().Brain, Is.Null);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void MissingContext_WarnsOnceAndDoesNotInitialize()
        {
            SetWave(2);
            LogAssert.Expect(LogType.Warning, "WaveEnemyInitializer: EnemyContext가 비어 있다.");
            initializer.Attach(spawner, matchRunner, null);
            StartMatch();

            spawner.Tick(0.1f);

            Assert.That(spawned, Has.Count.EqualTo(2));
            Assert.That(spawned[0].GetComponent<GateAttackerDriver>().Brain, Is.Null);
            LogAssert.NoUnexpectedReceived();
        }

        // ---- 판마다 유닛 목록 ----

        [Test]
        public void NewMatch_ReplacesContextRegistry()
        {
            SetWave(1);
            initializer.Attach(spawner, matchRunner, context);
            Assert.That(context.Registry, Is.Null);

            StartMatch();
            var first = matchRunner.Current.Registry;
            Assert.That(context.Registry, Is.SameAs(first));

            matchRunner.Restart();

            Assert.That(context.Registry, Is.SameAs(matchRunner.Current.Registry));
            Assert.That(context.Registry, Is.Not.SameAs(first));
        }

        [Test]
        public void AttachAfterMatchStarted_UsesCurrentRegistry()
        {
            SetWave(1);
            StartMatch();

            initializer.Attach(spawner, matchRunner, context);

            Assert.That(context.Registry, Is.SameAs(matchRunner.Current.Registry));
        }

        [Test]
        public void Detach_StopsInitializingAndFollowingMatches()
        {
            SetWave(1);
            initializer.Attach(spawner, matchRunner, context);
            StartMatch();
            var registry = context.Registry;

            initializer.Detach();
            matchRunner.Restart();
            spawner.Tick(0.1f);

            Assert.That(context.Registry, Is.SameAs(registry));
            Assert.That(spawned, Has.Count.EqualTo(1));
            Assert.That(spawned[0].GetComponent<GateAttackerDriver>().Brain, Is.Null);
        }

        [Test]
        public void AttachAgain_ThenDetach_StopsListeningCompletely()
        {
            SetWave(1);
            initializer.Attach(spawner, matchRunner, context);
            initializer.Attach(spawner, matchRunner, context);
            initializer.Detach();
            StartMatch();

            spawner.Tick(0.1f);

            // 두 번 붙였어도 구독은 하나뿐이라 한 번 떼면 더는 초기화하지 않는다.
            Assert.That(context.Registry, Is.Null);
            Assert.That(spawned[0].GetComponent<GateAttackerDriver>().Brain, Is.Null);
        }

        private void StartMatch()
        {
            spawner.Attach(matchRunner);
            matchRunner.Restart();
        }

        private void SetWave(int count)
        {
            var serialized = new SerializedObject(round);
            var waves = serialized.FindProperty("waves");
            waves.arraySize = 1;
            var wave = waves.GetArrayElementAtIndex(0);
            wave.FindPropertyRelative("startTime").floatValue = 0f;
            var entries = wave.FindPropertyRelative("entries");
            entries.arraySize = 1;
            var entry = entries.GetArrayElementAtIndex(0);
            entry.FindPropertyRelative("enemy").objectReferenceValue = enemy;
            entry.FindPropertyRelative("entrance").intValue = 0;
            entry.FindPropertyRelative("count").intValue = count;
            entry.FindPropertyRelative("interval").floatValue = 0f;
            entry.FindPropertyRelative("startDelay").floatValue = 0f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private void SetAttack(AttackDefinitionAsset value)
        {
            var serialized = new SerializedObject(enemy);
            serialized.FindProperty("attack").objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private void SetPrefab(GameObject value)
        {
            var serialized = new SerializedObject(enemy);
            serialized.FindProperty("prefab").objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private GameObject CreateEnemyPrefab(bool withDriver)
        {
            var prefab = NewObject(withDriver ? "Potbelly" : "Plain Enemy");
            prefab.AddComponent<CharacterController>();
            prefab.AddComponent<UnitMotorDriver>();
            prefab.AddComponent<UnitLink>();
            if (withDriver)
            {
                prefab.AddComponent<EnemyNavigator>();
                prefab.AddComponent<GateAttackerDriver>();
            }

            return prefab;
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
