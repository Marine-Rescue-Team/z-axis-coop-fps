using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Game.Core;
using Game.Data;
using Game.MatchFlow;
using Game.Pooling;
using Game.Pooling.Tests;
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
        private PoolService pool;
        private WaveSpawner spawner;
        private RoundWavesAsset round;
        private EnemyTypeAsset enemy;
        private UnitDefinitionAsset unit;
        private Transform[] entrances;

        [SetUp]
        public void SetUp()
        {
            matchRunner = NewObject("MatchRunner").AddComponent<MatchRunner>();
            pool = NewObject("Pool").AddComponent<PoolService>();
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

            // EditMode에서는 OnDestroy가 불리지 않아 MatchRunner가 MatchViews에 넣은 뷰가 남는다. 다음 테스트로 새지 않게 비운다.
            MatchViews.Clear();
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
        public void Attach_ToRunnerWithoutMatch_ClearsMatchEvenWithoutWaveRunner()
        {
            var serialized = new SerializedObject(spawner);
            serialized.FindProperty("round").objectReferenceValue = null;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            LogAssert.Expect(LogType.Warning, "WaveSpawner: RoundWavesAsset이 비어 있다.");
            var notified = new List<WaveRunner>();
            spawner.RunnerChanged += source => notified.Add(source.Runner);
            StartMatch();
            matchRunner.Current.Registry.Create(unit.ToDefinition(), Team.Enemy, Vector3.zero.ToNumerics());
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(1));

            spawner.Attach(NewObject("Other MatchRunner").AddComponent<MatchRunner>());

            Assert.That(spawner.Runner, Is.Null);
            Assert.That(spawner.AliveEnemyCount, Is.Zero);
            Assert.That(notified, Is.Empty);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Attach_ToRunnerWithoutMatch_NotifiesOnceWhenWaveRunnerIsCleared()
        {
            SetWave((enemy, 0, 1, 0f));
            StartMatch();
            spawner.Tick(0.1f);
            var previousUnit = spawned[0].Unit;
            var notified = new List<WaveRunner>();
            spawner.RunnerChanged += source => notified.Add(source.Runner);

            spawner.Attach(NewObject("Other MatchRunner").AddComponent<MatchRunner>());
            spawner.Attach(NewObject("Third MatchRunner").AddComponent<MatchRunner>());

            Assert.That(spawner.Runner, Is.Null);
            Assert.That(spawner.AliveEnemyCount, Is.Zero);
            Assert.That(previousUnit.IsRemoved, Is.True);
            Assert.That(notified, Is.EqualTo(new WaveRunner[] { null }));
        }

        [Test]
        public void RemovedEnemy_UnbindsAndReturnsToPoolForNextSpawn()
        {
            SetWave((enemy, 0, 2, 1f));
            StartMatch();
            spawner.Tick(0.1f);
            var link = spawned[0];
            var firstUnit = link.Unit;
            var motor = link.GetComponent<UnitMotorDriver>();
            motor.SpeedMultiplier = 0.5f;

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
            Assert.That(motor.SpeedMultiplier, Is.EqualTo(1f));
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(1));
        }

        [Test]
        public void DestroyedEnemy_RemovesUnitWithoutReturningInstanceAndAllowsNextSpawn()
        {
            enemy.Prefab.AddComponent<PoolCallbackProbe>();
            SetWave((enemy, 0, 2, 1f));
            StartMatch();
            spawner.Tick(0.1f);
            var link = spawned[0];
            var firstUnit = link.Unit;
            var registry = matchRunner.Current.Registry;
            var despawns = 0;
            link.GetComponent<PoolCallbackProbe>().Despawning = () => despawns++;
            link.runInEditMode = true;

            Assert.DoesNotThrow(() => Object.DestroyImmediate(link.gameObject));

            Assert.That(firstUnit.IsRemoved, Is.True);
            Assert.That(registry.TryGet(firstUnit.Id, out _), Is.False);
            Assert.That(spawner.AliveEnemyCount, Is.Zero);
            Assert.That(despawns, Is.Zero);
            var stats = new List<PoolStats>();
            pool.GetStats(stats);
            Assert.That(stats[0].Inactive, Is.Zero);

            spawner.Tick(1f);

            Assert.That(spawned, Has.Count.EqualTo(2));
            Assert.That(spawned[1], Is.Not.SameAs(link));
            Assert.That(spawned[1].gameObject.activeSelf, Is.True);
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(1));
            LogAssert.NoUnexpectedReceived();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Respawn_AfterExternalPoolReturn_ReplacesPreviousUnit(bool despawnAll)
        {
            SetWave((enemy, 0, 2, 1f));
            StartMatch();
            spawner.Tick(0.1f);
            var link = spawned[0];
            var previous = link.Unit;
            var registry = matchRunner.Current.Registry;
            var motor = link.GetComponent<UnitMotorDriver>();
            motor.SpeedMultiplier = 0.5f;

            if (despawnAll)
            {
                pool.DespawnAll();
            }
            else
            {
                pool.Despawn(link.gameObject);
            }

            spawner.Tick(1f);

            Assert.That(spawned, Has.Count.EqualTo(2));
            Assert.That(spawned[1], Is.SameAs(link));
            Assert.That(link.gameObject.activeSelf, Is.True);
            Assert.That(previous.IsRemoved, Is.True);
            Assert.That(registry.TryGet(previous.Id, out _), Is.False);
            Assert.That(link.Unit, Is.Not.SameAs(previous));
            Assert.That(motor.SpeedMultiplier, Is.EqualTo(1f));
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(1));
        }

        [Test]
        public void Spawn_WhenPooledLinkHasForeignUnit_UnbindsBeforeRegisteringEnemy()
        {
            SetWave((enemy, 0, 1, 0f));
            var instance = pool.Spawn(enemy.Prefab, Vector3.zero, Quaternion.identity);
            var link = instance.GetComponent<UnitLink>();
            var foreignRegistry = new UnitRegistry();
            var foreignUnit = foreignRegistry.Create(unit.ToDefinition(), Team.Enemy, Vector3.zero.ToNumerics());
            link.Bind(foreignUnit);
            pool.Despawn(instance);

            StartMatch();
            spawner.Tick(0.1f);

            Assert.That(spawned, Has.Count.EqualTo(1));
            Assert.That(spawned[0], Is.SameAs(link));
            Assert.That(link.gameObject.activeSelf, Is.True);
            Assert.That(link.Unit.IsRemoved, Is.False);
            Assert.That(link.Unit, Is.Not.SameAs(foreignUnit));
            Assert.That(UnitLink.TryFind(foreignUnit, out _), Is.False);
            Assert.That(foreignUnit.IsRemoved, Is.False);
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(1));
        }

        [Test]
        public void Spawn_WhenUnitIsRemovedDuringBinding_DoesNotNotify()
        {
            SetWave((enemy, 0, 1, 0f));
            var instance = pool.Spawn(enemy.Prefab, Vector3.zero, Quaternion.identity);
            var link = instance.GetComponent<UnitLink>();
            link.Bound += bound => Assert.Throws<InvalidOperationException>(bound.Unit.Remove);
            pool.Despawn(instance);
            StartMatch();
            // 레지스트리 리스너의 예외로 UnitLink까지 제거 알림이 전달되지 않는다.
            matchRunner.Current.Registry.UnitRemoved += _ => throw new InvalidOperationException("유닛 제거 알림 테스트 예외");

            spawner.Tick(0.1f);

            Assert.That(spawned, Is.Empty);
            Assert.That(spawner.AliveEnemyCount, Is.Zero);
        }

        [Test]
        public void Restart_DuringPreviousUnboundNotification_KeepsReusedLinkRegistered()
        {
            SetWave((enemy, 0, 1, 0f));
            var instance = pool.Spawn(enemy.Prefab, Vector3.zero, Quaternion.identity);
            var link = instance.GetComponent<UnitLink>();
            link.Unbound += RestartAndSpawn;
            pool.Despawn(instance);
            StartMatch();
            spawner.Tick(0.1f);
            var previousMatch = matchRunner.Current;
            var previousUnit = link.Unit;

            previousUnit.Remove();

            Assert.That(matchRunner.Current, Is.Not.SameAs(previousMatch));
            Assert.That(previousMatch.Registry.CountAlive(Team.Enemy), Is.Zero);
            Assert.That(spawned, Has.Count.EqualTo(2));
            Assert.That(spawned[1], Is.SameAs(link));
            Assert.That(link.Unit, Is.Not.Null);
            Assert.That(link.Unit, Is.Not.SameAs(previousUnit));
            Assert.That(link.gameObject.activeSelf, Is.True);
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(1));

            void RestartAndSpawn(UnitLink unbound)
            {
                // 스포너보다 먼저 구독해 이전 판의 해제 알림이 끝나기 전에 같은 인스턴스를 다시 꺼낸다.
                unbound.Unbound -= RestartAndSpawn;
                matchRunner.Restart();
                spawner.Tick(0.1f);
            }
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
        public void SpawnSpread_CountsSpawnsSeparatelyAtEachEntrance()
        {
            SetWave((enemy, 0, 1, 0f), (enemy, 1, 1, 0f), (enemy, 0, 1, 0f), (enemy, 1, 1, 0f));
            var serialized = new SerializedObject(spawner);
            serialized.FindProperty("spawnSpread").floatValue = 2f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            StartMatch();

            spawner.Tick(0.1f);

            Assert.That(spawned, Has.Count.EqualTo(4));
            var firstOffset = spawned[0].transform.position - entrances[0].position;
            var secondOffset = spawned[2].transform.position - entrances[0].position;
            Assert.That(Vector3.Distance(firstOffset, secondOffset), Is.GreaterThan(0.001f));
            Assert.That(Vector3.Distance(firstOffset, spawned[1].transform.position - entrances[1].position),
                Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(secondOffset, spawned[3].transform.position - entrances[1].position),
                Is.LessThan(0.001f));
        }

        [Test]
        public void Tick_UsesStartedRoundAfterWaveDataChangesAndRoundIsCleared()
        {
            SetWave((enemy, 0, 2, 1f));
            StartMatch();
            SetWave((CreateEnemy("replacement", enemy.Prefab), 0, 1, 0f));

            spawner.Tick(0.1f);
            Assert.That(spawned, Has.Count.EqualTo(1));

            var serialized = new SerializedObject(spawner);
            serialized.FindProperty("round").objectReferenceValue = null;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            spawner.Tick(1f);

            Assert.That(spawned, Has.Count.EqualTo(2));
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(2));
        }

        [Test]
        public void StartMatch_WarnsOnceAboutSkippedEntriesAndEntranceMismatch()
        {
            SetWave((null, 0, 1, 0f), (null, 1, 1, 0f), (enemy, 0, 1, 0f));
            var serialized = new SerializedObject(round);
            serialized.FindProperty("entranceCount").intValue = 2;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            LogAssert.Expect(LogType.Warning, "WaveSpawner: 적 종류 에셋 또는 ID가 비어 있다.");
            LogAssert.Expect(LogType.Warning, "WaveSpawner: 웨이브 구성의 입구 수(2)와 씬의 입구 수(3)가 다르다.");

            StartMatch();
            spawner.Tick(0.1f);

            Assert.That(spawner.Runner.TotalSpawnCount, Is.EqualTo(1));
            Assert.That(spawned, Has.Count.EqualTo(1));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void MissingEntranceOrPrefab_SkipsOnlyThoseSpawns()
        {
            var missing = CreateEnemy("missing", null);
            var serialized = new SerializedObject(spawner);
            serialized.FindProperty("entrances").GetArrayElementAtIndex(1).objectReferenceValue = null;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            SetWave((enemy, 1, 2, 0f), (missing, 0, 2, 0f), (enemy, 2, 1, 0f));
            LogAssert.Expect(LogType.Warning, "WaveSpawner: 적 종류 'missing'의 유닛 데이터 또는 프리팹이 비어 있다.");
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
        public void MissingUnitLink_ReturnsInstanceWithoutRegisteringEnemy()
        {
            var missingLink = CreateEnemy("no-link", NewObject("No UnitLink"));
            SetWave((missingLink, 0, 1, 0f));
            LogAssert.Expect(LogType.Warning, "WaveSpawner: 적 'no-link' 프리팹 최상위에 UnitLink가 없다.");
            StartMatch();

            spawner.Tick(0.1f);

            Assert.That(spawned, Is.Empty);
            Assert.That(spawner.AliveEnemyCount, Is.Zero);
            var stats = new List<PoolStats>();
            pool.GetStats(stats);
            Assert.That(stats, Has.Count.EqualTo(1));
            Assert.That(stats[0].Active, Is.Zero);
            Assert.That(stats[0].Inactive, Is.EqualTo(1));
        }

        [Test]
        public void NullSpawn_SkipsRegistrationAndContinuesSchedule()
        {
            enemy.Prefab.AddComponent<PoolCallbackProbe>();
            var instance = pool.Spawn(enemy.Prefab, Vector3.zero, Quaternion.identity);
            var link = instance.GetComponent<UnitLink>();
            var probe = instance.GetComponent<PoolCallbackProbe>();
            probe.Spawning = spawning =>
            {
                probe.Spawning = null;
                pool.Despawn(spawning);
            };
            pool.Despawn(instance);
            SetWave((enemy, 0, 2, 1f));
            StartMatch();

            spawner.Tick(0.1f);

            Assert.That(spawned, Is.Empty);
            Assert.That(spawner.AliveEnemyCount, Is.Zero);
            Assert.That(link.Unit, Is.Null);
            Assert.That(instance.activeSelf, Is.False);

            spawner.Tick(1f);

            Assert.That(spawned, Has.Count.EqualTo(1));
            Assert.That(spawned[0], Is.SameAs(link));
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(1));
        }

        [Test]
        public void DownedEnemy_LingersBoundUntilLingerTime_ThenReturnsToPoolAndIsReusedAlive()
        {
            SetRemoveOnDowned(false);
            SetWave((enemy, 0, 2, 10f));
            StartMatch();
            spawner.Tick(0.1f);
            var link = spawned[0];
            var firstUnit = link.Unit;
            var registry = matchRunner.Current.Registry;
            var controller = link.GetComponent<CharacterController>();
            var motor = link.GetComponent<UnitMotorDriver>();
            motor.SpeedMultiplier = 0.5f;

            Down(firstUnit);
            spawner.Tick(4.9f);

            // 남는 동안은 연결이 유지돼 쓰러짐 표시가 보이고, 몸 콜라이더는 꺼져 막지 않는다.
            Assert.That(firstUnit.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(firstUnit.IsRemoved, Is.False);
            Assert.That(link.Unit, Is.SameAs(firstUnit));
            Assert.That(link.gameObject.activeSelf, Is.True);
            Assert.That(controller.enabled, Is.False);
            Assert.That(registry.CountDowned(Team.Enemy), Is.EqualTo(1));
            Assert.That(spawner.AliveEnemyCount, Is.Zero);
            Assert.That(spawner.LingeringBodyCount, Is.EqualTo(1));
            var stats = new List<PoolStats>();
            pool.GetStats(stats);
            Assert.That(stats[0].Inactive, Is.Zero);

            spawner.Tick(0.2f);

            Assert.That(firstUnit.IsRemoved, Is.True);
            Assert.That(registry.TryGet(firstUnit.Id, out _), Is.False);
            Assert.That(link.Unit, Is.Null);
            Assert.That(link.gameObject.activeSelf, Is.False);
            Assert.That(spawner.LingeringBodyCount, Is.Zero);
            pool.GetStats(stats);
            Assert.That(stats[0].Inactive, Is.EqualTo(1));

            spawner.Tick(5f);

            Assert.That(spawned, Has.Count.EqualTo(2));
            Assert.That(spawned[1], Is.SameAs(link));
            Assert.That(link.gameObject.activeSelf, Is.True);
            Assert.That(link.Unit, Is.Not.SameAs(firstUnit));
            Assert.That(link.Unit.State, Is.EqualTo(UnitLifeState.Alive));
            Assert.That(link.Unit.IsRemoved, Is.False);
            Assert.That(link.Unit.CurrentHealth, Is.EqualTo(link.Unit.MaxHealth));
            Assert.That(controller.enabled, Is.True);
            Assert.That(motor.SpeedMultiplier, Is.EqualTo(1f));
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(1));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void LingeringBody_IsNotCountedAsAliveAndTakesNoDamage()
        {
            SetRemoveOnDowned(false);
            SetWave((enemy, 0, 2, 0f));
            StartMatch();
            spawner.Tick(0.1f);
            var registry = matchRunner.Current.Registry;
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(2));
            var body = spawned[0].Unit;

            Down(body);
            var damaged = 0;
            registry.UnitDamaged += (_, _) => damaged++;
            body.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));

            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(1));
            Assert.That(registry.CountDowned(Team.Enemy), Is.EqualTo(1));
            Assert.That(spawner.LingeringBodyCount, Is.EqualTo(1));
            Assert.That(damaged, Is.Zero);
            Assert.That(body.CanBeDamaged, Is.False);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void ZeroOrInvalidLingerTime_RemovesOnNextTickNotDuringDownedNotification(float lingerTime)
        {
            SetRemoveOnDowned(false);
            SetCorpseLingerTime(enemy, lingerTime);
            SetWave((enemy, 0, 1, 0f));
            StartMatch();
            spawner.Tick(0.1f);
            var link = spawned[0];
            var unit = link.Unit;
            // 스포너보다 늦게 쓰러짐을 듣는 쪽(EnemySpawned를 듣고 붙는 쪽 등).
            bool? removedWhenNotified = null;
            unit.Downed += downed => removedWhenNotified = downed.IsRemoved;

            Down(unit);

            Assert.That(removedWhenNotified, Is.False);
            Assert.That(unit.IsRemoved, Is.False);
            Assert.That(link.Unit, Is.SameAs(unit));
            Assert.That(spawner.LingeringBodyCount, Is.EqualTo(1));

            spawner.Tick(0.01f);

            Assert.That(unit.IsRemoved, Is.True);
            Assert.That(link.Unit, Is.Null);
            Assert.That(link.gameObject.activeSelf, Is.False);
            Assert.That(spawner.LingeringBodyCount, Is.Zero);
            Assert.That(spawner.AliveEnemyCount, Is.Zero);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Restart_WhileBodyLingers_ReturnsBodyAndDropsItsTimer()
        {
            SetRemoveOnDowned(false);
            SetWave((enemy, 0, 1, 0f));
            StartMatch();
            spawner.Tick(0.1f);
            var link = spawned[0];
            var body = link.Unit;
            Down(body);

            matchRunner.Restart();

            Assert.That(body.IsRemoved, Is.True);
            Assert.That(link.Unit, Is.Null);
            Assert.That(link.gameObject.activeSelf, Is.False);
            Assert.That(spawner.LingeringBodyCount, Is.Zero);

            spawner.Tick(0.1f);
            var next = link.Unit;
            spawner.Tick(10f);

            // 이전 판의 타이머가 같은 오브젝트를 다시 쓴 새 적을 지우지 않는다.
            Assert.That(spawned, Has.Count.EqualTo(2));
            Assert.That(spawned[1], Is.SameAs(link));
            Assert.That(link.Unit, Is.SameAs(next));
            Assert.That(next.IsRemoved, Is.False);
            Assert.That(link.gameObject.activeSelf, Is.True);
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DisableOrDestroySpawner_WhileBodyLingers_RemovesBodyAtOnce(bool destroy)
        {
            SetRemoveOnDowned(false);
            SetWave((enemy, 0, 2, 0f));
            // 에디트 모드에서도 OnDisable·OnDestroy가 불리게 한다.
            spawner.runInEditMode = true;
            StartMatch();
            spawner.Tick(0.1f);
            var body = spawned[0];
            var bodyUnit = body.Unit;
            var alive = spawned[1];
            var aliveUnit = alive.Unit;
            Down(bodyUnit);

            if (destroy)
            {
                Object.DestroyImmediate(spawner.gameObject);
            }
            else
            {
                spawner.enabled = false;
            }

            Assert.That(bodyUnit.IsRemoved, Is.True);
            Assert.That(body.Unit, Is.Null);
            Assert.That(body.gameObject.activeSelf, Is.False);
            if (destroy)
            {
                Assert.That(aliveUnit.IsRemoved, Is.True);
                return;
            }

            // 끄기는 남은 몸만 치우고 살아 있는 적은 그대로 둔다.
            Assert.That(spawner.LingeringBodyCount, Is.Zero);
            Assert.That(aliveUnit.IsRemoved, Is.False);
            Assert.That(alive.Unit, Is.SameAs(aliveUnit));
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(1));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void SeveralBodies_ExpiringInOneStep_AllReturnToPool()
        {
            SetRemoveOnDowned(false);
            SetWave((enemy, 0, 3, 0f));
            StartMatch();
            spawner.Tick(0.1f);
            var links = new List<UnitLink>(spawned);
            var units = links.ConvertAll(link => link.Unit);
            Down(units[0]);
            spawner.Tick(1f);
            Down(units[1]);
            Down(units[2]);

            // 첫 몸은 시간이 지났고 나머지 둘은 남은 시간이 정확히 0이 된다.
            spawner.Tick(5f);

            for (var index = 0; index < units.Count; index++)
            {
                Assert.That(units[index].IsRemoved, Is.True);
                Assert.That(links[index].Unit, Is.Null);
                Assert.That(links[index].gameObject.activeSelf, Is.False);
            }

            Assert.That(spawner.LingeringBodyCount, Is.Zero);
            var stats = new List<PoolStats>();
            pool.GetStats(stats);
            Assert.That(stats[0].Active, Is.Zero);
            Assert.That(stats[0].Inactive, Is.EqualTo(3));
        }

        [Test]
        public void ExpiringBody_WhenRemovedListenerRemovesOtherEnemies_ReleasesEachOnce()
        {
            SetRemoveOnDowned(false);
            SetWave((enemy, 0, 3, 0f));
            StartMatch();
            spawner.Tick(0.1f);
            var links = new List<UnitLink>(spawned);
            var first = links[0].Unit;
            var second = links[1].Unit;
            var alive = links[2].Unit;
            Down(first);
            Down(second);
            first.Removed += _ =>
            {
                // 같은 스텝에 시간이 다 된 다른 몸과 살아 있는 적을 제거 알림 안에서 지운다.
                second.Remove();
                alive.Remove();
            };

            Assert.DoesNotThrow(() => spawner.Tick(5.1f));

            Assert.That(first.IsRemoved, Is.True);
            Assert.That(second.IsRemoved, Is.True);
            Assert.That(alive.IsRemoved, Is.True);
            foreach (var link in links)
            {
                Assert.That(link.Unit, Is.Null);
                Assert.That(link.gameObject.activeSelf, Is.False);
            }

            Assert.That(spawner.LingeringBodyCount, Is.Zero);
            Assert.That(spawner.AliveEnemyCount, Is.Zero);
            var stats = new List<PoolStats>();
            pool.GetStats(stats);
            Assert.That(stats[0].Active, Is.Zero);
            Assert.That(stats[0].Inactive, Is.EqualTo(3));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void ExpiringBody_WhenRemovedListenerRestartsMatch_ClearsRemainingBodies()
        {
            SetRemoveOnDowned(false);
            SetWave((enemy, 0, 2, 0f));
            StartMatch();
            spawner.Tick(0.1f);
            var links = new List<UnitLink>(spawned);
            var first = links[0].Unit;
            var second = links[1].Unit;
            var previousMatch = matchRunner.Current;
            Down(first);
            Down(second);
            first.Removed += _ => matchRunner.Restart();

            Assert.DoesNotThrow(() => spawner.Tick(5.1f));

            Assert.That(matchRunner.Current, Is.Not.SameAs(previousMatch));
            Assert.That(first.IsRemoved, Is.True);
            Assert.That(second.IsRemoved, Is.True);
            foreach (var link in links)
            {
                Assert.That(link.Unit, Is.Null);
                Assert.That(link.gameObject.activeSelf, Is.False);
            }

            Assert.That(spawner.LingeringBodyCount, Is.Zero);
            Assert.That(spawned, Has.Count.EqualTo(2));

            spawner.Tick(0.1f);

            Assert.That(spawned, Has.Count.EqualTo(4));
            Assert.That(links, Does.Contain(spawned[2]));
            Assert.That(links, Does.Contain(spawned[3]));
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(2));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void RevivedBody_DropsTimerAndStays()
        {
            SetRemoveOnDowned(false);
            SetWave((enemy, 0, 1, 0f));
            StartMatch();
            spawner.Tick(0.1f);
            var link = spawned[0];
            var unit = link.Unit;
            Down(unit);
            spawner.Tick(3f);

            Assert.That(matchRunner.Current.Registry.Revive(unit), Is.True);
            Assert.That(spawner.LingeringBodyCount, Is.Zero);

            spawner.Tick(10f);

            Assert.That(unit.IsRemoved, Is.False);
            Assert.That(link.Unit, Is.SameAs(unit));
            Assert.That(link.gameObject.activeSelf, Is.True);
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(1));
        }

        [Test]
        public void LingeringBody_AfterMatchEnds_StillDisappearsOnTime()
        {
            SetRemoveOnDowned(false);
            SetWave((enemy, 0, 2, 1f));
            StartMatch();
            spawner.Tick(0.1f);
            var link = spawned[0];
            var unit = link.Unit;
            Down(unit);
            var gate = matchRunner.Current.Base;
            gate.TakeDamage(new DamageInfo(gate.MaxDurability, DamageKind.NormalAttack));
            Assert.That(matchRunner.Current.State, Is.EqualTo(MatchState.Lost));

            spawner.Tick(5.1f);

            // 판이 끝나 웨이브는 멈췄지만 남은 몸은 제때 사라진다.
            Assert.That(unit.IsRemoved, Is.True);
            Assert.That(link.Unit, Is.Null);
            Assert.That(link.gameObject.activeSelf, Is.False);
            Assert.That(spawned, Has.Count.EqualTo(1));
            Assert.That(spawner.Runner.Elapsed, Is.EqualTo(0.1f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DisabledSpawner_EnemyDownedAfterwards_IsRemovedWithoutTimer(bool deactivateObject)
        {
            SetRemoveOnDowned(false);
            SetWave((enemy, 0, 1, 0f));
            StartMatch();
            spawner.Tick(0.1f);
            var link = spawned[0];
            var unit = link.Unit;
            if (deactivateObject)
            {
                spawner.gameObject.SetActive(false);
            }
            else
            {
                spawner.enabled = false;
            }

            // 꺼진 스포너는 Tick이 돌지 않으므로 타이머를 넣으면 몸이 영영 남는다.
            Down(unit);

            Assert.That(unit.IsRemoved, Is.True);
            Assert.That(link.Unit, Is.Null);
            Assert.That(link.gameObject.activeSelf, Is.False);
            Assert.That(spawner.LingeringBodyCount, Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ExpiringBody_WhenRemovedNotificationThrowsBeforeUnitLink_StillReturnsToPool(bool viaDisable)
        {
            SetRemoveOnDowned(false);
            SetWave((enemy, 0, 2, 0f));
            if (viaDisable)
            {
                // 에디트 모드에서도 OnDisable이 불리게 한다.
                spawner.runInEditMode = true;
            }

            StartMatch();
            spawner.Tick(0.1f);
            var links = new List<UnitLink>(spawned);
            var first = links[0].Unit;
            var second = links[1].Unit;
            Down(first);
            Down(second);
            // 레지스트리는 UnitLink보다 먼저 Removed를 듣는다. 여기서 예외가 나면 UnitLink까지 알림이 가지 않는다.
            matchRunner.Current.Registry.UnitRemoved += removed =>
            {
                if (ReferenceEquals(removed, first))
                {
                    throw new InvalidOperationException("몸 제거 알림 테스트 예외");
                }
            };
            LogAssert.Expect(LogType.Exception, new Regex("몸 제거 알림 테스트 예외"));

            if (viaDisable)
            {
                spawner.enabled = false;
            }
            else
            {
                spawner.Tick(5.1f);
            }

            Assert.That(first.IsRemoved, Is.True);
            Assert.That(second.IsRemoved, Is.True);
            foreach (var link in links)
            {
                Assert.That(link.Unit, Is.Null);
                Assert.That(link.gameObject.activeSelf, Is.False);
            }

            Assert.That(spawner.LingeringBodyCount, Is.Zero);
            var stats = new List<PoolStats>();
            pool.GetStats(stats);
            Assert.That(stats[0].Active, Is.Zero);
            Assert.That(stats[0].Inactive, Is.EqualTo(2));
            if (!viaDisable)
            {
                Assert.DoesNotThrow(() => spawner.Tick(1f));
            }

            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void ReviveThenDownAgainInSameNotification_RestartsLingerTime()
        {
            SetRemoveOnDowned(false);
            SetWave((enemy, 0, 1, 0f));
            StartMatch();
            spawner.Tick(0.1f);
            var link = spawned[0];
            var unit = link.Unit;
            var registry = matchRunner.Current.Registry;
            Down(unit);
            spawner.Tick(4.9f);
            registry.UnitRevived += DownAgain;

            // 레지스트리가 스포너보다 먼저 Revived를 들어, 스포너는 이미 다시 쓰러진 상태에서 늦은 Revived를 받는다.
            Assert.That(registry.Revive(unit), Is.True);

            Assert.That(unit.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(spawner.LingeringBodyCount, Is.EqualTo(1));

            spawner.Tick(0.2f);

            Assert.That(unit.IsRemoved, Is.False);
            Assert.That(link.Unit, Is.SameAs(unit));

            spawner.Tick(4.9f);

            Assert.That(unit.IsRemoved, Is.True);
            Assert.That(link.gameObject.activeSelf, Is.False);

            void DownAgain(Unit revived)
            {
                registry.UnitRevived -= DownAgain;
                Down(revived);
            }
        }

        [Test]
        public void RevivedNotificationMissedByException_ExpiryKeepsAliveEnemy()
        {
            SetRemoveOnDowned(false);
            SetWave((enemy, 0, 1, 0f));
            StartMatch();
            spawner.Tick(0.1f);
            var link = spawned[0];
            var unit = link.Unit;
            var registry = matchRunner.Current.Registry;
            Down(unit);
            spawner.Tick(1f);
            // 레지스트리의 부활 알림을 듣는 쪽이 예외를 던져 스포너가 Revived를 받지 못한다.
            registry.UnitRevived += _ => throw new InvalidOperationException("부활 알림 테스트 예외");

            Assert.Throws<InvalidOperationException>(() => registry.Revive(unit));
            Assert.That(unit.State, Is.EqualTo(UnitLifeState.Alive));

            spawner.Tick(5f);

            Assert.That(unit.IsRemoved, Is.False);
            Assert.That(link.Unit, Is.SameAs(unit));
            Assert.That(link.gameObject.activeSelf, Is.True);
            Assert.That(spawner.LingeringBodyCount, Is.Zero);
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(1));
        }

        [Test]
        public void ZeroNegativeNaNOrInfiniteDeltaTime_DoesNotAdvanceLingerTime()
        {
            SetRemoveOnDowned(false);
            SetWave((enemy, 0, 1, 0f));
            StartMatch();
            spawner.Tick(0.1f);
            var link = spawned[0];
            var unit = link.Unit;
            Down(unit);

            spawner.Tick(0f);
            spawner.Tick(-1f);
            spawner.Tick(float.NaN);
            spawner.Tick(float.PositiveInfinity);
            spawner.Tick(4.9f);

            Assert.That(unit.IsRemoved, Is.False);
            Assert.That(spawner.LingeringBodyCount, Is.EqualTo(1));

            spawner.Tick(0.2f);

            Assert.That(unit.IsRemoved, Is.True);
            Assert.That(link.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void ExpiringBody_WhenRemovedListenerTicksSpawnerAgain_ReleasesAllBodies()
        {
            SetRemoveOnDowned(false);
            SetWave((enemy, 0, 2, 0f));
            StartMatch();
            spawner.Tick(0.1f);
            var links = new List<UnitLink>(spawned);
            var first = links[0].Unit;
            var second = links[1].Unit;
            Down(first);
            Down(second);
            first.Removed += _ => spawner.Tick(1f);

            Assert.DoesNotThrow(() => spawner.Tick(5.1f));

            Assert.That(first.IsRemoved, Is.True);
            Assert.That(second.IsRemoved, Is.True);
            foreach (var link in links)
            {
                Assert.That(link.Unit, Is.Null);
                Assert.That(link.gameObject.activeSelf, Is.False);
            }

            Assert.That(spawner.LingeringBodyCount, Is.Zero);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void EnemyDownedDuringBoundNotification_StillLingersThenDisappears()
        {
            SetRemoveOnDowned(false);
            SetWave((enemy, 0, 1, 0f));
            var instance = pool.Spawn(enemy.Prefab, Vector3.zero, Quaternion.identity);
            var link = instance.GetComponent<UnitLink>();
            link.Bound += DownOnBind;
            pool.Despawn(instance);
            StartMatch();

            spawner.Tick(0.1f);

            var unit = link.Unit;
            Assert.That(unit, Is.Not.Null);
            Assert.That(unit.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(unit.IsRemoved, Is.False);
            Assert.That(spawner.LingeringBodyCount, Is.EqualTo(1));
            Assert.That(spawner.AliveEnemyCount, Is.Zero);

            spawner.Tick(5.1f);

            Assert.That(unit.IsRemoved, Is.True);
            Assert.That(link.gameObject.activeSelf, Is.False);

            void DownOnBind(UnitLink bound)
            {
                bound.Bound -= DownOnBind;
                Down(bound.Unit);
            }
        }

        [Test]
        public void RemoveOnDownedWithLingerTime_RemovesAtOnceWithoutTimer()
        {
            // SetUp은 RemoveOnDowned를 켜 둔다. 남는 시간은 기본 5초.
            SetWave((enemy, 0, 1, 0f));
            StartMatch();
            spawner.Tick(0.1f);
            var link = spawned[0];
            var unit = link.Unit;

            Down(unit);

            Assert.That(unit.IsRemoved, Is.True);
            Assert.That(link.Unit, Is.Null);
            Assert.That(link.gameObject.activeSelf, Is.False);
            Assert.That(spawner.LingeringBodyCount, Is.Zero);
        }

        [Test]
        public void AttachToOtherRunner_WhileBodyLingers_ReturnsBodyAndDropsTimer()
        {
            SetRemoveOnDowned(false);
            SetWave((enemy, 0, 1, 0f));
            StartMatch();
            spawner.Tick(0.1f);
            var link = spawned[0];
            var unit = link.Unit;
            Down(unit);

            spawner.Attach(NewObject("Other MatchRunner").AddComponent<MatchRunner>());

            Assert.That(unit.IsRemoved, Is.True);
            Assert.That(link.Unit, Is.Null);
            Assert.That(link.gameObject.activeSelf, Is.False);
            Assert.That(spawner.LingeringBodyCount, Is.Zero);
            Assert.DoesNotThrow(() => spawner.Tick(10f));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void RepeatRound_SpawnsSameEnemiesAgainWithoutResettingMatchState()
        {
            var serialized = new SerializedObject(spawner);
            serialized.FindProperty("repeatRound").boolValue = true;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            SetWave((enemy, 0, 2, 1f));
            StartMatch();

            // 반복해도 거점 내구도, 궁극기 게이지, 스킬 재사용 대기는 그대로여야 한다.
            var match = matchRunner.Current;
            var player = matchRunner.Player;
            var gauge = new UltimateGauge(match.Registry, player, 100);
            var skill = new Ability(new AbilityDefinition(30f, 0f));
            var abilities = new AbilitySet(player, gauge, skill, null, null, 0f);
            gauge.Charge(new DamageInfo(40, DamageKind.NormalAttack, player));
            Assert.That(abilities.TryUse(AbilitySlot.Skill1), Is.True);
            abilities.Tick(1f);
            match.Base.TakeDamage(new DamageInfo(100, DamageKind.NormalAttack));
            var durability = match.Base.CurrentDurability;
            var cooldown = skill.CooldownRemaining;
            Assert.That(cooldown, Is.GreaterThan(0f));

            // 피해 40에 Tick(1초) 동안의 자동 충전(#126)이 더해진 값. 반복하는 동안에는 abilities를 흘리지 않으므로 이 값 그대로여야 한다.
            var gaugeBeforeRepeat = gauge.Current;
            Assert.That(gaugeBeforeRepeat, Is.EqualTo(40 + UltimateGauge.DefaultAutoChargePerSecond));

            spawner.Tick(0.1f);
            var runner = spawner.Runner;
            Assert.That(runner.Repeat, Is.True);
            Assert.That(spawned, Has.Count.EqualTo(1));

            // 두 번째 적이 1초에 나오며 회차가 끝나고, 남은 0.1초로 다음 회차의 첫 적이 바로 나온다.
            spawner.Tick(1f);

            Assert.That(runner.Cycle, Is.EqualTo(1));
            Assert.That(runner.SpawnedCount, Is.EqualTo(1));
            Assert.That(spawned, Has.Count.EqualTo(3));
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(3));
            Assert.That(spawned[2], Is.Not.SameAs(spawned[0]));
            Assert.That(spawned[2].Unit.Definition, Is.SameAs(spawned[0].Unit.Definition));
            for (var index = 0; index < 2; index++)
            {
                Assert.That(spawned[index].gameObject.activeSelf, Is.True);
                Assert.That(spawned[index].Unit.IsRemoved, Is.False);
                Assert.That(match.Registry.TryGet(spawned[index].Unit.Id, out _), Is.True);
            }

            // 두 번째 회차도 1초에 끝나 세 번째 회차의 첫 적까지 나온다.
            spawner.Tick(1f);

            Assert.That(runner.Cycle, Is.EqualTo(2));
            Assert.That(spawned, Has.Count.EqualTo(5));
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(5));
            Assert.That(spawner.Runner, Is.SameAs(runner));
            Assert.That(matchRunner.Current, Is.SameAs(match));
            Assert.That(match.State, Is.EqualTo(MatchState.InProgress));
            Assert.That(match.Base.CurrentDurability, Is.EqualTo(durability));
            Assert.That(gauge.Current, Is.EqualTo(gaugeBeforeRepeat));
            Assert.That(skill.CooldownRemaining, Is.EqualTo(cooldown));
            Assert.That(abilities.CanUse(AbilitySlot.Skill1), Is.False);
        }

        [Test]
        public void RepeatRoundOff_StopsAfterLastSpawn()
        {
            SetWave((enemy, 0, 2, 1f));
            StartMatch();

            spawner.Tick(0.1f);
            spawner.Tick(1f);
            spawner.Tick(5f);

            Assert.That(spawner.Runner.Repeat, Is.False);
            Assert.That(spawner.Runner.Cycle, Is.Zero);
            Assert.That(spawned, Has.Count.EqualTo(2));
        }

        // 판 계획(#196): 일반 적이 다 나온 뒤 보스가 나와 추적되고, 처치 → 2초 전환 → 다음 라운드의 새 WaveRunner로 바뀐다.
        // repeatRound는 판 계획이 있으면 쓰지 않는다.
        [Test]
        public void Plan_SpawnsTrackedBossAfterNormalEnemiesAndSwitchesRunnerEachRound()
        {
            var serialized = new SerializedObject(spawner);
            serialized.FindProperty("repeatRound").boolValue = true;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            SetWave((enemy, 0, 1, 0f));
            var boss = CreateEnemy("boss", enemy.Prefab);
            SetPlan(round, boss, roundCount: 2);
            var runnerChanges = 0;
            spawner.RunnerChanged += _ => runnerChanges++;
            var types = new List<EnemyTypeAsset>();
            spawner.EnemySpawned += (_, _, type) => types.Add(type);

            StartMatch();
            var rounds = matchRunner.Rounds;

            Assert.That(rounds, Is.Not.Null);
            Assert.That(spawner.Runner, Is.SameAs(rounds.Waves));
            Assert.That(spawner.Runner.Repeat, Is.False);

            spawner.Tick(0.1f);

            Assert.That(types, Is.EqualTo(new[] { enemy, boss }));
            Assert.That(rounds.Section, Is.EqualTo(RoundSection.Boss));
            Assert.That(rounds.BossCount, Is.EqualTo(1));
            Assert.That(spawned[1].transform.position, Is.EqualTo(entrances[1].position));

            Down(spawned[1].Unit);
            spawner.Tick(0.1f);

            Assert.That(rounds.Section, Is.EqualTo(RoundSection.Transition));
            Assert.That(spawned[0].Unit.State, Is.EqualTo(UnitLifeState.Alive));
            var roundOne = spawner.Runner;
            var changesBefore = runnerChanges;

            spawner.Tick(2f);

            Assert.That(rounds.Round, Is.EqualTo(2));
            Assert.That(rounds.Section, Is.EqualTo(RoundSection.Normal));
            Assert.That(spawner.Runner, Is.SameAs(rounds.Waves));
            Assert.That(spawner.Runner, Is.Not.SameAs(roundOne));
            Assert.That(runnerChanges, Is.EqualTo(changesBefore + 1));

            spawner.Tick(0.1f);

            Assert.That(types, Is.EqualTo(new[] { enemy, boss, enemy, boss }));
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(3));

            // 최종전 보스를 처치하면 승리한다(Match.Tick에서).
            Down(spawned[3].Unit);
            spawner.Tick(0.1f);
            matchRunner.Current.Tick(0.1f);

            Assert.That(rounds.IsCleared, Is.True);
            Assert.That(matchRunner.Current.State, Is.EqualTo(MatchState.Won));
        }

        // 임시 보스(#198): 실제 장난감 병정 에셋을 보스로 내보내면 같은 풀·연결 경로로 나와 추적되고, 처치하면 보스 구간이 끝난다.
        [Test]
        public void Plan_RealBossAsset_SpawnsTrackedWithBossDefinitionAndItsDeathEndsBossSection()
        {
            SetWave((enemy, 0, 1, 0f));
            var boss = AssetDatabase.LoadAssetAtPath<EnemyTypeAsset>("Assets/Game/Data/Enemies/ToySoldierType.asset");
            Assert.That(boss, Is.Not.Null);
            SetPlan(round, boss, roundCount: 2);
            var types = new List<EnemyTypeAsset>();
            spawner.EnemySpawned += (_, _, type) => types.Add(type);

            StartMatch();
            var rounds = matchRunner.Rounds;
            spawner.Tick(0.1f);

            Assert.That(types, Is.EqualTo(new[] { enemy, boss }));
            Assert.That(rounds.Section, Is.EqualTo(RoundSection.Boss));
            Assert.That(rounds.BossCount, Is.EqualTo(1));
            var bossUnit = spawned[1].Unit;
            Assert.That(bossUnit.MaxHealth, Is.EqualTo(3000)); // MatchRunner는 혼자 하는 판이라 인원별 보정 0.5(#197)
            Assert.That(bossUnit.Definition.ImmuneToStun, Is.True);
            Assert.That(bossUnit.Definition.ImmuneToPush, Is.True);

            // 일반 적을 처치해도 보스 구간은 끝나지 않는다.
            Down(spawned[0].Unit);
            spawner.Tick(0.1f);
            Assert.That(rounds.Section, Is.EqualTo(RoundSection.Boss));

            Down(bossUnit);
            spawner.Tick(0.1f);

            Assert.That(rounds.Section, Is.EqualTo(RoundSection.Transition));
        }

        // 인원별 보정(#197) 완료 조건: 같은 구성표로 1명과 3명일 때 나오는 일반 적 수와 보스 체력이 보정 값대로 다르다.
        [TestCase(1, 2, 3000)]
        [TestCase(3, 4, 6000)]
        public void Plan_PlayerCount_ScalesNormalEnemyCountAndBossHealth(int playerCount, int expectedNormal, int expectedBossHealth)
        {
            SetWave((enemy, 0, 4, 0f));
            var boss = AssetDatabase.LoadAssetAtPath<EnemyTypeAsset>("Assets/Game/Data/Enemies/ToySoldierType.asset");
            Assert.That(boss, Is.Not.Null);
            SetPlan(round, boss, roundCount: 1);
            var runnerData = new SerializedObject(matchRunner);
            runnerData.FindProperty("playerCountOverride").intValue = playerCount;
            runnerData.ApplyModifiedPropertiesWithoutUndo();
            var types = new List<EnemyTypeAsset>();
            spawner.EnemySpawned += (_, _, type) => types.Add(type);

            StartMatch();
            spawner.Tick(0.1f);

            Assert.That(matchRunner.StartingPlayerCount, Is.EqualTo(playerCount));
            Assert.That(matchRunner.Rounds.PlayerCount, Is.EqualTo(playerCount));
            Assert.That(matchRunner.Rounds.Section, Is.EqualTo(RoundSection.Boss));
            Assert.That(types.Count(type => type == enemy), Is.EqualTo(expectedNormal));
            Assert.That(types.Last(), Is.SameAs(boss));
            Assert.That(spawned.Last().Unit.MaxHealth, Is.EqualTo(expectedBossHealth));
            Assert.That(spawned.Last().Unit.CurrentHealth, Is.EqualTo(expectedBossHealth));
        }

        // 보스 구간의 일반 적(#254): 보스 구간에 들어가면 Runner가 보스 구간 구성의 진행으로 바뀌어 그 적을 내보내고(HUD 뷰도 따라감),
        // 보스를 처치하면 남은 적은 나오지 않는다. 재시작하면 새 판의 진행으로 바뀐다.
        [Test]
        public void Plan_BossWaves_SpawnInBossSectionAndStopWhenBossDies()
        {
            SetWave((enemy, 0, 1, 0f));
            var boss = CreateEnemy("boss", enemy.Prefab);
            var guard = CreateEnemy("guard", enemy.Prefab);
            var bossWaves = NewAsset<RoundWavesAsset>();
            SetWave(bossWaves, (guard, 2, 3, 1f));
            SetPlan(round, boss, roundCount: 2, bossWaves);
            var runnerData = new SerializedObject(matchRunner);
            runnerData.FindProperty("playerCountOverride").intValue = 3;
            runnerData.ApplyModifiedPropertiesWithoutUndo();
            var runnerChanges = 0;
            spawner.RunnerChanged += _ => runnerChanges++;
            var types = new List<EnemyTypeAsset>();
            spawner.EnemySpawned += (_, _, type) => types.Add(type);

            StartMatch();
            var rounds = matchRunner.Rounds;
            var normalRunner = spawner.Runner;
            var changesBefore = runnerChanges;
            spawner.Tick(0.1f);

            Assert.That(types, Is.EqualTo(new[] { enemy, boss }));
            Assert.That(rounds.Section, Is.EqualTo(RoundSection.Boss));
            Assert.That(spawner.Runner, Is.SameAs(rounds.Waves));
            Assert.That(spawner.Runner, Is.Not.SameAs(normalRunner));
            Assert.That(runnerChanges, Is.EqualTo(changesBefore + 1));
            Assert.That(MatchViews.Waves.WaveCount, Is.EqualTo(1));
            Assert.That(MatchViews.Waves.CurrentWave, Is.Zero);

            spawner.Tick(0.1f);
            spawner.Tick(1f);

            Assert.That(types, Is.EqualTo(new[] { enemy, boss, guard, guard }));
            Assert.That(spawned[2].transform.position, Is.EqualTo(entrances[2].position));
            Assert.That(MatchViews.Waves.CurrentWave, Is.EqualTo(1));

            Down(spawned[1].Unit);
            spawner.Tick(1f);
            spawner.Tick(1f);

            Assert.That(rounds.Section, Is.EqualTo(RoundSection.Transition));
            Assert.That(types.Count(type => type == guard), Is.EqualTo(2));
            Assert.That(spawned[2].Unit.State, Is.EqualTo(UnitLifeState.Alive));

            // 새 판: 새 RoundFlow의 일반 구간 진행으로 바뀌고, 이전 판의 보스 구간 구성에서는 더 나오지 않는다.
            matchRunner.Restart();
            Assert.That(matchRunner.Rounds, Is.Not.SameAs(rounds));
            Assert.That(spawner.Runner, Is.SameAs(matchRunner.Rounds.Waves));
            Assert.That(matchRunner.Rounds.Section, Is.EqualTo(RoundSection.Normal));
        }

        private void SetPlan(RoundWavesAsset waves, EnemyTypeAsset boss, int roundCount, RoundWavesAsset bossWaves = null)
        {
            var plan = NewAsset<MatchPlanAsset>();
            var serialized = new SerializedObject(plan);
            var rounds = serialized.FindProperty("rounds");
            rounds.arraySize = roundCount;
            for (var index = 0; index < roundCount; index++)
            {
                var roundProperty = rounds.GetArrayElementAtIndex(index);
                roundProperty.FindPropertyRelative("waves").objectReferenceValue = waves;
                var bosses = roundProperty.FindPropertyRelative("bosses");
                bosses.arraySize = 1;
                bosses.GetArrayElementAtIndex(0).FindPropertyRelative("enemy").objectReferenceValue = boss;
                bosses.GetArrayElementAtIndex(0).FindPropertyRelative("entrance").intValue = 1;
                roundProperty.FindPropertyRelative("bossWaves").objectReferenceValue = bossWaves;
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            var runnerData = new SerializedObject(matchRunner);
            runnerData.FindProperty("plan").objectReferenceValue = plan;
            runnerData.ApplyModifiedPropertiesWithoutUndo();
        }

        private void StartMatch()
        {
            spawner.Attach(matchRunner);
            matchRunner.Restart();
        }

        private void SetWave(params (EnemyTypeAsset Enemy, int Entrance, int Count, float Interval)[] entries)
        {
            SetWave(round, entries);
        }

        private static void SetWave(RoundWavesAsset target, params (EnemyTypeAsset Enemy, int Entrance, int Count, float Interval)[] entries)
        {
            var serialized = new SerializedObject(target);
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

        private static void SetCorpseLingerTime(EnemyTypeAsset type, float seconds)
        {
            var serialized = new SerializedObject(type);
            serialized.FindProperty("corpseLingerTime").floatValue = seconds;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Down(Unit target)
        {
            target.TakeDamage(new DamageInfo(target.MaxHealth, DamageKind.NormalAttack));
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
