using System;
using System.Collections.Generic;
using Game.Core;
using Game.Pooling;
using Game.Runtime;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 거점만 공격하는 적(심술궂은 배불뚝이)의 연결부. 판단은 Core의 GateAttackerBrain이 한다.
    /// 매 스텝 거점 콜라이더의 ClosestPoint까지 수평 거리를 재서 두뇌에 넘기고,
    /// 움직여야 하면 입구의 진입 경로(#362)에서 남은 점, 없으면 거점으로 EnemyNavigator가 고른 방향을, 아니면 MoveIntent.None을 UnitMotorDriver에 넣는다.
    /// 같은 오브젝트에 BlockAvoidance가 있고 켜져 있으면 움직일 방향을 그 조향에 한 번 더 거친다(다른 유닛을 옆으로 비켜 감).
    /// 멈춰 있는 동안에는 그 조향 상태를 처음으로 되돌린다.
    /// 판이 진행 중이 아니면(끝났거나 시작 전) 멈추고 두뇌를 돌리지 않는다.
    /// <para>
    /// 두뇌는 UnitLink에 유닛이 연결돼 있고 Initialize를 받았을 때만 있다. 둘의 순서는 상관없다.
    /// 연결이 풀리면(유닛 제거 포함) 두뇌를 버린다. 다시 연결되면 새 유닛으로 새 두뇌를 만든다.
    /// 풀에 돌아가면 두뇌와 Initialize로 받은 값을 모두 버린다. 다시 꺼낸 뒤에는 Initialize를 새로 받아야 움직인다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitLink), typeof(UnitMotorDriver), typeof(EnemyNavigator))]
    public sealed class GateAttackerDriver : MonoBehaviour, IPoolable
    {
        [Tooltip("이동 방향이나 거점 쪽으로 몸을 돌리는 속도, 도/초.")]
        [SerializeField, Min(0f)] private float turnSpeed = 540f;

        private UnitLink link;
        private UnitMotorDriver motor;
        private EnemyNavigator navigator;
        private BlockAvoidance avoidance;
        private EnemyAttackFeedback feedback;
        private Attack currentAttack;
        private bool listening;

        // 이번 스텝에 잰 거점 표면의 점. 타격 표시에 쓴다.
        private Vector3 lastGatePoint;

        private EnemyContext context;
        private AttackDefinition attackDefinition;
        private GateAttackerSettings settings;
        private readonly RouteProgress route = new RouteProgress();

        /// <summary>지금 두뇌. 유닛 연결 전이나 Initialize 전이면 null.</summary>
        public GateAttackerBrain Brain { get; private set; }

        public EnemyContext Context => context;

        /// <summary>거점을 한 번 공격했다(연출용). 피해는 이미 들어간 상태다.</summary>
        public event Action<GateAttackerDriver> Attacked;

        /// <summary>마지막으로 UnitMotorDriver에 넣은 의도(테스트용).</summary>
        internal MoveIntent LastIntent { get; private set; }

        /// <summary>
        /// 대상과 공격 수치를 넣는다. 스폰할 때 한 번 부른다. 유닛이 이미 연결돼 있으면 바로 두뇌를 만들고,
        /// 아니면 연결될 때 만든다. 다시 부르면 새 수치로 두뇌를 다시 만든다(도착 지연과 공격 간격도 처음부터).
        /// </summary>
        /// <param name="routePoints">거점으로 가며 차례로 지날 점(월드). null이나 빈 목록이면 가장 짧은 길로 간다.</param>
        public void Initialize(EnemyContext enemyContext, AttackDefinition attack, GateAttackerSettings attackerSettings,
            IReadOnlyList<Vector3> routePoints = null)
        {
            if (enemyContext == null)
            {
                throw new ArgumentNullException(nameof(enemyContext));
            }

            context = enemyContext;
            attackDefinition = attack ?? throw new ArgumentNullException(nameof(attack));
            settings = attackerSettings ?? throw new ArgumentNullException(nameof(attackerSettings));
            route.Begin(routePoints);

            EnsureComponents();
            RebuildBrain();
        }

        /// <summary>풀에서 꺼낸 직후. 연결 알림을 바로 듣게 한다(에디트 모드에서는 Awake가 불리지 않는다).</summary>
        public void OnSpawned()
        {
            EnsureComponents();
        }

        /// <summary>
        /// 풀에 넣기 직전. 두뇌와 이번 스폰의 값(대상, 공격 수치, 행동 수치)을 버리고 멈춘다.
        /// 그래서 다시 꺼내 새 유닛에 연결돼도 이전 적의 수치로 두뇌를 만들지 않는다.
        /// </summary>
        public void OnDespawned()
        {
            EnsureComponents();
            DropBrain();
            context = null;
            attackDefinition = null;
            settings = null;
            route.Begin(null);
            SetIntent(MoveIntent.None);
        }

        private void Awake()
        {
            EnsureComponents();
        }

        private void OnDisable()
        {
            // 컴포넌트만 꺼져도 마지막 방향으로 계속 걷지 않게 멈춘다.
            SetIntent(MoveIntent.None);
            ResetAvoidance();
        }

        private void OnDestroy()
        {
            if (listening && link != null)
            {
                link.Bound -= OnBound;
                link.Unbound -= OnUnbound;
            }

            listening = false;
            DropBrain();
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        /// <summary>
        /// 한 스텝. 거점 콜라이더에서 가장 가까운 점을 재서 넘긴다.
        /// 콜라이더가 없거나 꺼져 있으면 거점이 없는 것으로 본다(꺼진 콜라이더의 ClosestPoint는 입력 위치를 그대로 돌려줘
        /// 거리 0으로 잘못 잰다).
        /// </summary>
        internal void Step(float deltaTime)
        {
            var gateCollider = context != null ? context.GateCollider : null;
            if (gateCollider == null || !gateCollider.enabled || !gateCollider.gameObject.activeInHierarchy)
            {
                Step(deltaTime, transform.position, false);
                return;
            }

            Step(deltaTime, gateCollider.ClosestPoint(transform.position), true);
        }

        /// <summary>한 스텝. gatePoint는 거점 표면에서 이 오브젝트에 가장 가까운 점(월드).</summary>
        internal void Step(float deltaTime, Vector3 gatePoint)
        {
            Step(deltaTime, gatePoint, true);
        }

        private void Step(float deltaTime, Vector3 gatePoint, bool hasGate)
        {
            EnsureComponents();
            var brain = Brain;
            if (brain == null || context == null || !context.IsMatchInProgress)
            {
                SetIntent(MoveIntent.None);
                ResetAvoidance();
                return;
            }

            var position = transform.position;
            lastGatePoint = gatePoint;
            var toGate = gatePoint - position;
            toGate.y = 0f;

            // 거점이 없으면 두뇌에도 대상이 없다고 넘긴다. 두뇌가 도착 상태를 버리고 멈춘다.
            var decision = hasGate
                ? brain.Tick(deltaTime, toGate.magnitude, context.GateTarget)
                : brain.Tick(deltaTime, float.NaN, null);

            // Tick 안의 피격·파괴·공격 알림을 듣는 쪽이 연결을 풀거나 새 유닛에 다시 묶었으면 이 결정은 버린다.
            if (!ReferenceEquals(Brain, brain))
            {
                return;
            }

            if (decision.ShouldMove)
            {
                var direction = navigator.Steer(position, route.Advance(position, gatePoint), deltaTime);
                route.Report(navigator.IsDestinationUnreachable, deltaTime);
                if (avoidance != null && avoidance.enabled)
                {
                    // 다른 유닛이 길을 막으면 옆으로 비켜 간다(몸으로 막기).
                    direction = avoidance.Steer(direction, deltaTime);
                }

                SetIntent(new MoveIntent(direction.ToNumerics(), false));
                Face(direction, deltaTime);
                return;
            }

            SetIntent(MoveIntent.None);
            ResetAvoidance();
            if (brain.IsInRange)
            {
                Face(toGate, deltaTime);
            }
        }

        // 에디트 모드 테스트에서는 Awake가 불리지 않으므로 처음 쓸 때 찾는다.
        private void EnsureComponents()
        {
            if (listening)
            {
                return;
            }

            link = GetComponent<UnitLink>();
            motor = GetComponent<UnitMotorDriver>();
            navigator = GetComponent<EnemyNavigator>();
            avoidance = GetComponent<BlockAvoidance>();
            feedback = GetComponent<EnemyAttackFeedback>();
            if (link != null)
            {
                link.Bound += OnBound;
                link.Unbound += OnUnbound;
                listening = true;
            }
        }

        private void RebuildBrain()
        {
            DropBrain();

            var unit = link != null ? link.Unit : null;
            if (unit == null || attackDefinition == null || settings == null)
            {
                return;
            }

            currentAttack = new Attack(unit, attackDefinition);
            Brain = new GateAttackerBrain(unit, currentAttack, settings);
            Brain.Attacked += OnBrainAttacked;
        }

        /// <summary>지금 두뇌의 공격 피해에 곱할 배율(#354 강화). 두뇌를 새로 만들면 1로 돌아간다.</summary>
        internal void SetDamageMultiplier(float multiplier)
        {
            if (currentAttack != null)
            {
                currentAttack.DamageMultiplier = multiplier;
            }
        }

        private void DropBrain()
        {
            if (Brain != null)
            {
                Brain.Attacked -= OnBrainAttacked;
                Brain = null;
            }

            currentAttack = null;
        }

        private void SetIntent(MoveIntent intent)
        {
            LastIntent = intent;
            if (motor != null)
            {
                motor.SetIntent(intent);
            }
        }

        /// <summary>멈춰 있는 동안 조향 상태가 남지 않게 한다. 다시 움직일 때 고른 쪽 없이 시작한다.</summary>
        private void ResetAvoidance()
        {
            if (avoidance != null)
            {
                avoidance.ResetState();
            }
        }

        private void Face(Vector3 direction, float deltaTime)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-6f || !(deltaTime > 0f))
            {
                return;
            }

            var target = Quaternion.LookRotation(direction.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * deltaTime);
        }

        private void OnBound(UnitLink boundLink)
        {
            RebuildBrain();
        }

        private void OnUnbound(UnitLink unboundLink)
        {
            // 먼저 불린 다른 구독자가 같은 링크를 이미 새 유닛에 묶었으면(OnBound에서 그 유닛의 두뇌를 만들었으면)
            // 이 늦은 해제 알림은 이전 유닛의 것이므로 새 두뇌를 버리지 않는다.
            var current = link != null ? link.Unit : null;
            if (current != null && Brain != null && ReferenceEquals(Brain.Owner, current))
            {
                return;
            }

            DropBrain();
            SetIntent(MoveIntent.None);
        }

        private void OnBrainAttacked(GateAttackerBrain brain, IDamageable target, AttackHitResult result)
        {
            if (feedback != null)
            {
                // 발이 아니라 몸 높이에서 때린 것으로 보인다.
                var height = Vector3.up * (TryGetComponent<CharacterController>(out var body) ? body.height * 0.6f : 1f);
                feedback.Report(new EnemyAttackView
                {
                    Kind = EnemyAttackKind.Melee,
                    From = transform.position + height,
                    To = new Vector3(lastGatePoint.x, transform.position.y, lastGatePoint.z) + height,
                });
            }

            Attacked?.Invoke(this);
        }
    }
}
