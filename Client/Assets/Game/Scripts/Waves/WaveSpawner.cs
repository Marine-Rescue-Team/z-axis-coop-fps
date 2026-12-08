using System;
using System.Collections.Generic;
using Game.Core;
using Game.Data;
using Game.MatchFlow;
using Game.Pooling;
using Game.Runtime;
using UnityEngine;

namespace Game.Waves
{
    /// <summary>한 판의 스폰 일정과 풀을 잇는다. 새 판이 시작되면 이전 판의 적을 돌려보낸다.</summary>
    [DisallowMultipleComponent]
    public sealed class WaveSpawner : MonoBehaviour
    {
        [Tooltip("새 판을 알리고 그 판의 유닛 목록을 제공하는 MatchRunner.")]
        [SerializeField] private MatchRunner runner;

        [Tooltip("일반 구간의 웨이브 구성.")]
        [SerializeField] private RoundWavesAsset round;

        [Tooltip("웨이브 구성에 적힌 입구 번호 순서대로 지정한다.")]
        [SerializeField] private Transform[] entrances = Array.Empty<Transform>();

        [Tooltip("적 프리팹을 꺼내고 돌려보내는 풀.")]
        [SerializeField] private PoolService pool;

        [Tooltip("같은 입구에서 나오는 적의 수평 흩기 반경(m).")]
        [SerializeField, Min(0f)] private float spawnSpread = 1f;

        [Tooltip("M1 빌드는 보스가 없어, 켜면 일반 구간의 적이 다 나온 순간 같은 웨이브 구성을 처음부터 반복한다.")]
        [SerializeField] private bool repeatRound;

        private const double GoldenAngle = 2.399963229728653;

        private readonly Dictionary<EnemyTypeAsset, UnitDefinition> definitions =
            new Dictionary<EnemyTypeAsset, UnitDefinition>();
        private readonly Dictionary<string, EnemyTypeAsset> enemyTypes =
            new Dictionary<string, EnemyTypeAsset>(StringComparer.Ordinal);
        private readonly Dictionary<int, int> entranceSpawnCounts = new Dictionary<int, int>();
        private readonly Dictionary<UnitLink, (Unit Unit, Action<UnitLink> OnUnbound)> enemies =
            new Dictionary<UnitLink, (Unit Unit, Action<UnitLink> OnUnbound)>();
        private readonly HashSet<string> warnings = new HashSet<string>();

        private MatchRunner attachedRunner;
        private Match match;

        /// <summary>지금 판의 웨이브 진행 상태. 새 판이 시작되기 전에는 null.</summary>
        public WaveRunner Runner { get; private set; }

        public int AliveEnemyCount => match?.Registry.CountAlive(Team.Enemy) ?? 0;

        public event Action<WaveSpawner> RunnerChanged;

        /// <summary>적을 유닛에 이은 직후 불린다. 적의 행동을 초기화하는 쪽에서 듣는다.</summary>
        public event Action<WaveSpawner, UnitLink, EnemyTypeAsset> EnemySpawned;

        private void Awake()
        {
            if (runner != null)
            {
                Attach(runner);
            }
            else
            {
                WarnOnce("MatchRunner가 비어 있다.");
            }
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        private void OnDestroy()
        {
            if (attachedRunner != null)
            {
                attachedRunner.MatchCreated -= OnMatchCreated;
            }

            ClearWave();
        }

        internal void Attach(MatchRunner target)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            if (attachedRunner == target)
            {
                return;
            }

            if (attachedRunner != null)
            {
                attachedRunner.MatchCreated -= OnMatchCreated;
            }

            attachedRunner = target;
            target.MatchCreated += OnMatchCreated;
            if (target.Current != null)
            {
                OnMatchCreated(target);
            }
            else if (match != null)
            {
                var previousRunner = Runner;
                ClearWave();
                if (previousRunner != null && Runner == null)
                {
                    RunnerChanged?.Invoke(this);
                }
            }
        }

        internal void Tick(float deltaTime)
        {
            if (match?.State == MatchState.InProgress)
            {
                Runner?.Tick(deltaTime);
            }
        }

        private void OnMatchCreated(MatchRunner source)
        {
            var nextMatch = source.Current;
            if (attachedRunner != source || ReferenceEquals(match, nextMatch))
            {
                return;
            }

            var previousRunner = Runner;
            ClearWave();

            // 반환 콜백에서 다시 재시작했다면 안쪽에서 만든 판을 유지한다.
            if (attachedRunner != source || !ReferenceEquals(nextMatch, source.Current))
            {
                return;
            }

            match = nextMatch;
            var roundAsset = round;
            if (roundAsset == null)
            {
                WarnOnce("RoundWavesAsset이 비어 있다.");
            }
            else
            {
                try
                {
                    foreach (var problem in roundAsset.Validate())
                    {
                        WarnOnce(problem.Message);
                    }

                    var sceneEntranceCount = entrances?.Length ?? 0;
                    if (roundAsset.EntranceCount != sceneEntranceCount)
                    {
                        WarnOnce($"웨이브 구성의 입구 수({roundAsset.EntranceCount})와 씬의 입구 수({sceneEntranceCount})가 다르다.");
                    }

                    if (!ReferenceEquals(match, nextMatch))
                    {
                        return;
                    }

                    var definition = roundAsset.ToDefinition();
                    var waveRunner = new WaveRunner(definition) { Repeat = repeatRound };
                    foreach (var wave in definition.Waves)
                    {
                        foreach (var entry in wave.Entries)
                        {
                            // 같은 ID가 중복돼도 인스펙터에서 먼저 나오는 에셋을 사용한다.
                            if (!enemyTypes.ContainsKey(entry.EnemyId) && roundAsset.TryFindEnemy(entry.EnemyId, out var enemy))
                            {
                                enemyTypes.Add(entry.EnemyId, enemy);
                            }
                        }
                    }

                    waveRunner.SpawnRequested += OnSpawnRequested;
                    Runner = waveRunner;
                }
                catch (ArgumentException)
                {
                    WarnOnce($"웨이브 구성 '{roundAsset.name}'을 읽을 수 없다.");
                }
            }

            if (!ReferenceEquals(previousRunner, Runner))
            {
                RunnerChanged?.Invoke(this);
            }
        }

        private void OnSpawnRequested(WaveRunner source, WaveSpawn spawn)
        {
            var currentMatch = match;
            if (source != Runner || currentMatch?.State != MatchState.InProgress)
            {
                return;
            }

            if (entrances == null || spawn.Entrance < 0 || spawn.Entrance >= entrances.Length
                || entrances[spawn.Entrance] == null)
            {
                WarnOnce($"입구 {spawn.Entrance}번이 비어 있다.");
                return;
            }

            entranceSpawnCounts.TryGetValue(spawn.Entrance, out var spawnIndex);
            entranceSpawnCounts[spawn.Entrance] = spawnIndex + 1;

            if (pool == null)
            {
                WarnOnce("PoolService가 비어 있다.");
                return;
            }

            if (!enemyTypes.TryGetValue(spawn.EnemyId, out var enemy) || enemy == null)
            {
                WarnOnce($"적 ID '{spawn.EnemyId}'를 찾을 수 없다.");
                return;
            }

            var prefab = enemy.Prefab;
            if (prefab == null)
            {
                WarnOnce($"적 '{spawn.EnemyId}'의 프리팹이 비어 있다.");
                return;
            }

            if (!TryGetDefinition(enemy, spawn.EnemyId, out var definition))
            {
                return;
            }

            var entrance = entrances[spawn.Entrance];
            var position = entrance.position + SpawnOffset(spawnIndex);
            IObjectSpawner spawner = pool;
            var instance = spawner.Spawn(prefab, position, entrance.rotation);
            if (instance == null)
            {
                return;
            }

            if (source != Runner || currentMatch.State != MatchState.InProgress)
            {
                spawner.Despawn(instance);
                return;
            }

            var link = instance.GetComponent<UnitLink>();
            if (link == null)
            {
                WarnOnce($"적 '{spawn.EnemyId}' 프리팹 최상위에 UnitLink가 없다.");
                spawner.Despawn(instance);
                return;
            }

            var readyToBind = false;
            try
            {
                if (enemies.TryGetValue(link, out var previous))
                {
                    // 풀에서 먼저 반환한 인스턴스라면 이전 유닛만 정리한다.
                    enemies.Remove(link);
                    ReleaseEnemy(link, previous, returnToPool: false);
                }
                else
                {
                    link.Unbind();
                }

                // 연결 해제나 유닛 제거 알림에서 새 판을 시작할 수 있다.
                readyToBind = source == Runner && currentMatch.State == MatchState.InProgress && link != null;
            }
            finally
            {
                if (!readyToBind && !enemies.ContainsKey(link))
                {
                    spawner.Despawn(instance);
                }
            }

            if (!readyToBind)
            {
                return;
            }

            ResetMotor(instance);
            var unit = currentMatch.Registry.Create(definition, Team.Enemy, position.ToNumerics());
            Action<UnitLink> onUnbound = unboundLink => OnEnemyUnbound(unboundLink, unit);
            enemies.Add(link, (unit, onUnbound));
            link.Unbound += onUnbound;
            try
            {
                link.Bind(unit);
            }
            catch
            {
                ReleaseTrackedEnemy(link, unit, returnToPool: true);
                throw;
            }

            if (source == Runner && link != null && ReferenceEquals(link.Unit, unit) && !unit.IsRemoved)
            {
                EnemySpawned?.Invoke(this, link, enemy);
            }
        }

        private bool TryGetDefinition(EnemyTypeAsset enemy, string id, out UnitDefinition definition)
        {
            if (definitions.TryGetValue(enemy, out definition))
            {
                return true;
            }

            if (enemy.Unit == null)
            {
                WarnOnce($"적 '{id}'의 유닛 정의가 비어 있다.");
                return false;
            }

            try
            {
                definition = enemy.Unit.ToDefinition();
            }
            catch (ArgumentException exception)
            {
                WarnOnce($"적 '{id}'의 유닛 정의를 읽을 수 없다. {exception.Message}");
                return false;
            }

            definitions.Add(enemy, definition);
            if (!definition.RemoveOnDowned)
            {
                WarnOnce($"적 '{id}'는 RemoveOnDowned가 꺼져 있어 쓰러진 채 남는다.");
            }

            return true;
        }

        private Vector3 SpawnOffset(int spawnIndex)
        {
            if (!(spawnSpread > 0f) || float.IsInfinity(spawnSpread))
            {
                return Vector3.zero;
            }

            // 일정한 각도만큼 돌려, 같은 입구에서 연달아 나와도 한 지점에 모이지 않게 한다.
            var angle = spawnIndex * GoldenAngle;
            return new Vector3((float)Math.Cos(angle), 0f, (float)Math.Sin(angle)) * spawnSpread;
        }

        private void OnEnemyUnbound(UnitLink link, Unit unit)
        {
            ReleaseTrackedEnemy(link, unit, returnToPool: unit.IsRemoved);
        }

        private void ReleaseTrackedEnemy(UnitLink link, Unit unit, bool returnToPool)
        {
            if (enemies.TryGetValue(link, out var enemy) && ReferenceEquals(enemy.Unit, unit))
            {
                enemies.Remove(link);
                ReleaseEnemy(link, enemy, returnToPool);
            }
        }

        private void ClearWave()
        {
            if (Runner != null)
            {
                Runner.SpawnRequested -= OnSpawnRequested;
            }

            Runner = null;
            match = null;
            enemyTypes.Clear();
            entranceSpawnCounts.Clear();

            if (enemies.Count == 0)
            {
                return;
            }

            // Unbound와 풀 반환을 듣는 쪽에서 다른 적을 제거하거나 새 판을 시작할 수 있다.
            var previousEnemies = new List<KeyValuePair<UnitLink, (Unit Unit, Action<UnitLink> OnUnbound)>>(enemies);
            enemies.Clear();
            foreach (var entry in previousEnemies)
            {
                try
                {
                    var link = entry.Key;
                    var enemy = entry.Value;
                    // 먼저 불린 Unbound 리스너가 새 판을 만들면 파괴 중인 링크도 이 목록에 남을 수 있다.
                    var returnToPool = enemy.Unit.IsRemoved || ReferenceEquals(link.Unit, enemy.Unit);
                    ReleaseEnemy(link, enemy, returnToPool);
                }
                catch (Exception exception)
                {
                    // 한 적의 해제 알림이 실패해도 나머지 적은 모두 돌려보낸다.
                    Debug.LogException(exception, this);
                }
            }
        }

        private void ReleaseEnemy(UnitLink link, (Unit Unit, Action<UnitLink> OnUnbound) enemy, bool returnToPool)
        {
            link.Unbound -= enemy.OnUnbound;
            try
            {
                if (ReferenceEquals(link.Unit, enemy.Unit) && !enemies.ContainsKey(link))
                {
                    link.Unbind();
                }
            }
            finally
            {
                try
                {
                    enemy.Unit.Remove();
                }
                finally
                {
                    if (returnToPool && link != null && link.Unit == null && pool != null && !enemies.ContainsKey(link))
                    {
                        ResetMotor(link.gameObject);
                        pool.Despawn(link.gameObject);
                    }
                }
            }
        }

        private static void ResetMotor(GameObject instance)
        {
            var motor = instance.GetComponent<UnitMotorDriver>();
            if (motor != null)
            {
                motor.SetIntent(MoveIntent.None);
                motor.ResetMotion();
                motor.SpeedMultiplier = 1f;
            }
        }

        private void WarnOnce(string message)
        {
            if (warnings.Add(message))
            {
                Debug.LogWarning($"WaveSpawner: {message}", this);
            }
        }
    }
}
