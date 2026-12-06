using System;
using Game.Core;
using Game.Runtime;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 거점만 공격하는 적(심술궂은 배불뚝이)의 연결부. 판단은 Core의 GateAttackerBrain이 한다.
    /// 매 스텝 거점 콜라이더의 ClosestPoint까지 수평 거리를 재서 두뇌에 넘기고,
    /// 움직여야 하면 EnemyNavigator가 고른 방향을, 아니면 MoveIntent.None을 UnitMotorDriver에 넣는다.
    /// <para>
    /// 두뇌는 UnitLink에 유닛이 연결돼 있고 Initialize를 받았을 때만 있다. 둘의 순서는 상관없다.
    /// 연결이 풀리면(유닛 제거 포함) 두뇌를 버린다. 다시 연결되면 새 유닛으로 새 두뇌를 만든다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitLink), typeof(UnitMotorDriver), typeof(EnemyNavigator))]
    public sealed class GateAttackerDriver : MonoBehaviour
    {
        [Tooltip("이동 방향이나 거점 쪽으로 몸을 돌리는 속도, 도/초.")]
        [SerializeField, Min(0f)] private float turnSpeed = 540f;

        private UnitLink link;
        private UnitMotorDriver motor;
        private EnemyNavigator navigator;
        private bool listening;

        private EnemyContext context;
        private AttackDefinition attackDefinition;
        private GateAttackerSettings settings;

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
        public void Initialize(EnemyContext enemyContext, AttackDefinition attack, GateAttackerSettings attackerSettings)
        {
            if (enemyContext == null)
            {
                throw new ArgumentNullException(nameof(enemyContext));
            }

            context = enemyContext;
            attackDefinition = attack ?? throw new ArgumentNullException(nameof(attack));
            settings = attackerSettings ?? throw new ArgumentNullException(nameof(attackerSettings));

            EnsureComponents();
            RebuildBrain();
        }

        private void Awake()
        {
            EnsureComponents();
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

        /// <summary>한 스텝. 거점 콜라이더에서 가장 가까운 점을 재서 아래 Step으로 넘긴다.</summary>
        internal void Step(float deltaTime)
        {
            var gateCollider = context != null ? context.GateCollider : null;
            if (gateCollider == null)
            {
                EnsureComponents();
                SetIntent(MoveIntent.None);
                return;
            }

            Step(deltaTime, gateCollider.ClosestPoint(transform.position));
        }

        /// <summary>한 스텝. gatePoint는 거점 표면에서 이 오브젝트에 가장 가까운 점(월드).</summary>
        internal void Step(float deltaTime, Vector3 gatePoint)
        {
            EnsureComponents();
            if (Brain == null || context == null)
            {
                SetIntent(MoveIntent.None);
                return;
            }

            var position = transform.position;
            var toGate = gatePoint - position;
            toGate.y = 0f;

            var decision = Brain.Tick(deltaTime, toGate.magnitude, context.GateTarget);
            if (decision.ShouldMove)
            {
                var direction = navigator.Steer(position, gatePoint, deltaTime);
                SetIntent(new MoveIntent(direction.ToNumerics(), false));
                Face(direction, deltaTime);
                return;
            }

            SetIntent(MoveIntent.None);
            if (Brain.IsInRange)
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

            Brain = new GateAttackerBrain(unit, new Attack(unit, attackDefinition), settings);
            Brain.Attacked += OnBrainAttacked;
        }

        private void DropBrain()
        {
            if (Brain != null)
            {
                Brain.Attacked -= OnBrainAttacked;
                Brain = null;
            }
        }

        private void SetIntent(MoveIntent intent)
        {
            LastIntent = intent;
            if (motor != null)
            {
                motor.SetIntent(intent);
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
            DropBrain();
            SetIntent(MoveIntent.None);
        }

        private void OnBrainAttacked(GateAttackerBrain brain, IDamageable target, AttackHitResult result)
        {
            Attacked?.Invoke(this);
        }
    }
}
