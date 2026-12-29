using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Game.Core;
using Game.Data;
using Game.Enemies;
using Game.MatchFlow;
using Game.Pooling;
using Game.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using NumericsVector3 = System.Numerics.Vector3;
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
        private Transform[] entrances;
        private MatchRunner matchRunner;
        private PoolService pool;
        private WaveSpawner spawner;
        private WaveEnemyInitializer initializer;
        private EnemyContext context;
        private RoundWavesAsset round;
        private UnitDefinitionAsset unit;
        private EnemyTypeAsset enemy;
        private AttackDefinitionAsset attack;

        [SetUp]
        public void SetUp()
        {
            matchRunner = NewObject("MatchRunner").AddComponent<MatchRunner>();
            pool = NewObject("Pool").AddComponent<PoolService>();
            spawner = NewObject("WaveSpawner").AddComponent<WaveSpawner>();
            context = NewObject("EnemyContext").AddComponent<EnemyContext>();
            initializer = NewObject("WaveEnemyInitializer").AddComponent<WaveEnemyInitializer>();

            entrances = new Transform[3];
            for (var index = 0; index < entrances.Length; index++)
            {
                entrances[index] = NewObject($"Entrance {index}").transform;
                entrances[index].position = new Vector3(4f, 0f, index * 3f);
            }

            unit = NewAsset<UnitDefinitionAsset>();
            var unitData = new SerializedObject(unit);
            unitData.FindProperty("removeOnDowned").boolValue = true;
            unitData.ApplyModifiedPropertiesWithoutUndo();

            attack = CreateAttack(20);
            enemy = CreateEnemyType("potbelly", attack, CreateEnemyPrefab(withDriver: true));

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

            if (pool != null)
            {
                pool.DespawnAll();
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

            // EditMode에서는 OnDestroy가 불리지 않아 MatchRunner가 MatchViews에 넣은 뷰가 남는다. 다음 테스트로 새지 않게 비운다.
            MatchViews.Clear();
        }

        // ---- 진입 경로(#362) ----

        [Test]
        public void SpawnedGateAttacker_FollowsTheRouteOfItsEntrance_AndSummonedOnesDoNot()
        {
            SetWave(1);
            // 거점은 앞쪽(+Z)이다. 입구마다 다른 쪽으로 보내 어느 입구의 경로를 받았는지 가린다.
            var ways = new[] { Vector3.left, Vector3.back, Vector3.right };
            for (var i = 0; i < entrances.Length; i++)
            {
                entrances[i].gameObject.AddComponent<EntranceRoute>().SetWorldPoints(new[] { entrances[i].position + ways[i] * 50f });
            }

            var gate = NewObject("Gate").AddComponent<GateLink>();
            gate.Bind(new Gate(Team.Player, 1000));
            context.SetGate(gate, gate.gameObject.AddComponent<BoxCollider>());
            initializer.Attach(spawner, matchRunner, context);
            StartMatch();
            spawner.Tick(0.1f);

            var unitFromEntrance = spawned[0].Unit;
            Assert.That(spawner.RouteOf(unitFromEntrance), Is.Not.Null);
            var driver = spawned[0].GetComponent<GateAttackerDriver>();
            var from = entrances.OrderBy(entrance => Vector3.Distance(entrance.position, driver.transform.position)).First();
            driver.transform.position = from.position;
            driver.Step(0.1f, from.position + new Vector3(0f, 0f, 50f));
            var way = ways[System.Array.IndexOf(entrances, from)];
            Assert.That(driver.LastIntent.Direction.X, Is.EqualTo(way.x).Within(1e-4f));
            Assert.That(driver.LastIntent.Direction.Z, Is.EqualTo(way.z).Within(1e-4f));

            var summoned = spawner.Summon(enemy, new Vector3(500f, 0f, 500f), Quaternion.identity);
            Assert.That(summoned, Is.Not.Null);
            Assert.That(spawner.RouteOf(summoned), Is.Null);

            unitFromEntrance.Remove();
            Assert.That(spawner.RouteOf(unitFromEntrance), Is.Null, "사라진 적의 경로를 붙들고 있지 않는다");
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
        public void SpawnedRangedHarassers_UseEnemyTypeSettingsCachedAttackAndProjectilePool()
        {
            var projectilePrefab = ConfigureRangedEnemy();
            SetWave(2, interval: 1f);
            initializer.Attach(spawner, matchRunner, context, pool);
            StartMatch();

            spawner.Tick(0.1f);
            Assert.That(spawned, Has.Count.EqualTo(1));

            // 같은 적 종류의 다음 스폰은 에셋을 다시 읽지 않고 첫 스폰의 공격 정의를 사용한다.
            SetAttackRange(1f);
            spawner.Tick(1f);

            Assert.That(spawned, Has.Count.EqualTo(2));
            var first = spawned[0].GetComponent<RangedHarasserDriver>();
            var second = spawned[1].GetComponent<RangedHarasserDriver>();
            Assert.That(first.Context, Is.SameAs(context));
            Assert.That(second.Context, Is.SameAs(context));
            Assert.That(first.Brain, Is.Not.Null);
            Assert.That(second.Brain, Is.Not.Null);
            Assert.That(first.Brain, Is.Not.SameAs(second.Brain));

            // 각 적은 에셋의 유지 거리 안에서 서서 겨눈 뒤, 제각기 첫 투척을 한다.
            var target = spawned[0].Unit.Position + new NumericsVector3(11f, 0f, 0f);
            foreach (var brain in new[] { first.Brain, second.Brain })
            {
                Assert.That(brain.Tick(0.1f, target).State, Is.EqualTo(RangedHarasserState.Hold));
                Assert.That(brain.Tick(1f, target).State, Is.EqualTo(RangedHarasserState.Hold));
            }

            var stats = new List<PoolStats>();
            pool.GetStats(stats);
            Assert.That(stats.Find(row => row.Prefab == projectilePrefab).Active, Is.EqualTo(2));
            LogAssert.NoUnexpectedReceived();
        }

        [TestCase("pool", "^WaveEnemyInitializer: 투척물 PoolService가 비어 있다\\.$")]
        [TestCase("projectilePrefab", "^WaveEnemyInitializer: 적 'lanky'의 투척물 프리팹이 비어 있다\\.$")]
        [TestCase("projectileComponent", "^WaveEnemyInitializer: 적 'lanky'의 투척물 프리팹 최상위에 EnemyProjectile이 없다\\.$")]
        [TestCase("attack", "^WaveEnemyInitializer: 적 'lanky'의 공격 데이터가 비어 있다\\.$")]
        [TestCase("projectileFlightTime", "^WaveEnemyInitializer: 적 'lanky'의 원거리 공격 수치를 읽을 수 없다")]
        public void InvalidRangedConfiguration_WarnsOnceAndDoesNotInitialize(string invalidMember, string warning)
        {
            ConfigureRangedEnemy();
            var data = new SerializedObject(enemy);
            switch (invalidMember)
            {
                case "projectilePrefab":
                case "attack":
                    data.FindProperty(invalidMember).objectReferenceValue = null;
                    break;
                case "projectileComponent":
                    data.FindProperty("projectilePrefab").objectReferenceValue = NewObject("Missing EnemyProjectile");
                    break;
                case "projectileFlightTime":
                    data.FindProperty(invalidMember).floatValue = 0f;
                    break;
            }

            data.ApplyModifiedPropertiesWithoutUndo();
            SetWave(2);
            initializer.Attach(spawner, matchRunner, context, invalidMember == "pool" ? null : pool);
            StartMatch();
            LogAssert.Expect(LogType.Warning, new Regex(warning));

            spawner.Tick(0.1f);

            Assert.That(spawned, Has.Count.EqualTo(2));
            foreach (var link in spawned)
            {
                Assert.That(link.GetComponent<RangedHarasserDriver>().Brain, Is.Null);
            }

            LogAssert.NoUnexpectedReceived();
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

        [Test]
        public void NewMatch_SetsContextMatchAndAdvancesGeneration()
        {
            SetWave(1);
            initializer.Attach(spawner, matchRunner, context);
            var before = context.MatchGeneration;
            StartMatch();
            var first = matchRunner.Current;
            Assert.That(context.Match, Is.SameAs(first));
            Assert.That(context.MatchGeneration, Is.EqualTo(before + 1));
            Assert.That(context.IsMatchInProgress, Is.True);

            first.Base.TakeDamage(new DamageInfo(first.Base.MaxDurability, DamageKind.NormalAttack));
            Assert.That(context.IsMatchInProgress, Is.False);
            Assert.That(context.MatchGeneration, Is.EqualTo(before + 1));

            matchRunner.Restart();
            Assert.That(context.Match, Is.SameAs(matchRunner.Current));
            Assert.That(context.MatchGeneration, Is.EqualTo(before + 2));
            Assert.That(context.IsMatchInProgress, Is.True);

            initializer.Attach(spawner, matchRunner, context);
            Assert.That(context.MatchGeneration, Is.EqualTo(before + 2));
        }

        // ---- 풀에서 다시 나온 적 ----

        [Test]
        public void ReusedEnemy_GetsBrainForNewUnit()
        {
            SetWave(1);
            initializer.Attach(spawner, matchRunner, context);
            StartMatch();
            spawner.Tick(0.1f);
            var firstBrain = DriverOf(0).Brain;
            Assert.That(firstBrain, Is.Not.Null);

            matchRunner.Restart();
            spawner.Tick(0.1f);

            Assert.That(spawned, Has.Count.EqualTo(2));
            Assert.That(spawned[1], Is.SameAs(spawned[0]));
            var driver = DriverOf(1);
            Assert.That(driver.Brain, Is.Not.Null);
            Assert.That(driver.Brain, Is.Not.SameAs(firstBrain));
            Assert.That(driver.Brain.Owner, Is.SameAs(spawned[1].Unit));
        }

        [Test]
        public void ReusedAsTypeWithoutAttack_HasNoBrain()
        {
            SetWave(1);
            initializer.Attach(spawner, matchRunner, context);
            StartMatch();
            spawner.Tick(0.1f);
            Assert.That(DriverOf(0).Brain, Is.Not.Null);

            SetWave(1, CreateEnemyType("unarmed", null, enemy.Prefab));
            LogAssert.Expect(LogType.Warning, "WaveEnemyInitializer: 적 'unarmed'의 공격 데이터가 비어 있다.");
            matchRunner.Restart();
            spawner.Tick(0.1f);

            Assert.That(spawned, Has.Count.EqualTo(2));
            Assert.That(spawned[1], Is.SameAs(spawned[0]));
            Assert.That(DriverOf(1).Brain, Is.Null);
            Assert.That(DriverOf(1).Context, Is.Null);
        }

        [Test]
        public void ReusedRangedHarasserWithoutProjectile_DropsPreviousConfiguration()
        {
            ConfigureRangedEnemy();
            SetWave(1);
            initializer.Attach(spawner, matchRunner, context, pool);
            StartMatch();
            spawner.Tick(0.1f);
            var driver = spawned[0].GetComponent<RangedHarasserDriver>();
            var firstUnit = spawned[0].Unit;
            Assert.That(driver.Brain.Owner, Is.SameAs(firstUnit));

            SetWave(1, CreateEnemyType("lanky-without-projectile", attack, enemy.Prefab));
            LogAssert.Expect(LogType.Warning,
                "WaveEnemyInitializer: 적 'lanky-without-projectile'의 투척물 프리팹이 비어 있다.");
            matchRunner.Restart();
            spawner.Tick(0.1f);

            Assert.That(spawned, Has.Count.EqualTo(2));
            Assert.That(spawned[1], Is.SameAs(spawned[0]));
            Assert.That(spawned[1].Unit, Is.Not.Null.And.Not.SameAs(firstUnit));
            Assert.That(driver.Brain, Is.Null);
            Assert.That(driver.Context, Is.Null);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void ReusedAfterDetach_IsNotInitialized()
        {
            SetWave(1);
            initializer.Attach(spawner, matchRunner, context);
            StartMatch();
            spawner.Tick(0.1f);
            Assert.That(DriverOf(0).Brain, Is.Not.Null);

            initializer.Detach();
            matchRunner.Restart();
            spawner.Tick(0.1f);

            Assert.That(spawned, Has.Count.EqualTo(2));
            Assert.That(spawned[1], Is.SameAs(spawned[0]));
            Assert.That(DriverOf(1).Brain, Is.Null);
        }

        [Test]
        public void RestartDuringSpawnNotice_ReusedAsOtherType_KeepsOtherTypeValues()
        {
            var other = CreateEnemyType("other", CreateAttack(7), enemy.Prefab);
            SetWave(1);
            var restarted = false;
            // 초기화 컴포넌트보다 먼저 스폰 알림을 받아, 그 안에서 재시작하고 다른 종류로 다시 내보낸다.
            spawner.EnemySpawned += (_, _, _) =>
            {
                if (restarted)
                {
                    return;
                }

                restarted = true;
                SetWave(1, other);
                matchRunner.Restart();
                spawner.Tick(0.1f);
            };
            initializer.Attach(spawner, matchRunner, context);
            StartMatch();

            spawner.Tick(0.1f);

            Assert.That(spawned, Has.Count.EqualTo(2));
            Assert.That(spawned[1], Is.SameAs(spawned[0]));
            var driver = DriverOf(1);
            Assert.That(driver.Brain, Is.Not.Null);
            Assert.That(driver.Brain.Owner, Is.SameAs(spawned[1].Unit));
            Assert.That(driver.Brain.Attack.Definition.Damage, Is.EqualTo(7));
        }

        private GateAttackerDriver DriverOf(int index)
        {
            return spawned[index].GetComponent<GateAttackerDriver>();
        }

        private void StartMatch()
        {
            spawner.Attach(matchRunner);
            matchRunner.Restart();
        }

        private void SetWave(int count, float interval = 0f)
        {
            SetWave(count, enemy, interval);
        }

        private void SetWave(int count, EnemyTypeAsset enemyType, float interval = 0f)
        {
            var serialized = new SerializedObject(round);
            var waves = serialized.FindProperty("waves");
            waves.arraySize = 1;
            var wave = waves.GetArrayElementAtIndex(0);
            wave.FindPropertyRelative("startTime").floatValue = 0f;
            var entries = wave.FindPropertyRelative("entries");
            entries.arraySize = 1;
            var entry = entries.GetArrayElementAtIndex(0);
            entry.FindPropertyRelative("enemy").objectReferenceValue = enemyType;
            entry.FindPropertyRelative("entrance").intValue = 0;
            entry.FindPropertyRelative("count").intValue = count;
            entry.FindPropertyRelative("interval").floatValue = interval;
            entry.FindPropertyRelative("startDelay").floatValue = 0f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private void SetAttack(AttackDefinitionAsset value)
        {
            var serialized = new SerializedObject(enemy);
            serialized.FindProperty("attack").objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private void SetAttackRange(float range)
        {
            var serialized = new SerializedObject(attack);
            serialized.FindProperty("range").floatValue = range;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private void SetPrefab(GameObject value)
        {
            var serialized = new SerializedObject(enemy);
            serialized.FindProperty("prefab").objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private AttackDefinitionAsset CreateAttack(int damage)
        {
            var asset = NewAsset<AttackDefinitionAsset>();
            var data = new SerializedObject(asset);
            data.FindProperty("damage").intValue = damage;
            data.FindProperty("fireInterval").floatValue = 2f;
            data.FindProperty("range").floatValue = 1.6f;
            data.FindProperty("magazineSize").intValue = 0;
            data.FindProperty("reloadTime").floatValue = 0f;
            data.ApplyModifiedPropertiesWithoutUndo();
            return asset;
        }

        private EnemyTypeAsset CreateEnemyType(string id, AttackDefinitionAsset attackAsset, GameObject prefab)
        {
            var asset = NewAsset<EnemyTypeAsset>();
            var data = new SerializedObject(asset);
            data.FindProperty("id").stringValue = id;
            data.FindProperty("unit").objectReferenceValue = unit;
            data.FindProperty("prefab").objectReferenceValue = prefab;
            data.FindProperty("attack").objectReferenceValue = attackAsset;
            data.FindProperty("gateArrivalDelay").floatValue = 1.5f;
            data.ApplyModifiedPropertiesWithoutUndo();
            return asset;
        }

        private GameObject ConfigureRangedEnemy()
        {
            var prefab = CreateEnemyPrefab("Lanky");
            prefab.AddComponent<EnemyNavigator>();
            prefab.AddComponent<RangedHarasserDriver>();

            var projectilePrefab = NewObject("Lanky Projectile");
            projectilePrefab.AddComponent<EnemyProjectile>();

            var enemyData = new SerializedObject(enemy);
            enemyData.FindProperty("id").stringValue = "lanky";
            enemyData.FindProperty("prefab").objectReferenceValue = prefab;
            enemyData.FindProperty("preferredDistance").floatValue = 14f;
            enemyData.FindProperty("distanceTolerance").floatValue = 2f;
            enemyData.FindProperty("projectilePrefab").objectReferenceValue = projectilePrefab;
            enemyData.ApplyModifiedPropertiesWithoutUndo();

            SetAttackRange(16f);
            return projectilePrefab;
        }

        private GameObject CreateEnemyPrefab(bool withDriver)
        {
            var prefab = CreateEnemyPrefab(withDriver ? "Potbelly" : "Plain Enemy");
            if (withDriver)
            {
                prefab.AddComponent<EnemyNavigator>();
                prefab.AddComponent<GateAttackerDriver>();
            }

            return prefab;
        }

        private GameObject CreateEnemyPrefab(string name)
        {
            var prefab = NewObject(name);
            prefab.AddComponent<CharacterController>();
            prefab.AddComponent<UnitMotorDriver>();
            prefab.AddComponent<UnitLink>();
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
