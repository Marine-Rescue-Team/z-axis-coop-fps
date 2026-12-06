using System;
using System.Collections.Generic;
using Game.Core;
using Game.Pooling;
using Game.Runtime;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 피폐한 키다리의 연결부. 두뇌가 고른 방향으로 움직이고, 다가갈 때만 길찾기를 쓴다.
    /// Initialize와 유닛 연결의 순서는 상관없다. 연결이 풀리면 두뇌를 버린다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitLink), typeof(UnitMotorDriver), typeof(EnemyNavigator))]
    public sealed class RangedHarasserDriver : MonoBehaviour
    {
        [Tooltip("플레이어 쪽으로 몸을 돌리는 속도, 도/초.")]
        [SerializeField, Min(0f)] private float turnSpeed = 540f;

        private readonly List<Unit> players = new List<Unit>(4);
        private UnitLink link;
        private UnitMotorDriver motor;
        private EnemyNavigator navigator;
        private bool approaching;

        private EnemyContext context;
        private AttackDefinition attackDefinition;
        private RangedHarasserSettings settings;
        private GameObject projectilePrefab;
        private IObjectSpawner spawner;
        private Attack currentAttack;

        /// <summary>지금 두뇌. 유닛 연결 전이나 Initialize 전이면 null.</summary>
        public RangedHarasserBrain Brain { get; private set; }

        public EnemyContext Context => context;

        /// <summary>마지막으로 UnitMotorDriver에 넣은 의도(테스트용).</summary>
        internal MoveIntent LastIntent { get; private set; }

        /// <summary>스폰할 때 대상과 공격 수치, 투척물의 생성·회수 창구를 넣는다.</summary>
        public void Initialize(EnemyContext enemyContext, AttackDefinition attack, RangedHarasserSettings harasserSettings,
            GameObject projectilePrefab, IObjectSpawner spawner)
        {
            if (enemyContext == null)
            {
                throw new ArgumentNullException(nameof(enemyContext));
            }

            if (attack == null)
            {
                throw new ArgumentNullException(nameof(attack));
            }

            if (harasserSettings == null)
            {
                throw new ArgumentNullException(nameof(harasserSettings));
            }

            if (projectilePrefab == null)
            {
                throw new ArgumentNullException(nameof(projectilePrefab));
            }

            if (spawner == null)
            {
                throw new ArgumentNullException(nameof(spawner));
            }

            context = enemyContext;
            attackDefinition = attack;
            settings = harasserSettings;
            this.projectilePrefab = projectilePrefab;
            this.spawner = spawner;

            EnsureComponents();
            RebuildBrain();
        }

        private void Awake()
        {
            EnsureComponents();
        }

        private void OnDestroy()
        {
            if (link != null)
            {
                link.Bound -= OnBound;
                link.Unbound -= OnUnbound;
            }

            DropBrain();
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        /// <summary>한 스텝. 가장 가까운 플레이어를 골라 두뇌의 결정을 이동과 회전에 옮긴다.</summary>
        internal void Step(float deltaTime)
        {
            EnsureComponents();
            var brain = Brain;
            if (brain == null || context == null)
            {
                StopApproach();
                SetIntent(MoveIntent.None);
                return;
            }

            var registry = context.Registry;
            var target = registry == null ? null : TargetSelector.NearestAlivePlayer(registry, link.Unit.Position, players);
            var targetPosition = target?.Position;
            var decision = brain.Tick(deltaTime, targetPosition);
            // 즉시 폭발에서 판이 바뀌면 그 전에 내린 이동 결정은 버린다.
            if (brain != Brain)
            {
                return;
            }

            if (!targetPosition.HasValue || decision.State == RangedHarasserState.Idle)
            {
                StopApproach();
                SetIntent(MoveIntent.None);
                return;
            }

            var position = transform.position;
            var destination = targetPosition.Value.ToUnity();
            if (decision.State == RangedHarasserState.Approach)
            {
                approaching = true;
                var direction = navigator.Steer(position, destination, deltaTime);
                SetIntent(new MoveIntent(direction.ToNumerics(), false));
            }
            else
            {
                StopApproach();
                SetIntent(new MoveIntent(decision.Direction, false));
            }

            Face(EnemyNavigator.HorizontalDirection(position, destination), deltaTime);
        }

        // 에디트 모드 테스트에서는 Awake가 불리지 않으므로 처음 쓸 때 찾는다.
        private void EnsureComponents()
        {
            if (link != null)
            {
                return;
            }

            link = GetComponent<UnitLink>();
            motor = GetComponent<UnitMotorDriver>();
            navigator = GetComponent<EnemyNavigator>();
            link.Bound += OnBound;
            link.Unbound += OnUnbound;
        }

        private void RebuildBrain()
        {
            DropBrain();
            SetIntent(MoveIntent.None);

            var unit = link.Unit;
            if (unit == null || attackDefinition == null || settings == null || spawner == null)
            {
                return;
            }

            currentAttack = new Attack(unit, attackDefinition);
            Brain = new RangedHarasserBrain(unit, currentAttack, settings);
            Brain.Thrown += OnThrown;
        }

        private void DropBrain()
        {
            if (Brain != null)
            {
                Brain.Thrown -= OnThrown;
                Brain = null;
            }

            currentAttack = null;
            players.Clear();
            StopApproach();
        }

        private void StopApproach()
        {
            if (approaching && navigator != null)
            {
                navigator.ResetPath();
            }

            approaching = false;
        }

        private void SetIntent(MoveIntent intent)
        {
            LastIntent = intent;
            motor.SetIntent(intent);
        }

        private void Face(Vector3 direction, float deltaTime)
        {
            if (direction == Vector3.zero || !(deltaTime > 0f) || float.IsInfinity(deltaTime))
            {
                return;
            }

            var target = Quaternion.LookRotation(direction, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * deltaTime);
        }

        private void OnBound(UnitLink boundLink)
        {
            RebuildBrain();
        }

        private void OnUnbound(UnitLink unboundLink)
        {
            DropBrain();
            SetIntent(MoveIntent.None);
        }

        private void OnThrown(System.Numerics.Vector3 from, System.Numerics.Vector3 to, float flightTime)
        {
            var projectileSpawner = spawner;
            var attack = currentAttack;
            var projectileSettings = settings;
            var origin = from.ToUnity();
            var instance = projectileSpawner.Spawn(projectilePrefab, origin, Quaternion.identity);
            if (instance == null)
            {
                return;
            }

            if (instance.TryGetComponent<EnemyProjectile>(out var projectile))
            {
                projectile.Launch(attack, origin, to.ToUnity(), flightTime, projectileSettings, projectileSpawner);
            }
            else
            {
                projectileSpawner.Despawn(instance);
                Debug.LogWarning("RangedHarasserDriver: 투척물 프리팹에 EnemyProjectile이 없다.", this);
            }
        }
    }
}
