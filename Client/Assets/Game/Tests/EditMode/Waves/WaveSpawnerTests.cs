using System;
using System.Collections.Generic;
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
