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
    /// 대상이 벽에 가려 보이지 않으면(LineOfSight) 두뇌가 던지지 않고 다가가므로, 보일 때까지 길찾기 경로를 따라간다.
    /// 가려진 대상에게 갈 길이 없으면(EnemyNavigator.IsDestinationUnreachable) 벽을 밀지 않고 제자리에 선다.
    /// Initialize와 유닛 연결의 순서는 상관없다. 연결이 풀리면 두뇌를 버린다.
    /// 풀에 돌아가면 이번 스폰의 설정도 버린다. 판이 진행 중이 아니면 멈추고 두뇌를 돌리지 않는다.
    /// 투척물 프리팹 없이 초기화하면 즉시 명중(총)이다. 두뇌가 쏘는 순간(대상이 보이고 사거리 안) 대상 쪽으로 쏘아 바로 피해를 준다.
    /// 길 위의 상자가 먼저 맞는다(HitNow).
    /// 같은 방식으로 다가가 쏘는 보스(장난감 병정, 트리 맨, 가짜 산타)도 이 연결부를 쓴다(#198).
    /// 보스는 GateFocusSettings를 함께 받아 거점을 주 목표로 삼고, 가까운 플레이어만 쫓는다(#353, GateFocusTargeting).
    /// 기절하거나 붙잡히면 쫓던 것을 잊고, 풀린 뒤 목표를 처음부터 다시 고른다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitLink), typeof(UnitMotorDriver), typeof(EnemyNavigator))]
    public sealed class RangedHarasserDriver : MonoBehaviour, IPoolable
    {
        // 던지는 손 높이. 발에서 몸(CharacterController) 높이의 이 비율.
        internal const float ThrowHandHeightRatio = 0.85f;

        [Tooltip("플레이어 쪽으로 몸을 돌리는 속도, 도/초.")]
        [SerializeField, Min(0f)] private float turnSpeed = 540f;

        // 투척 번호. 서버의 모든 적이 함께 세어 겹치지 않는다. 0은 쓰지 않는다.
        private static uint lastThrowId;

        private readonly List<Unit> players = new List<Unit>(4);
        private UnitLink link;
        private UnitMotorDriver motor;
        private EnemyNavigator navigator;
        private BlockAvoidance avoidance;
        private EnemyAttackFeedback feedback;
        private bool listening;
        private bool approaching;

        // 길이 끊긴 채 이만큼(초) 이어져야 더 다가갈 수 없다고 본다. 대상이 잠깐 뛰거나 옮겨 간 것으로 일찍 서지 않게 한다.
        private const float UnreachableDelay = 0.5f;
        private float unreachableTime;
        private bool waitingForBind;

        private EnemyContext context;
        private AttackDefinition attackDefinition;
        private RangedHarasserSettings settings;
        private GameObject projectilePrefab;

        // 투척물 없이 초기화했다(즉시 명중). 초기화한 뒤 파괴된 투척물 프리팹은 즉시 명중으로 보지 않는다.
        private bool hitscan;
        private IObjectSpawner spawner;
        private Attack currentAttack;
        private Vector3 throwSightOrigin;
        private Func<Unit, bool> isTargetVisible;
        private RaycastHit[] shotHits = new RaycastHit[16];

        // 이번 스텝의 대상. 즉시 명중은 두뇌가 쏜 순간 이 대상 쪽으로 쏜다.
        private Unit aimTarget;
        private readonly RangedTargetTracker targetTracker = new RangedTargetTracker();

        // 거점을 주 목표로 삼는 적(보스)만 쓴다. 아니면 null.
        private GateFocusSettings gateFocus;
        private GateFocusTargeting gateTargeting;

        // 거점에 줄 피해를 계산하는 공격. 발사 간격과 탄은 currentAttack이 센다.
        private Attack gateAttack;

        // 이번 스텝의 목표가 거점이면 그 거점. 플레이어가 목표면 null.
        private IDamageable aimGate;

        /// <summary>지금 두뇌. 유닛 연결 전이나 Initialize 전이면 null.</summary>
        public RangedHarasserBrain Brain { get; private set; }

        public EnemyContext Context => context;

        /// <summary>마지막으로 UnitMotorDriver에 넣은 의도(테스트용).</summary>
        internal MoveIntent LastIntent { get; private set; }

        /// <summary>
        /// 스폰할 때 대상과 공격 수치, 투척물의 생성·회수 창구를 넣는다.
        /// projectilePrefab이 null이면 즉시 명중(투척물 없음)이고, 그때는 spawner도 null이어도 된다.
        /// focus가 있으면 거점을 주 목표로 삼는다(보스). null이면 플레이어만 노린다(키다리).
        /// </summary>
        public void Initialize(EnemyContext enemyContext, AttackDefinition attack, RangedHarasserSettings harasserSettings,
            GameObject projectilePrefab, IObjectSpawner spawner, GateFocusSettings focus = null)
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

            if (projectilePrefab != null && spawner == null)
            {
                throw new ArgumentNullException(nameof(spawner));
            }

            context = enemyContext;
            attackDefinition = attack;
            settings = harasserSettings;
            this.projectilePrefab = projectilePrefab;
            this.spawner = spawner;
            gateFocus = focus;
            hitscan = ReferenceEquals(projectilePrefab, null);

            EnsureComponents();
            RebuildBrain();
        }

        public void OnSpawned()
        {
            EnsureComponents();
        }

        public void OnDespawned()
        {
            EnsureComponents();
            DropBrain();
            waitingForBind = true;
            context = null;
            attackDefinition = null;
            settings = null;
            projectilePrefab = null;
            spawner = null;
            gateFocus = null;
            hitscan = false;
            SetIntent(MoveIntent.None);
        }

        private void Awake()
        {
            EnsureComponents();
        }

        private void OnDisable()
        {
            // 컴포넌트만 꺼졌다 켜져도 이전 길과 비켜 가던 쪽을 이어 가지 않게 접근을 정리한다.
            StopApproach();
            SetIntent(MoveIntent.None);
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

        /// <summary>한 스텝. 목표(플레이어, 보스는 거점도)를 골라 두뇌의 결정을 이동과 회전에 옮긴다.</summary>
        internal void Step(float deltaTime)
        {
            EnsureComponents();
            var brain = Brain;
            var enemyContext = context;
            if (brain == null || enemyContext == null || !enemyContext.IsMatchInProgress)
            {
                StopApproach();
                SetIntent(MoveIntent.None);
                return;
            }

            // 쓰러진 몸(#145)은 대상을 고르거나 시야 레이를 쏘지 않는다. 두뇌도 쓰러진 주인으로는 움직이거나 던지지 않는다.
            var owner = brain.Owner;
            if (owner.State != UnitLifeState.Alive || owner.IsRemoved)
            {
                StopApproach();
                SetIntent(MoveIntent.None);
                return;
            }

            var generation = enemyContext.MatchGeneration;
            var registry = enemyContext.Registry;
            // 던지는 손 높이에서 대상의 몸 중심까지 벽이 없어야 던진다. 대상은 RangedTargetTracker가 고르고 붙잡아 둔다
            // (보이는 가장 가까운 플레이어, 없으면 가장 가까운 플레이어. 시야가 깜박여도 프레임마다 바꾸지 않는다).
            // 검사 거리는 유지 거리 상한과 사거리 가운데 큰 값이다(그보다 먼 대상에는 레이를 쏘지 않는다).
            Unit target = null;
            var targetVisible = false;
            System.Numerics.Vector3? targetPosition = null;
            var destination = Vector3.zero;
            IDamageable gate = null;
            throwSightOrigin = ThrowSightOrigin(brain.Owner);
            isTargetVisible ??= IsTargetVisible;
            if (gateTargeting != null && TryGetGate(enemyContext, out var focusedGate, out var gateCollider))
            {
                if (owner.IsStunned || owner.IsHeld)
                {
                    gateTargeting.Reset();
                    brain.ResetChase();
                }
                else if (registry != null)
                {
                    target = gateTargeting.Update(deltaTime, registry, owner.Position, isTargetVisible, players,
                        out targetVisible, out var targetChanged);
                    if (targetChanged)
                    {
                        brain.ResetChase();
                    }
                }

                if (target == null)
                {
                    gate = focusedGate;
                    targetVisible = TryAimAtGate(gateCollider, out var gatePoint);
                    targetPosition = gatePoint.ToNumerics();
                    destination = gateCollider.ClosestPoint(transform.position);
                }
            }
            else if (registry != null)
            {
                var checkDistance = Math.Max(settings.PreferredDistance + settings.DistanceTolerance,
                    attackDefinition.Range);
                target = targetTracker.Update(deltaTime, registry, brain.Owner.Position, checkDistance,
                    isTargetVisible, players, out targetVisible, out var targetChanged);
                if (targetChanged)
                {
                    // 이전 대상에게 서서 겨누던 상태를 새 대상에 넘기지 않는다.
                    brain.ResetChase();
                }
            }
            else
            {
                targetTracker.Reset();
            }

            if (target != null)
            {
                targetPosition = target.Position;
                destination = target.Position.ToUnity();
            }

            aimTarget = target;
            aimGate = gate;
            var decision = brain.Tick(deltaTime, targetPosition, targetVisible,
                unreachableTime < UnreachableDelay);
            aimTarget = null;
            aimGate = null;
            // 피격 알림에서 연결이 바뀌었으면 이전 유닛의 이동 결정을 버린다.
            if (!ReferenceEquals(Brain, brain))
            {
                return;
            }

            if (!enabled || !gameObject.activeInHierarchy || enemyContext == null || generation != enemyContext.MatchGeneration
                || !enemyContext.IsMatchInProgress || !targetPosition.HasValue || decision.State == RangedHarasserState.Idle)
            {
                StopApproach();
                SetIntent(MoveIntent.None);
                return;
            }

            var position = transform.position;
            if (decision.State == RangedHarasserState.Approach)
            {
                approaching = true;
                var direction = navigator.Steer(position, destination, deltaTime);
                unreachableTime = navigator.IsDestinationUnreachable ? unreachableTime + deltaTime : 0f;
                if (!targetVisible && navigator.IsDestinationUnreachable)
                {
                    // 가려진 대상에게 갈 길이 없거나 끊긴 길의 끝에 왔다. 곧장 가면 벽을 밀게 되므로 제자리에 선다.
                    // 길은 버리지 않고 매 스텝 Steer를 불러, 대상이 움직여 길이 생기면 다시 움직인다.
                    SetIntent(MoveIntent.None);
                }
                else
                {
                    if (avoidance != null && avoidance.enabled)
                    {
                        // 다가가는 길을 다른 유닛이 막고 있으면 옆으로 비켜 간다.
                        direction = avoidance.Steer(direction, deltaTime);
                    }

                    SetIntent(new MoveIntent(direction.ToNumerics(), false));
                }
            }
            else
            {
                StopApproach();
                SetIntent(new MoveIntent(decision.Direction, false));
            }

            Face(EnemyNavigator.HorizontalDirection(position, destination), deltaTime);
        }

        /// <summary>
        /// 던지기 시야 검사의 원점. 자기 CharacterController 캡슐에서 발부터 높이의 ThrowHandHeightRatio인 손 높이(스케일 반영)다.
        /// 발 높이에서 보면 낮은 단차·계단·위층 바닥판 가장자리에 쉽게 가려져, 어느 층의 플레이어에게나 던진다는 기획과 어긋나기 때문이다.
        /// 컨트롤러가 없으면 주인 위치에서 GroundLift만큼 띄운 점을 쓴다.
        /// 발에서 손으로 올리는 길에 낮은 천장 같은 벽이 있으면 그 앞까지만 올린다(벽 안에서 쏜 레이는 그 벽을 못 본다).
        /// </summary>
        private Vector3 ThrowSightOrigin(Unit owner)
        {
            Vector3 feet;
            Vector3 hand;
            if (TryGetComponent<CharacterController>(out var controller))
            {
                var halfHeight = controller.height * 0.5f;
                feet = transform.TransformPoint(controller.center - Vector3.up * halfHeight);
                hand = transform.TransformPoint(controller.center
                                                + Vector3.up * (controller.height * ThrowHandHeightRatio - halfHeight));
            }
            else
            {
                feet = owner.Position.ToUnity();
                hand = feet + Vector3.up * LineOfSight.GroundLift;
            }

            return LineOfSight.ClearPointToward(feet, hand, LineOfSight.Layers);
        }

        /// <summary>공격할 수 있는 거점과 그 콜라이더. 거점이 없거나 부서졌거나 콜라이더가 꺼져 있으면 false(그때는 플레이어만 노린다).</summary>
        private static bool TryGetGate(EnemyContext context, out IDamageable gate, out Collider collider)
        {
            gate = context.GateTarget;
            collider = context.GateCollider;
            return gate != null && gate.CanBeDamaged && collider != null && collider.enabled
                   && collider.gameObject.activeInHierarchy;
        }

        /// <summary>
        /// 손 높이에서 거점을 겨눌 점. 가장 가까운 표면이 벽(문틀)에 가리면 거점 가운데를 겨눈다. 둘 다 가리면 false.
        /// </summary>
        private bool TryAimAtGate(Collider gateCollider, out Vector3 point)
        {
            point = gateCollider.ClosestPoint(throwSightOrigin);
            if (LineOfSight.IsClear(throwSightOrigin, point, LineOfSight.Layers))
            {
                return true;
            }

            var center = gateCollider.bounds.center;
            if (!LineOfSight.IsClear(throwSightOrigin, center, LineOfSight.Layers))
            {
                return false;
            }

            point = center;
            return true;
        }

        private bool IsTargetVisible(Unit player)
        {
            return LineOfSight.IsClear(throwSightOrigin, LineOfSight.BodyCenter(player), LineOfSight.Layers);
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
            SetIntent(MoveIntent.None);

            var unit = link != null ? link.Unit : null;
            // 풀에 반환된 뒤에는 링크에 남아 있는 이전 유닛으로 두뇌를 세우지 않는다.
            if (waitingForBind || unit == null || context == null || attackDefinition == null || settings == null
                || (!hitscan && (projectilePrefab == null || spawner == null)))
            {
                return;
            }

            currentAttack = new Attack(unit, attackDefinition);
            Brain = new RangedHarasserBrain(unit, currentAttack, settings);
            Brain.Thrown += OnThrown;
            if (gateFocus != null)
            {
                gateTargeting = new GateFocusTargeting(gateFocus);
                gateAttack = new Attack(unit, new AttackDefinition(gateFocus.GateDamage, attackDefinition.FireInterval,
                    attackDefinition.Range, 0, 0f));
            }
        }

        /// <summary>지금 두뇌의 공격 피해에 곱할 배율(#354 강화). 투척은 떨어질 때의 배율로 맞는다. 두뇌를 새로 만들면 1로 돌아간다.</summary>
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
                Brain.Thrown -= OnThrown;
                Brain = null;
            }

            currentAttack = null;
            gateTargeting = null;
            gateAttack = null;
            players.Clear();
            // 풀 반환·다시 연결 뒤 새 두뇌는 대상을 처음부터 고른다. 새 판은 이전 대상이 새 유닛 목록에 없어 자연히 다시 고른다.
            targetTracker.Reset();
            StopApproach();
        }

        private void StopApproach()
        {
            if (approaching && navigator != null)
            {
                navigator.ResetPath();
            }

            // 다가가지 않는 동안은 조향을 거치지 않으므로 고른 쪽을 남기지 않는다.
            if (avoidance != null)
            {
                avoidance.ResetState();
            }

            approaching = false;
            unreachableTime = 0f;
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
            if (direction == Vector3.zero || !(deltaTime > 0f) || float.IsInfinity(deltaTime))
            {
                return;
            }

            var target = Quaternion.LookRotation(direction, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * deltaTime);
        }

        private void OnBound(UnitLink boundLink)
        {
            waitingForBind = false;
            RebuildBrain();
        }

        private void OnUnbound(UnitLink unboundLink)
        {
            // 앞선 구독자가 이미 새 유닛에 묶었으면 이전 유닛의 해제 알림은 무시한다.
            var current = link != null ? link.Unit : null;
            if (current != null && Brain != null && ReferenceEquals(Brain.Owner, current))
            {
                return;
            }

            DropBrain();
            SetIntent(MoveIntent.None);
        }

        private void OnThrown(System.Numerics.Vector3 from, System.Numerics.Vector3 to, float flightTime)
        {
            var enemyContext = context;
            if (enemyContext == null || !enemyContext.IsMatchInProgress)
            {
                return;
            }

            if (hitscan)
            {
                HitNow(from, to);
                return;
            }

            if (projectilePrefab == null)
            {
                return;
            }

            var generation = enemyContext.MatchGeneration;
            var projectileSpawner = spawner;
            var attack = currentAttack;
            var projectileSettings = settings;
            var origin = from.ToUnity();
            var instance = projectileSpawner.Spawn(projectilePrefab, origin, Quaternion.identity);
            if (instance == null)
            {
                return;
            }

            // 풀에서 꺼내는 중에 판이 바뀔 수 있다.
            if (enemyContext == null || generation != enemyContext.MatchGeneration || !enemyContext.IsMatchInProgress)
            {
                projectileSpawner.Despawn(instance);
                return;
            }

            if (instance.TryGetComponent<EnemyProjectile>(out var projectile))
            {
                // 비행 시간이 0이면 Launch 안에서 바로 터지므로 먼저 알린다.
                var throwId = ++lastThrowId;
                var thrower = feedback;
                Report(EnemyAttackKind.Throw, origin, to.ToUnity(), flightTime, throwId);
                projectile.Launch(attack, origin, to.ToUnity(), flightTime, projectileSettings, projectileSpawner, enemyContext,
                    point => thrower?.ReportLanded(throwId, point), aimGate, gateAttack);
            }
            else
            {
                projectileSpawner.Despawn(instance);
                Debug.LogWarning("RangedHarasserDriver: 투척물 프리팹에 EnemyProjectile이 없다.", this);
            }
        }

        /// <summary>
        /// 즉시 명중. 두뇌가 쏜 순간 던지는 손 높이(시야 검사 원점)에서 대상의 몸 중심으로 쏘아, 길 위에서 처음 만나는 것에 피해를 준다.
        /// 맞히는 것은 SingleHitRule이 정한다: 플레이어와 파괴 가능한 상자(엄폐물)에서 멈추고, 다른 적과 거점은 지나간다.
        /// 그래서 상자 뒤의 플레이어 대신 상자가 맞아 부서지고, 부서지면(콜라이더가 꺼진다) 그 뒤로 플레이어가 맞는다.
        /// 벽(LineOfSight.IsWall)에 막히면 아무것도 맞지 않는다. 길 위에 아무것도 없으면 대상이 맞는다(대상의 콜라이더가 없어도).
        /// 거리는 무엇을 맞혔든 두뇌의 사거리 판정과 같은 대상까지의 수평 거리다(거리별 피해 감소도 이 거리로 본다).
        /// 쏠지(대상이 보이는지)는 두뇌가 쏘기 전에 이미 봤다. 상자는 시야를 가리지 않으므로 상자 뒤의 대상에게도 쏜다.
        /// 거점을 겨눈 한 발도 같다. 길 위의 플레이어나 상자가 먼저 맞고, 없으면 거점이 거점용 피해(GateFocusSettings.GateDamage)를 받는다.
        /// </summary>
        private void HitNow(System.Numerics.Vector3 from, System.Numerics.Vector3 to)
        {
            var target = aimTarget;
            var gate = aimGate;
            var attack = currentAttack;
            var hitsGate = gateAttack;
            if ((target == null && gate == null) || attack == null)
            {
                return;
            }

            var aim = target != null ? LineOfSight.BodyCenter(target) : to.ToUnity();
            var hit = FirstShotHit(attack.Owner.Team, target ?? gate, aim, out var end);
            var muzzle = TryGetComponent<CharacterController>(out var body)
                ? Vector3.MoveTowards(throwSightOrigin, end, body.radius) : throwSightOrigin;
            Report(EnemyAttackKind.Shot, muzzle, end, 0f);
            if (hit == null)
            {
                return;
            }

            var x = (double)to.X - from.X;
            var z = (double)to.Z - from.Z;
            // 쏜 방향(던지는 손 높이에서 대상의 몸 중심으로)으로 민다(#267, 쓰러지는 방향 표시). 무엇을 맞혔든 같은 길이다.
            var shotDirection = aim - throwSightOrigin;
            (ReferenceEquals(hit, gate) ? hitsGate : attack).ApplyHit(hit, (float)Math.Sqrt(x * x + z * z), shotDirection.ToNumerics());
        }

        private void Report(EnemyAttackKind kind, Vector3 from, Vector3 to, float flightTime, uint throwId = 0)
        {
            if (feedback != null)
            {
                feedback.Report(new EnemyAttackView
                {
                    Kind = kind, From = from, To = to, FlightTime = flightTime, ThrowId = throwId,
                });
            }
        }

        /// <summary>즉시 명중 한 발이 맞히는 것. 벽에 막히면 null, 길 위에 맞힐 것이 없으면 aim에 있는 target. end는 총알이 멈춘 자리.</summary>
        private IDamageable FirstShotHit(Team ownerTeam, IDamageable target, Vector3 aim, out Vector3 end)
        {
            var origin = throwSightOrigin;
            end = aim;
            var offset = end - origin;
            var distance = offset.magnitude;
            if (!(distance > 0f) || float.IsInfinity(distance))
            {
                return target;
            }

            var direction = offset / distance;
            int count;
            // 버퍼가 꽉 차면 빠진 콜라이더(가장 가까운 것 포함)가 있을 수 있어 넓혀 다시 본다.
            while ((count = Physics.RaycastNonAlloc(origin, direction, shotHits, distance, LineOfSight.Layers,
                       QueryTriggerInteraction.Ignore)) == shotHits.Length)
            {
                Array.Resize(ref shotHits, shotHits.Length * 2);
            }

            Array.Sort(shotHits, 0, count, HitDistanceComparer.Instance);
            IDamageable result = target;
            for (var i = 0; i < count; i++)
            {
                var collider = shotHits[i].collider;
                if (LineOfSight.IsWall(collider))
                {
                    end = shotHits[i].point;
                    result = null;
                    break;
                }

                if (UnitLink.TryGetDamageable(collider, out var damageable) && SingleHitRule.Stops(ownerTeam, damageable))
                {
                    end = shotHits[i].point;
                    result = damageable;
                    break;
                }
            }

            Array.Clear(shotHits, 0, count);
            return result;
        }

        private sealed class HitDistanceComparer : IComparer<RaycastHit>
        {
            public static readonly HitDistanceComparer Instance = new HitDistanceComparer();

            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }
    }
}
