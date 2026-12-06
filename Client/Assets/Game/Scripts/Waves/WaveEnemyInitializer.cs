using System;
using System.Collections.Generic;
using Game.Core;
using Game.Data;
using Game.Enemies;
using Game.MatchFlow;
using Game.Runtime;
using UnityEngine;

namespace Game.Waves
{
    /// <summary>
    /// 웨이브 스포너가 내보낸 적에게 행동 수치를 넣고, 적이 보는 EnemyContext에 지금 판의 유닛 목록을 넣는다.
    /// 적 종류 에셋(Data)과 적 연결부(Enemies)를 잇는 자리다. 공격 정의는 적 종류마다 한 번만 만든다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WaveEnemyInitializer : MonoBehaviour
    {
        [Tooltip("적을 내보내는 스포너. EnemySpawned를 듣는다.")]
        [SerializeField] private WaveSpawner spawner;

        [Tooltip("새 판을 알리는 MatchRunner. 판마다 그 판의 UnitRegistry를 EnemyContext에 넣는다.")]
        [SerializeField] private MatchRunner runner;

        [Tooltip("적이 향할 거점과 지금 판의 유닛 목록을 든 씬 컴포넌트.")]
        [SerializeField] private EnemyContext context;

        private readonly Dictionary<EnemyTypeAsset, (AttackDefinition Attack, GateAttackerSettings Settings)> gateAttackers =
            new Dictionary<EnemyTypeAsset, (AttackDefinition Attack, GateAttackerSettings Settings)>();
        private readonly HashSet<string> warnings = new HashSet<string>();

        private WaveSpawner attachedSpawner;
        private MatchRunner attachedRunner;

        private void Awake()
        {
            Attach(spawner, runner, context);
        }

        private void OnDestroy()
        {
            Detach();
        }

        /// <summary>
        /// 스포너와 MatchRunner를 듣기 시작한다. 이전에 듣던 것은 놓는다.
        /// MatchRunner에 이미 판이 있으면(이 컴포넌트가 늦게 깨어난 경우) 바로 그 판의 유닛 목록을 넣는다.
        /// </summary>
        internal void Attach(WaveSpawner targetSpawner, MatchRunner targetRunner, EnemyContext targetContext)
        {
            Detach();
            spawner = targetSpawner;
            runner = targetRunner;
            context = targetContext;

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
                ApplyRegistry(targetRunner);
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
        }

        /// <summary>
        /// 적 하나를 초기화한다. 오브젝트에 GateAttackerDriver가 있으면 적 종류의 공격 수치와 도착 지연으로 Initialize한다.
        /// 공격 데이터가 비었거나 값이 잘못됐으면 그 적 종류에 대해 경고를 한 번 남기고 초기화하지 않는다.
        /// </summary>
        internal void InitializeEnemy(UnitLink link, EnemyTypeAsset enemy)
        {
            if (link == null || enemy == null)
            {
                return;
            }

            var driver = link.GetComponent<GateAttackerDriver>();
            if (driver == null)
            {
                return;
            }

            if (context == null)
            {
                WarnOnce("EnemyContext가 비어 있다.");
                return;
            }

            if (TryGetGateAttacker(enemy, out var gateAttacker))
            {
                driver.Initialize(context, gateAttacker.Attack, gateAttacker.Settings);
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

        private void OnEnemySpawned(WaveSpawner source, UnitLink link, EnemyTypeAsset enemy)
        {
            InitializeEnemy(link, enemy);
        }

        private void OnMatchCreated(MatchRunner source)
        {
            ApplyRegistry(source);
        }

        private void ApplyRegistry(MatchRunner source)
        {
            if (context != null)
            {
                context.SetRegistry(source.Current?.Registry);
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
