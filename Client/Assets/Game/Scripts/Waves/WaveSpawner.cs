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
    /// <summary>
    /// 한 판의 스폰 일정과 풀을 잇는다. 새 판이 시작되면 이전 판의 적을 돌려보낸다.
    /// <para>
    /// 쓰러진 몸(#145): 내보낸 적이 쓰러지면 적 종류의 남는 시간(EnemyTypeAsset.CorpseLingerTime) 뒤에 그 유닛을 제거한다.
    /// 제거되면 연결이 풀려 풀로 돌아간다(살아 있을 때 제거된 적과 같은 길). 남는 동안 몸 콜라이더는 UnitLink(DownedBodyColliders)가 꺼 두고,
    /// 쓰러진 유닛은 피해를 받지 않으며 두뇌도 움직이거나 공격하지 않는다.
    /// 시간은 Tick의 deltaTime으로 재며, 판이 끝난 뒤(승패 뒤)에도 흘러 남은 몸은 제때 사라진다. 웨이브 진행은 판이 끝나면 멈춘다.
    /// 새 판, 스포너가 꺼지거나 파괴될 때는 남아 있던 몸을 바로 치우고, 꺼져 있는 동안 쓰러진 적은 타이머 없이 바로 제거한다.
    /// 남는 중에 되살아나면 타이머를 버리고, 다시 쓰러지면 처음부터 잰다. 쓰러짐 알림 안에서는 제거하지 않는다(남는 시간 0이면 다음 Tick).
    /// 유닛 정의의 RemoveOnDowned가 켜져 있으면 코어가 쓰러진 순간 제거하므로 남는 시간은 쓰이지 않는다.
    /// </para>
    /// <para>
    /// HUD: 웨이브 진행(Runner)이 바뀔 때마다 그 뷰를 MatchViews.Waves에 넣는다. 진행이 없어지면(파괴 포함) 자기가 넣은 뷰가 그대로 있을 때만 비운다.
    /// 라운드 진행(#196): MatchRunner에 판 계획이 있으면 그 판의 RoundFlow를 흘리고, 라운드마다 바뀌는 WaveRunner의 생성 요청과
    /// 보스 구간의 보스 생성 요청을 받아 적을 내보낸다. 내보낸 보스는 RoundFlow.TrackBoss로 알려 준다.
    /// 보스 구간 구성이 있으면(#254) 보스 구간에 RoundFlow.Waves가 그 WaveRunner로 바뀌고, 일반 적과 같은 길로 내보낸다.
    /// 이때 round와 repeatRound는 쓰지 않는다. 판 계획이 없으면(개발 씬) 전처럼 round 하나를 돌린다.
    /// </para>
    /// <para>
    /// 인원별 보정(#197): 판 계획이 있으면 일반 적의 수는 RoundFlow가 보정한 WaveRunner에서 이미 줄어 있고,
    /// 보스의 최대 체력은 여기서 RoundFlow.PlayerScale로 줄인다(PlayerCountScaling.ScaleBoss). 판 계획이 없으면 보정하지 않는다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WaveSpawner : MonoBehaviour
    {
        [Tooltip("새 판을 알리고 그 판의 유닛 목록을 제공하는 MatchRunner.")]
        [SerializeField] private MatchRunner runner;

        [Tooltip("MatchRunner에 판 계획이 없을 때(개발 씬) 돌릴 일반 구간의 웨이브 구성. 판 계획이 있으면 쓰지 않는다.")]
        [SerializeField] private RoundWavesAsset round;

        [Tooltip("웨이브 구성에 적힌 입구 번호 순서대로 지정한다.")]
        [SerializeField] private Transform[] entrances = Array.Empty<Transform>();

        [Tooltip("적 프리팹을 꺼내고 돌려보내는 풀.")]
        [SerializeField] private PoolService pool;

        [Tooltip("같은 입구에서 나오는 적의 수평 흩기 반경(m).")]
        [SerializeField, Min(0f)] private float spawnSpread = 1f;

        [Tooltip("개발 씬용. 판 계획이 없을 때 켜면 일반 구간의 적이 다 나온 순간 같은 웨이브 구성을 처음부터 반복한다.")]
        [SerializeField] private bool repeatRound;

        private const double GoldenAngle = 2.399963229728653;

        private readonly Dictionary<EnemyTypeAsset, UnitDefinition> definitions =
            new Dictionary<EnemyTypeAsset, UnitDefinition>();
        private readonly Dictionary<string, EnemyTypeAsset> enemyTypes =
            new Dictionary<string, EnemyTypeAsset>(StringComparer.Ordinal);
        private readonly Dictionary<int, int> entranceSpawnCounts = new Dictionary<int, int>();
        private readonly Dictionary<UnitLink, (Unit Unit, Action<UnitLink> OnUnbound, Action<Unit> OnDowned, Action<Unit> OnRevived)> enemies =
            new Dictionary<UnitLink, (Unit Unit, Action<UnitLink> OnUnbound, Action<Unit> OnDowned, Action<Unit> OnRevived)>();
        private readonly HashSet<string> warnings = new HashSet<string>();

        // 입구에서 나온 적이 따라갈 진입 경로(#362). 경로가 있는 입구에서 나온, 아직 내보낸 채인 유닛만 있다.
        private readonly Dictionary<Unit, EntranceRoute> routes = new Dictionary<Unit, EntranceRoute>();

        // 쓰러진 채 남아 있는 몸(연결된 오브젝트와 유닛)과 사라지기까지 남은 시간, 초. 모두 enemies에 있는 유닛이다.
        private readonly List<(UnitLink Link, Unit Unit, float Remaining)> corpses =
            new List<(UnitLink Link, Unit Unit, float Remaining)>();

        // 이번 스텝에 시간이 다 된 몸. 프레임마다 새로 만들지 않고 다시 쓴다.
        private readonly List<Unit> dueCorpses = new List<Unit>();
        private bool tickingCorpses;

        private MatchRunner attachedRunner;
        private Match match;

        // 지금 판의 라운드 진행. 판 계획이 없으면 null이고 Runner 하나만 돌린다.
        private RoundFlow flow;

        private WaveRunner currentRunner;
        private IWaveView waveView;

        /// <summary>
        /// 지금 판의 웨이브 진행 상태. 새 판이 시작되기 전에는 null.
        /// 라운드 진행이 있으면 지금 라운드의 것이고, 라운드가 바뀌면 바뀐다(RunnerChanged).
        /// </summary>
        public WaveRunner Runner
        {
            get => currentRunner;
            private set
            {
                if (waveView != null && ReferenceEquals(MatchViews.Waves, waveView))
                {
                    MatchViews.Waves = null;
                }

                currentRunner = value;
                waveView = value != null ? new CoreWaveView(value) : null;
                if (waveView != null)
                {
                    MatchViews.Waves = waveView;
                }
            }
        }

        /// <summary>
        /// 지금 판에서 살아 있는(Alive) 적 수. 판이 없으면 0.
        /// 쓰러진 채 남아 있는 몸은 사라지기 전이어도 세지 않는다(UnitRegistry.CountAlive는 Alive 상태만 센다).
        /// </summary>
        public int AliveEnemyCount => match?.Registry.CountAlive(Team.Enemy) ?? 0;

        /// <summary>쓰러진 채 남아 있어 사라지기를 기다리는 몸의 수(테스트용).</summary>
        internal int LingeringBodyCount => corpses.Count;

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

        private void OnDisable()
        {
            // 꺼진 동안은 시간이 흐르지 않으므로 타이머를 남기지 않고 남아 있던 몸을 바로 치운다.
            RemoveAllCorpses();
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
                if (flow != null)
                {
                    flow.Tick(deltaTime);
                }
                else
                {
                    Runner?.Tick(deltaTime);
                }
            }

            // 웨이브 다음에 몸을 치운다. 제거 알림에서 새 판이 시작돼도 새 판의 웨이브가 이번 스텝의 시간을 받지 않는다.
            TickCorpses(deltaTime);
        }

        /// <summary>
        /// 남아 있는 몸의 시간을 줄이고 다 된 몸의 유닛을 제거한다. 판이 끝난 뒤에도 돈다.
        /// 0 이하, NaN, 무한대는 WaveRunner.Tick과 같이 무시한다.
        /// 제거 알림(Unbound → 풀 반환)을 듣는 쪽이 다른 적을 제거하거나 새 판을 시작할 수 있어, 다 된 몸을 먼저 모은 뒤 하나씩 다시 확인한다.
        /// 그 알림 안에서 다시 Tick을 부르면 몸은 바깥 호출이 마저 처리한다(안쪽은 웨이브만 진행한다).
        /// </summary>
        private void TickCorpses(float deltaTime)
        {
            if (tickingCorpses || corpses.Count == 0 || !(deltaTime > 0f) || float.IsInfinity(deltaTime))
            {
                return;
            }

            tickingCorpses = true;
            try
            {
                for (var index = 0; index < corpses.Count; index++)
                {
                    var corpse = corpses[index];
                    corpse.Remaining -= deltaTime;
                    corpses[index] = corpse;
                    if (corpse.Remaining <= 0f)
                    {
                        dueCorpses.Add(corpse.Unit);
                    }
                }

                foreach (var unit in dueCorpses)
                {
                    // 앞선 제거의 알림에서 이 몸이 이미 치워졌거나(새 판 등), 되살아났다 다시 쓰러져 시간이 새로 시작됐을 수 있다.
                    var index = FindCorpse(unit);
                    if (index < 0 || corpses[index].Remaining > 0f)
                    {
                        continue;
                    }

                    var link = corpses[index].Link;
                    corpses.RemoveAt(index);
                    try
                    {
                        RemoveBody(link, unit);
                    }
                    catch (Exception exception)
                    {
                        // 한 몸의 제거 알림이 실패해도 나머지 몸은 치운다.
                        Debug.LogException(exception, this);
                    }
                }
            }
            finally
            {
                dueCorpses.Clear();
                tickingCorpses = false;
            }
        }

        /// <summary>남아 있는 몸을 시간과 관계없이 모두 제거한다. 제거 알림에서 몸이 더 생겨도 함께 치운다.</summary>
        private void RemoveAllCorpses()
        {
            while (corpses.Count > 0)
            {
                var last = corpses.Count - 1;
                var corpse = corpses[last];
                corpses.RemoveAt(last);
                try
                {
                    RemoveBody(corpse.Link, corpse.Unit);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception, this);
                }
            }
        }

        /// <summary>
        /// 타이머를 이미 버린 몸 하나를 제거하고 풀로 돌려보낸다.
        /// 지금 살아 있으면(되살아남 알림을 앞선 구독자의 예외로 놓친 경우) 제거하지 않는다. 타이머만 버린 것으로 끝난다.
        /// Removed를 UnitLink보다 먼저 듣는 쪽(UnitRegistry.UnitRemoved 등)이 예외를 던지면 연결이 풀리지 않으므로,
        /// 제거한 뒤에도 아직 추적 중이면 여기서 연결을 풀고 풀로 돌려보낸다. 예외는 그대로 호출자에게 간다.
        /// </summary>
        private void RemoveBody(UnitLink link, Unit unit)
        {
            if (!unit.IsRemoved && unit.State != UnitLifeState.Downed)
            {
                return;
            }

            try
            {
                unit.Remove();
            }
            finally
            {
                if (unit.IsRemoved)
                {
                    ReleaseTrackedEnemy(link, unit, returnToPool: true);
                }
            }
        }

        private int FindCorpse(Unit unit)
        {
            for (var index = 0; index < corpses.Count; index++)
            {
                if (ReferenceEquals(corpses[index].Unit, unit))
                {
                    return index;
                }
            }

            return -1;
        }

        private void RemoveCorpse(Unit unit)
        {
            var index = FindCorpse(unit);
            if (index >= 0)
            {
                corpses.RemoveAt(index);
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
            if (source.Rounds != null)
            {
                AttachFlow(source.Rounds, source.Plan);
            }
            else
            {
                AttachSingleRound(nextMatch);
            }

            // 경고 출력 등에서 다시 새 판이 시작됐다면 안쪽 호출이 이미 알렸다.
            if (!ReferenceEquals(match, nextMatch))
            {
                return;
            }

            if (!ReferenceEquals(previousRunner, Runner))
            {
                RunnerChanged?.Invoke(this);
            }
        }

        /// <summary>판 계획이 없을 때: round 하나를 돌린다(repeatRound면 반복).</summary>
        private void AttachSingleRound(Match nextMatch)
        {
            var roundAsset = round;
            if (roundAsset == null)
            {
                WarnOnce("RoundWavesAsset이 비어 있다.");
            }
            else
            {
                try
                {
                    WarnProblems(roundAsset);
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
        }

        /// <summary>판 계획이 있을 때: 그 판의 라운드 진행을 듣고 지금 라운드의 WaveRunner에 붙는다.</summary>
        private void AttachFlow(RoundFlow nextFlow, MatchPlanAsset plan)
        {
            flow = nextFlow;
            flow.SectionChanged += OnSectionChanged;
            flow.BossSpawnRequested += OnBossSpawnRequested;
            for (var index = 0; index < (plan != null ? plan.RoundCount : 0); index++)
            {
                var roundAsset = plan.GetWaves(index);
                if (roundAsset != null)
                {
                    WarnProblems(roundAsset);
                }

                var bossWavesAsset = plan.GetBossWaves(index);
                if (bossWavesAsset != null)
                {
                    WarnProblems(bossWavesAsset);
                }
            }

            SetRunner(flow.Waves);
        }

        private void WarnProblems(RoundWavesAsset roundAsset)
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
        }

        private void SetRunner(WaveRunner next)
        {
            if (Runner != null)
            {
                Runner.SpawnRequested -= OnSpawnRequested;
            }

            Runner = next;
            if (Runner != null)
            {
                Runner.SpawnRequested += OnSpawnRequested;
            }
        }

        /// <summary>
        /// 새 라운드가 시작되거나 보스 구간 구성이 있는 보스 구간이 시작되면(#254) 그 WaveRunner로 바꾼다. 남아 있는 적은 그대로 둔다.
        /// </summary>
        private void OnSectionChanged(RoundFlow source)
        {
            if (source != flow || ReferenceEquals(source.Waves, Runner))
            {
                return;
            }

            SetRunner(source.Waves);
            RunnerChanged?.Invoke(this);
        }

        private void OnBossSpawnRequested(RoundFlow source, BossSpawn boss)
        {
            if (source != flow)
            {
                return;
            }

            var unit = SpawnEnemy(source, boss.EnemyId, boss.Entrance, source.PlayerScale);
            if (unit != null && source == flow)
            {
                source.TrackBoss(unit);
            }
        }

        private void OnSpawnRequested(WaveRunner source, WaveSpawn spawn)
        {
            if (source != Runner)
            {
                return;
            }

            // 라운드 진행이 있으면 같은 판인지는 RoundFlow로 확인한다(생성 중에 라운드가 바뀌지는 않는다).
            SpawnEnemy(flow != null ? (object)flow : source, spawn.EnemyId, spawn.Entrance);
        }

        /// <summary>
        /// 적 하나를 입구에서 꺼내 지금 판의 유닛에 잇는다. 이은 유닛을 돌려주고, 내보내지 못했으면 null.
        /// source는 요청한 쪽(WaveRunner 또는 RoundFlow)이다. 알림 안에서 새 판이 시작돼 지금 것이 아니게 되면 멈춘다.
        /// </summary>
        /// <param name="healthScale">최대 체력에 곱할 인원별 보정. 보스만 넘기고, 일반 적은 1.</param>
        private Unit SpawnEnemy(object source, string enemyId, int entranceIndex, float healthScale = 1f)
        {
            var currentMatch = match;
            if (!IsCurrentSource(source) || currentMatch?.State != MatchState.InProgress)
            {
                return null;
            }

            if (entrances == null || entranceIndex < 0 || entranceIndex >= entrances.Length
                || entrances[entranceIndex] == null)
            {
                WarnOnce($"입구 {entranceIndex}번이 비어 있다.");
                return null;
            }

            entranceSpawnCounts.TryGetValue(entranceIndex, out var spawnIndex);
            entranceSpawnCounts[entranceIndex] = spawnIndex + 1;

            if (pool == null)
            {
                WarnOnce("PoolService가 비어 있다.");
                return null;
            }

            if (!TryGetEnemyType(enemyId, out var enemy))
            {
                WarnOnce($"적 ID '{enemyId}'를 찾을 수 없다.");
                return null;
            }

            var entrance = entrances[entranceIndex];
            return SpawnAt(source, enemy, entrance.position + SpawnOffset(spawnIndex), entrance.rotation, healthScale,
                entrance.GetComponent<EntranceRoute>());
        }

        /// <summary>그 유닛이 나온 입구의 진입 경로. 입구에서 나오지 않았거나(보스가 부른 적) 입구에 경로가 없으면 null.</summary>
        public EntranceRoute RouteOf(Unit unit)
        {
            return unit != null && routes.TryGetValue(unit, out var route) ? route : null;
        }

        /// <summary>지금 판의 인원별 보정. 판 계획이 없으면 보정하지 않으므로 1.</summary>
        public float PlayerScale => flow?.PlayerScale ?? 1f;

        /// <summary>
        /// 보스의 기술이 부르는 적(#354)을 정한 자리에 내보낸다. 웨이브의 적과 같은 길로 나와 같은 규칙(쓰러진 몸, 새 판에서 치우기,
        /// 클라에 알리기)을 따르고, 웨이브 진행에는 세지 않는다. 판이 진행 중이 아니거나 내보내지 못했으면 null.
        /// </summary>
        /// <param name="healthScale">최대 체력에 곱할 인원별 보정. 일반 적은 1.</param>
        public Unit Summon(EnemyTypeAsset enemy, Vector3 position, Quaternion rotation, float healthScale = 1f)
        {
            if (enemy == null)
            {
                return null;
            }

            if (pool == null)
            {
                WarnOnce("PoolService가 비어 있다.");
                return null;
            }

            return SpawnAt(flow != null ? (object)flow : Runner, enemy, position, rotation, healthScale);
        }

        private Unit SpawnAt(object source, EnemyTypeAsset enemy, Vector3 position, Quaternion rotation, float healthScale,
            EntranceRoute route = null)
        {
            var currentMatch = match;
            if (!IsCurrentSource(source) || currentMatch?.State != MatchState.InProgress)
            {
                return null;
            }

            var enemyId = enemy.Id;
            var prefab = enemy.Prefab;
            if (prefab == null)
            {
                WarnOnce($"적 '{enemyId}'의 프리팹이 비어 있다.");
                return null;
            }

            if (!TryGetDefinition(enemy, enemyId, out var definition))
            {
                return null;
            }

            definition = PlayerCountScaling.ScaleBoss(definition, healthScale);

            IObjectSpawner spawner = pool;
            var instance = spawner.Spawn(prefab, position, rotation);
            if (instance == null)
            {
                return null;
            }

            if (!IsCurrentSource(source) || currentMatch.State != MatchState.InProgress)
            {
                spawner.Despawn(instance);
                return null;
            }

            var link = instance.GetComponent<UnitLink>();
            if (link == null)
            {
                WarnOnce($"적 '{enemyId}' 프리팹 최상위에 UnitLink가 없다.");
                spawner.Despawn(instance);
                return null;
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
                readyToBind = IsCurrentSource(source) && currentMatch.State == MatchState.InProgress && link != null;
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
                return null;
            }

            ResetMotor(instance);
            var unit = currentMatch.Registry.Create(definition, Team.Enemy, position.ToNumerics());
            Action<UnitLink> onUnbound = unboundLink => OnEnemyUnbound(unboundLink, unit);
            var lingerTime = enemy.CorpseLingerTime;
            Action<Unit> onDowned = downed => OnEnemyDowned(link, downed, lingerTime);
            Action<Unit> onRevived = revived => OnEnemyRevived(link, revived);
            enemies.Add(link, (unit, onUnbound, onDowned, onRevived));
            if (route != null)
            {
                routes.Add(unit, route);
            }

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

            // 연결한 뒤에 들어, 쓰러짐 알림은 연결부(UnitLink)와 표시(UnitFeedback)가 먼저 받는다.
            // 쓰러짐 알림 안에서는 제거하지 않고 타이머만 넣으므로(남는 시간 0이어도 다음 Tick에 제거),
            // 이 뒤에 Downed를 구독한 쪽(EnemySpawned를 듣는 쪽 등)도 아직 제거되지 않은 유닛을 받는다.
            if (IsTracked(link, unit) && !unit.IsRemoved)
            {
                unit.Downed += onDowned;
                unit.Revived += onRevived;

                // 연결 알림을 듣는 쪽이 그 안에서 쓰러뜨렸으면 놓친 쓰러짐을 여기서 받는다.
                if (unit.State == UnitLifeState.Downed)
                {
                    onDowned(unit);
                }
            }

            if (IsCurrentSource(source) && link != null && ReferenceEquals(link.Unit, unit) && !unit.IsRemoved)
            {
                EnemySpawned?.Invoke(this, link, enemy);
            }

            return IsTracked(link, unit) && !unit.IsRemoved ? unit : null;
        }

        private bool IsCurrentSource(object source)
        {
            return source != null && (flow != null ? ReferenceEquals(source, flow) : ReferenceEquals(source, Runner));
        }

        /// <summary>
        /// 적 ID의 적 종류 에셋. 판 계획이 있으면 계획(보스, 각 라운드의 웨이브 구성)에서 찾아 기억해 둔다.
        /// 판 계획이 없으면 판을 시작할 때 웨이브 구성에서 모아 둔 것만 쓴다.
        /// </summary>
        private bool TryGetEnemyType(string enemyId, out EnemyTypeAsset enemy)
        {
            if (enemyTypes.TryGetValue(enemyId, out enemy) && enemy != null)
            {
                return true;
            }

            var plan = flow != null && attachedRunner != null ? attachedRunner.Plan : null;
            if (plan != null && plan.TryFindEnemy(enemyId, out enemy) && enemy != null)
            {
                enemyTypes[enemyId] = enemy;
                return true;
            }

            enemy = null;
            return false;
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

        /// <summary>
        /// 내보낸 적이 쓰러졌다. 쓰러질 때마다 남는 시간을 처음부터 잰다(되살아난 알림 안에서 다시 쓰러진 경우도 새 쓰러짐이다).
        /// 남는 시간이 0 이하, NaN, 무한대이면 0으로 본다: 알림 안에서는 제거하지 않고 다음 Tick에 제거한다.
        /// 스포너가 꺼져 있거나 오브젝트가 비활성이면 Tick이 돌지 않으므로 타이머 없이 바로 제거한다.
        /// </summary>
        private void OnEnemyDowned(UnitLink link, Unit unit, float lingerTime)
        {
            if (!IsTracked(link, unit) || unit.IsRemoved || unit.State != UnitLifeState.Downed)
            {
                return;
            }

            RemoveCorpse(unit);
            if (!enabled || !gameObject.activeInHierarchy)
            {
                RemoveBody(link, unit);
                return;
            }

            var remaining = lingerTime > 0f && !float.IsInfinity(lingerTime) ? lingerTime : 0f;
            corpses.Add((link, unit, remaining));
        }

        /// <summary>
        /// 내보낸 적이 되살아났다. 지금 살아 있을 때만 재던 시간을 버린다.
        /// 앞선 구독자가 이 알림 안에서 다시 쓰러뜨렸으면 이 알림은 늦게 도착한 것이라 새 쓰러짐의 타이머를 그대로 둔다.
        /// </summary>
        private void OnEnemyRevived(UnitLink link, Unit unit)
        {
            if (IsTracked(link, unit) && unit.State == UnitLifeState.Alive)
            {
                RemoveCorpse(unit);
            }
        }

        private bool IsTracked(UnitLink link, Unit unit)
        {
            return enemies.TryGetValue(link, out var enemy) && ReferenceEquals(enemy.Unit, unit);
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

            if (flow != null)
            {
                flow.SectionChanged -= OnSectionChanged;
                flow.BossSpawnRequested -= OnBossSpawnRequested;
            }

            Runner = null;
            flow = null;
            match = null;
            enemyTypes.Clear();
            entranceSpawnCounts.Clear();

            // 남아 있던 몸은 아래에서 다른 적과 함께 제거돼 풀로 돌아간다. 타이머는 여기서 모두 버린다.
            corpses.Clear();

            if (enemies.Count == 0)
            {
                return;
            }

            // Unbound와 풀 반환을 듣는 쪽에서 다른 적을 제거하거나 새 판을 시작할 수 있다.
            var previousEnemies =
                new List<KeyValuePair<UnitLink, (Unit Unit, Action<UnitLink> OnUnbound, Action<Unit> OnDowned, Action<Unit> OnRevived)>>(enemies);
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

        private void ReleaseEnemy(UnitLink link, (Unit Unit, Action<UnitLink> OnUnbound, Action<Unit> OnDowned, Action<Unit> OnRevived) enemy,
            bool returnToPool)
        {
            routes.Remove(enemy.Unit);
            enemy.Unit.Downed -= enemy.OnDowned;
            enemy.Unit.Revived -= enemy.OnRevived;
            RemoveCorpse(enemy.Unit);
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
