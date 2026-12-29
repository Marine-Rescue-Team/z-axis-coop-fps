using System;
using System.Collections.Generic;
using Game.Core;
using Game.Data;
using Game.Enemies;
using Game.MatchFlow;
using Game.Pooling;
using Game.Runtime;
using UnityEngine;

namespace Game.Waves
{
    /// <summary>
    /// 웨이브 스포너가 내보낸 적에게 행동 수치를 넣고, 적이 보는 EnemyContext에 지금 판(과 그 유닛 목록)을 넣는다.
    /// 적 종류 에셋(Data)과 적 연결부(Enemies)를 잇는 자리다. 공격 정의는 적 종류마다 한 번만 만든다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WaveEnemyInitializer : MonoBehaviour
    {
        [Tooltip("적을 내보내는 스포너. EnemySpawned를 듣는다.")]
        [SerializeField] private WaveSpawner spawner;

        [Tooltip("새 판을 알리는 MatchRunner. EnemyContext에 새 판을 넣고 판 세대를 올린다.")]
        [SerializeField] private MatchRunner runner;

        [Tooltip("적이 향할 거점과 지금 판의 유닛 목록을 든 씬 컴포넌트.")]
        [SerializeField] private EnemyContext context;

        [Tooltip("원거리 적의 투척물을 꺼내고 돌려보내는 풀.")]
        [SerializeField] private PoolService pool;

        private readonly Dictionary<EnemyTypeAsset, (AttackDefinition Attack, GateAttackerSettings Settings)> gateAttackers =
            new Dictionary<EnemyTypeAsset, (AttackDefinition Attack, GateAttackerSettings Settings)>();
        private readonly Dictionary<EnemyTypeAsset, (AttackDefinition Attack, RangedHarasserSettings Settings, GateFocusSettings Focus)> rangedHarassers =
            new Dictionary<EnemyTypeAsset, (AttackDefinition Attack, RangedHarasserSettings Settings, GateFocusSettings Focus)>();
        private readonly HashSet<string> warnings = new HashSet<string>();

        // 링크마다 마지막으로 초기화한 유닛. 한 유닛의 스폰 알림을 두 번 처리하지 않게 한다.
        private readonly Dictionary<UnitLink, Unit> initializedUnits = new Dictionary<UnitLink, Unit>();

        private WaveSpawner attachedSpawner;
        private MatchRunner attachedRunner;

        private void Awake()
        {
            Attach(spawner, runner, context, pool);
        }

        private void OnDestroy()
        {
            Detach();
        }

        /// <summary>
        /// 스포너와 MatchRunner를 듣기 시작한다. 이전에 듣던 것은 놓는다.
        /// MatchRunner에 이미 판이 있으면(이 컴포넌트가 늦게 깨어난 경우) 바로 그 판을 넣는다.
        /// </summary>
        internal void Attach(WaveSpawner targetSpawner, MatchRunner targetRunner, EnemyContext targetContext,
            PoolService targetPool = null)
        {
            Detach();
            spawner = targetSpawner;
            runner = targetRunner;
            context = targetContext;
            pool = targetPool;

            if (targetContext == null)
            {
                WarnOnce("EnemyContext가 비어 있다.");
            }

            if (targetSpawner != null)
            {
                attachedSpawner = targetSpawner;
                targetSpawner.EnemySpawned += OnEnemySpawned;
            }
            else
            {
                WarnOnce("WaveSpawner가 비어 있다.");
            }

            if (targetRunner != null)
            {
                attachedRunner = targetRunner;
                targetRunner.MatchCreated += OnMatchCreated;
                ApplyMatch(targetRunner);
            }
            else
            {
                WarnOnce("MatchRunner가 비어 있다.");
            }
        }

        /// <summary>듣기를 멈춘다. 여러 번 불러도 된다.</summary>
        internal void Detach()
        {
            if (attachedSpawner != null)
            {
                attachedSpawner.EnemySpawned -= OnEnemySpawned;
            }

            if (attachedRunner != null)
            {
                attachedRunner.MatchCreated -= OnMatchCreated;
            }

            attachedSpawner = null;
            attachedRunner = null;
            initializedUnits.Clear();
        }

        /// <summary>
        /// 적 하나를 초기화한다. 오브젝트에 붙은 행동 드라이버에 적 종류의 공격과 행동 수치를 넘긴다.
        /// 공격 데이터가 비었거나 값이 잘못됐으면 그 적 종류에 대해 경고를 한 번 남기고 초기화하지 않는다.
        /// <para>
        /// 링크에 살아 있는 유닛이 없거나, 지금 유닛으로 이미 초기화했으면 아무 일도 하지 않는다.
        /// 스폰 알림을 먼저 받은 쪽이 재시작해 같은 오브젝트가 다른 적 종류로 다시 나오면 안쪽 알림이 먼저 처리되므로,
        /// 뒤늦게 도착한 바깥 알림이 이전 적 종류의 수치로 덮어쓰지 않게 하기 위해서다.
        /// </para>
        /// </summary>
        internal void InitializeEnemy(UnitLink link, EnemyTypeAsset enemy)
        {
            if (link == null || enemy == null)
            {
                return;
            }

            var unit = link.Unit;
            if (unit == null || unit.IsRemoved
                || (initializedUnits.TryGetValue(link, out var initialized) && ReferenceEquals(initialized, unit)))
            {
                return;
            }

            initializedUnits[link] = unit;

            var gateAttacker = link.GetComponent<GateAttackerDriver>();
            var rangedHarasser = link.GetComponent<RangedHarasserDriver>();
            var bossSkills = enemy.Skills != null ? link.GetComponent<BossSkillDriver>() : null;
            if (gateAttacker == null && rangedHarasser == null && bossSkills == null)
            {
                return;
            }

            if (context == null)
            {
                WarnOnce("EnemyContext가 비어 있다.");
                return;
            }

            if (gateAttacker != null && TryGetGateAttacker(enemy, out var gateConfig))
            {
                var route = attachedSpawner != null ? attachedSpawner.RouteOf(unit) : null;
                gateAttacker.Initialize(context, gateConfig.Attack, gateConfig.Settings,
                    route != null ? route.WorldPoints() : null);
            }

            if (rangedHarasser != null)
            {
                InitializeRangedHarasser(rangedHarasser, enemy);
            }

            if (bossSkills != null)
            {
                bossSkills.Initialize(context, attachedSpawner, enemy.Skills);
            }
        }

        private bool TryGetGateAttacker(EnemyTypeAsset enemy,
            out (AttackDefinition Attack, GateAttackerSettings Settings) gateAttacker)
        {
            if (gateAttackers.TryGetValue(enemy, out gateAttacker))
            {
                return true;
            }

            if (enemy.Attack == null)
            {
                WarnOnce($"적 '{enemy.Id}'의 공격 데이터가 비어 있다.");
                return false;
            }

            try
            {
                gateAttacker = (enemy.Attack.ToDefinition(), new GateAttackerSettings(enemy.GateArrivalDelay));
            }
            catch (ArgumentException exception)
            {
                WarnOnce($"적 '{enemy.Id}'의 공격 수치를 읽을 수 없다. {exception.Message}");
                return false;
            }

            gateAttackers.Add(enemy, gateAttacker);
            return true;
        }

        /// <summary>
        /// 원거리 연결부를 초기화한다. 적 종류가 즉시 명중(EnemyTypeAsset.Hitscan, 보스의 총)이면 투척물과 풀 없이 넘긴다.
        /// </summary>
        private void InitializeRangedHarasser(RangedHarasserDriver driver, EnemyTypeAsset enemy)
        {
            GameObject projectile = null;
            if (!enemy.Hitscan)
            {
                if (pool == null)
                {
                    WarnOnce("투척물 PoolService가 비어 있다.");
                    return;
                }

                projectile = enemy.ProjectilePrefab;
                if (projectile == null)
                {
                    WarnOnce($"적 '{enemy.Id}'의 투척물 프리팹이 비어 있다.");
                    return;
                }

                if (projectile.GetComponent<EnemyProjectile>() == null)
                {
                    WarnOnce($"적 '{enemy.Id}'의 투척물 프리팹 최상위에 EnemyProjectile이 없다.");
                    return;
                }
            }

            if (!rangedHarassers.TryGetValue(enemy, out var rangedConfig))
            {
                if (enemy.Attack == null)
                {
                    WarnOnce($"적 '{enemy.Id}'의 공격 데이터가 비어 있다.");
                    return;
                }

                try
                {
                    rangedConfig = (enemy.Attack.ToDefinition(), enemy.ToRangedHarasserSettings(),
                        enemy.ToGateFocusSettings());
                }
                catch (ArgumentException exception)
                {
                    WarnOnce($"적 '{enemy.Id}'의 원거리 공격 수치를 읽을 수 없다. {exception.Message}");
                    return;
                }

                rangedHarassers.Add(enemy, rangedConfig);
            }

            driver.Initialize(context, rangedConfig.Attack, rangedConfig.Settings, projectile,
                projectile != null ? pool : null, rangedConfig.Focus);
        }

        private void OnEnemySpawned(WaveSpawner source, UnitLink link, EnemyTypeAsset enemy)
        {
            InitializeEnemy(link, enemy);
        }

        private void OnMatchCreated(MatchRunner source)
        {
            // 이전 판의 유닛은 다시 나오지 않으므로 기억을 비운다(파괴된 링크도 함께 놓는다).
            initializedUnits.Clear();
            ApplyMatch(source);
        }

        private void ApplyMatch(MatchRunner source)
        {
            if (context != null)
            {
                context.SetMatch(source.Current);
            }
        }

        private void WarnOnce(string message)
        {
            if (warnings.Add(message))
            {
                Debug.LogWarning($"WaveEnemyInitializer: {message}", this);
            }
        }
    }
}
