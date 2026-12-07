using System;
using System.Collections.Generic;
using Game.Core;
using Game.Pooling;
using Game.Runtime;
using UnityEngine;
using UnityEngine.AI;

namespace Game.Enemies
{
    /// <summary>
    /// 몸으로 막기의 연결부. 주변의 다른 유닛을 모아 Core의 BlockSteering으로 넘기고, 조향된 방향을 돌려준다.
    /// 움직이지는 않는다. 같은 오브젝트의 드라이버가 이동 의도를 넣기 직전에 <see cref="Steer"/>를 거친다.
    /// <para>
    /// 막는 것: <c>Physics.OverlapSphereNonAlloc</c>으로 훑어 부모 쪽에 <see cref="UnitLink"/>가 있는 콜라이더만 모은다.
    /// 자기 자신, 유닛이 연결되지 않은 link, 제거된 유닛은 뺀다. 쓰러진 유닛은 콜라이더가 켜져 있으면(훑기에 걸리면) 넣는다.
    /// 몸이 남아 있으면 길을 막기 때문이다. 유닛이 아닌 것(벽, 거점, 투척물)도 뺀다.
    /// 벽은 EnemyNavigator가 맡는다. 트리거 콜라이더는 보지 않는다. 한 유닛에 콜라이더가 여럿이면 한 번만 넣는다.
    /// 높이 구간이 자기 몸과 겹치는 유닛만 넣는다(다른 층, 머리 위로 뛰어오른 유닛 제외). 높이 구간은 CharacterController의
    /// center·height·스케일로 재고, 상대에게 CharacterController가 없으면 걸린 콜라이더의 bounds로 잰다.
    /// 자기에게 CharacterController가 없으면 높이는 보지 않는다.
    /// 상대 위치는 UnitLink 오브젝트의 위치, 반지름은 그 오브젝트의 CharacterController 반지름 × 수평 스케일이다.
    /// CharacterController가 없으면 <see cref="defaultRadius"/>를 쓴다.
    /// </para>
    /// <para>
    /// 훑는 반경: 앞을 보는 거리 L + 자기 반지름 r × 2 + 여유 c + defaultRadius. 막는 것으로 볼 수 있는 반지름 R인 유닛의
    /// 중심은 앞쪽으로 L + r + R, 옆으로 r + R + c 안에 있으므로 그 콜라이더 표면은 자기 중심에서
    /// √((L+r+R)² + (r+R+c)²) − R 이내이고, 이는 L + 2r + c + R 이하다. 그래서 R이 defaultRadius 이하인 유닛은 놓치지 않는다.
    /// 그보다 큰 유닛은 경로 폭 가장자리(앞쪽 끝의 옆)에 있을 때 놓칠 수 있다.
    /// </para>
    /// <para>
    /// 버퍼 한계: 구에 걸린 콜라이더가 버퍼보다 많으면 Unity는 그중 아무것이나 버퍼만큼 돌려준다(가까운 순이 아니다).
    /// 그래서 버퍼가 가득 차면 그 결과에서 유닛을 먼저 거른 뒤, 버퍼를 두 배로 키워(최대 <see cref="MaxBufferSize"/>칸)
    /// 같은 반경으로 다시 훑는다. 키운 버퍼는 이 인스턴스가 계속 쓴다(다음 훑기부터는 할당하지 않는다).
    /// 최대 크기에서도 가득 차면 마지막 수단으로 반경을 절반으로 줄여 다시 훑어 더한다(최대 <see cref="MaxShrinkCount"/>번).
    /// 가까운 것일수록 줄인 구에도 남으므로 놓칠 가능성이 줄고, 줄이기 전에 찾은 유닛도 버리지 않는다. 그래도 자기 몸 바로 둘레에
    /// 버퍼보다 많은 콜라이더가 붙어 있으면 그중 일부는 놓칠 수 있다. 훑은 뒤에는 버퍼에 남은 콜라이더 참조를 모두 비운다.
    /// </para>
    /// <para>
    /// 쪽 힌트: 막는 것이 있으면 왼쪽과 오른쪽 각각, 막는 것(덩어리면 덩어리 바깥까지)을 비켜 가는 데 필요한 거리만큼 <c>NavMesh.Raycast</c>로
    /// 걸을 수 있는 영역의 경계에 걸리는지 본다. 걸리면 그쪽은 막힌 것으로 Core에 넘긴다(벽 쪽으로 비키지 않는다).
    /// NavMesh가 없거나 자기 위치 근처(<see cref="NavMeshSampleDistance"/>)에 NavMesh가 없으면 막히지 않은 것으로 본다.
    /// 안전망: 고른 쪽으로 조향하는 동안 쪽 유지 시간마다 움직인 수평 거리가 <see cref="stuckDistance"/>보다 작으면
    /// 그쪽을 막힌 것으로 보고, 다음에 쪽을 고를 때 반대쪽을 고르게 한다.
    /// </para>
    /// <para>
    /// 상태(고른 쪽, 유지 시간, 진행 기록)는 풀에서 꺼낼 때, 풀에 넣을 때, UnitLink가 새 유닛에 묶일 때,
    /// <see cref="ResetState"/>를 부를 때 처음으로 되돌린다.
    /// 정면으로 완전히 막혔을 때 고르는 쪽은 유닛 id 홀짝으로 정한다(홀수면 왼쪽).
    /// </para>
    /// <para>매 스텝 부르므로 할당하지 않는다(버퍼와 목록은 처음 쓸 때 만들고, 버퍼가 가득 찼을 때만 키운다).</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BlockAvoidance : MonoBehaviour, IPoolable
    {
        /// <summary>버퍼가 가득 찼을 때 반경을 줄여 다시 훑는 최대 횟수. 버퍼를 최대 크기까지 키운 뒤에만 줄인다.</summary>
        internal const int MaxShrinkCount = 2;

        /// <summary>버퍼가 가득 찼을 때 키울 수 있는 최대 칸 수. bufferSize가 이보다 크면 키우지 않는다.</summary>
        internal const int MaxBufferSize = 256;

        /// <summary>버퍼를 키울 수 있는 최대 칸 수. 기본은 <see cref="MaxBufferSize"/>이고, 반경 줄이기 경로를 검증하는 테스트만 낮춘다.</summary>
        internal int BufferLimit { get; set; } = MaxBufferSize;

        /// <summary>자기 위치에서 이 거리(m) 안에 NavMesh가 없으면 벽 힌트를 만들지 않는다.</summary>
        internal const float NavMeshSampleDistance = 1f;

        [Tooltip("앞을 보는 거리(m). 자기 표면과 상대 표면 사이의 틈이 이 안이면 비켜 간다. 0보다 커야 한다.")]
        [SerializeField] private float lookAhead = 2f;

        [Tooltip("한번 고른 쪽(왼/오)을 유지하는 시간, 초. 0이면 매 스텝 다시 고른다.")]
        [SerializeField, Min(0f)] private float sideHoldTime = 0.5f;

        [Tooltip("경로 폭에 더하는 여유(m). 경로 폭 = 자기 반지름 + 상대 반지름 + 이 값.")]
        [SerializeField, Min(0f)] private float clearance = 0.2f;

        [Tooltip("막는 것을 찾을 레이어.")]
        [SerializeField] private LayerMask layerMask = ~0;

        [Tooltip("CharacterController가 없는 유닛의 반지름(m). 자기 자신에게도 같은 규칙을 쓴다.")]
        [SerializeField, Min(0f)] private float defaultRadius = 0.5f;

        [Tooltip("한 번에 훑는 콜라이더 수. 가득 차면 두 배로 키워(최대 256) 다시 훑고, 그래도 차면 반경을 줄여 다시 훑는다.")]
        [SerializeField, Min(1)] private int bufferSize = 32;

        [Tooltip("비켜 가는 동안 쪽 유지 시간마다 이 수평 거리(m)보다 적게 움직이면 그쪽이 막힌 것으로 보고 다음에는 반대쪽을 고른다.")]
        [SerializeField, Min(0f)] private float stuckDistance = 0.2f;

        private UnitLink link;
        private CharacterController controller;
        private bool listening;

        private BlockSteeringSettings settings;
        private Collider[] hits;
        private List<Blocker> blockers;
        private List<UnitLink> seen;

        // 막힘 안전망: 고른 쪽으로 조향하는 동안의 진행 기록.
        private bool tracking;
        private BlockSide trackedSide;
        private Vector3 trackStart;
        private float trackTime;
        private BlockSide stuckSide;

        /// <summary>지금 조향 상태. 고른 쪽이 없으면 <see cref="BlockSteeringState.None"/>.</summary>
        internal BlockSteeringState State { get; private set; }

        /// <summary>
        /// 원하는 수평 방향(단위 벡터 또는 0)을 받아 주변 유닛을 비켜 가는 수평 단위 방향을 돌려준다. 매 스텝 부른다.
        /// 원하는 방향이 0(또는 숫자가 아님)이면 0을 돌려주고 상태를 처음으로 되돌린다.
        /// </summary>
        public Vector3 Steer(Vector3 desiredDirection, float deltaTime)
        {
            if (!HasDirection(desiredDirection))
            {
                ResetState();
                return Vector3.zero;
            }

            EnsureComponents();
            CollectBlockers(blockers);
            var leftBlocked = false;
            var rightBlocked = false;
            if (blockers.Count > 0)
            {
                FindBlockedSides(desiredDirection, blockers, out leftBlocked, out rightBlocked);
            }

            return Steer(desiredDirection, deltaTime, blockers, leftBlocked, rightBlocked);
        }

        /// <summary>
        /// 막는 것 목록을 직접 받아 조향한다(테스트용, 물리·NavMesh 질의 없음). blockers는 자기 기준 상대 위치다.
        /// 원하는 방향이 0이면 0을 돌려주고 상태를 처음으로 되돌린다.
        /// </summary>
        internal Vector3 Steer(Vector3 desiredDirection, float deltaTime, IReadOnlyList<Blocker> nearby)
        {
            return Steer(desiredDirection, deltaTime, nearby, false, false);
        }

        /// <summary>
        /// 막는 것 목록과 벽 힌트를 직접 받아 조향한다. 막힘 안전망의 힌트는 여기서 더한다.
        /// 원하는 방향이 0이면 0을 돌려주고 상태를 처음으로 되돌린다.
        /// </summary>
        internal Vector3 Steer(Vector3 desiredDirection, float deltaTime, IReadOnlyList<Blocker> nearby,
            bool leftBlocked, bool rightBlocked)
        {
            if (!HasDirection(desiredDirection))
            {
                ResetState();
                return Vector3.zero;
            }

            EnsureComponents();
            TrackProgress(deltaTime);
            leftBlocked |= stuckSide == BlockSide.Left;
            rightBlocked |= stuckSide == BlockSide.Right;

            var steered = BlockSteering.Steer(desiredDirection.ToNumerics(), SelfRadius(), nearby, Settings(), State,
                deltaTime, PreferLeftOnTie(), leftBlocked, rightBlocked, out var next);
            State = next;
            return steered.ToUnity();
        }

        /// <summary>
        /// 조향 상태(고른 쪽, 유지 시간, 막힘 기록)를 처음으로 되돌린다.
        /// 드라이버가 멈춰 있는 동안(조향을 거치지 않는 동안) 부른다. 다시 움직일 때 이전 쪽을 이어 가지 않는다.
        /// </summary>
        public void ResetState()
        {
            State = BlockSteeringState.None;
            tracking = false;
            trackedSide = BlockSide.None;
            trackTime = 0f;
            stuckSide = BlockSide.None;
        }

        /// <summary>
        /// 주변의 막을 수 있는 유닛을 results에 담는다(먼저 비운다). 상대 위치는 이 오브젝트 기준이다.
        /// 물리 장면에 기대므로 에디트 모드에서는 부르기 전에 Physics.SyncTransforms()가 필요할 수 있다.
        /// </summary>
        internal void CollectBlockers(List<Blocker> results)
        {
            if (results == null)
            {
                throw new ArgumentNullException(nameof(results));
            }

            EnsureComponents();
            results.Clear();
            seen.Clear();

            var origin = transform.position;
            var selfRadius = SelfRadius();
            var scanRadius = Settings().LookAhead + selfRadius * 2f + Settings().Clearance + SafeDefaultRadius();
            var center = controller != null ? transform.TransformPoint(controller.center) : origin;
            var selfMin = 0f;
            var selfMax = 0f;
            var checkHeight = controller != null;
            if (checkHeight)
            {
                VerticalSpan(controller, out selfMin, out selfMax);
            }

            var filled = 0;
            var shrinkCount = 0;
            while (true)
            {
                var count = Physics.OverlapSphereNonAlloc(center, scanRadius, hits, layerMask,
                    QueryTriggerInteraction.Ignore);
                filled = Mathf.Max(filled, count);

                // 가득 찼어도 이 결과에서 찾은 유닛은 먼저 넣어 둔다(줄인 구에 남지 않는 유닛을 잃지 않게).
                AddUnits(count, origin, checkHeight, selfMin, selfMax, results);
                if (count < hits.Length)
                {
                    break;
                }

                // 가득 찼으면 돌려준 것이 가까운 것이라는 보장이 없다. 버퍼를 키워 같은 반경으로 다시 본다.
                if (hits.Length < BufferLimit)
                {
                    Array.Clear(hits, 0, filled);
                    hits = new Collider[Mathf.Min(hits.Length * 2, BufferLimit)];
                    filled = 0;
                    continue;
                }

                // 최대 크기에서도 가득 찼으면 반경을 줄여 가까운 것을 다시 본다.
                if (shrinkCount >= MaxShrinkCount)
                {
                    break;
                }

                shrinkCount++;
                scanRadius *= 0.5f;
            }

            // 다음 훑기까지 콜라이더와 링크 참조를 붙잡아 두지 않는다.
            Array.Clear(hits, 0, filled);
            seen.Clear();
        }

        /// <summary>
        /// 오브젝트의 수평 반지름. CharacterController가 있으면 그 반지름 × 수평 스케일(X, Z 중 큰 것), 없으면 fallback.
        /// 숫자가 아니거나 음수면 fallback, fallback도 그렇다면 0.
        /// </summary>
        internal static float RadiusOf(GameObject target, float fallback)
        {
            if (!(fallback >= 0f) || float.IsInfinity(fallback))
            {
                fallback = 0f;
            }

            if (target == null || !target.TryGetComponent<CharacterController>(out var characterController))
            {
                return fallback;
            }

            var scale = characterController.transform.lossyScale;
            var radius = characterController.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            return radius >= 0f && !float.IsInfinity(radius) ? radius : fallback;
        }

        /// <summary>
        /// CharacterController 몸(캡슐)의 월드 높이 구간. 중심은 center를 월드로 옮긴 점, 높이는 height × |Y 스케일|이고
        /// 지름(반지름 × 수평 스케일 × 2)보다 낮으면 지름으로 본다(Unity가 캡슐을 그렇게 만든다).
        /// </summary>
        internal static void VerticalSpan(CharacterController characterController, out float min, out float max)
        {
            var target = characterController.transform;
            var scale = target.lossyScale;
            var centerY = target.TransformPoint(characterController.center).y;
            var diameter = characterController.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)) * 2f;
            var halfHeight = Mathf.Max(characterController.height * Mathf.Abs(scale.y), diameter) * 0.5f;
            min = centerY - halfHeight;
            max = centerY + halfHeight;
        }

        /// <summary>풀에서 꺼낸 직후. 조향 상태를 처음으로 되돌린다.</summary>
        public void OnSpawned()
        {
            EnsureComponents();
            ResetState();
        }

        /// <summary>풀에 넣기 직전. 조향 상태를 처음으로 되돌리고 붙잡고 있던 참조를 비운다.</summary>
        public void OnDespawned()
        {
            EnsureComponents();
            ResetState();
            blockers.Clear();
            seen.Clear();
            Array.Clear(hits, 0, hits.Length);
        }

        private void Awake()
        {
            EnsureComponents();
        }

        private void OnValidate()
        {
            // 인스펙터에서 수치를 바꾸면 다음 스텝에 다시 만든다.
            settings = null;
            if (hits != null && hits.Length != Mathf.Max(bufferSize, 1))
            {
                hits = null;
            }
        }

        private void OnDestroy()
        {
            if (link != null)
            {
                link.Bound -= OnBound;
            }

            listening = false;
        }

        // 에디트 모드 테스트에서는 Awake가 불리지 않으므로 처음 쓸 때 찾는다.
        private void EnsureComponents()
        {
            if (hits == null)
            {
                var size = Mathf.Max(bufferSize, 1);
                hits = new Collider[size];
                // 버퍼가 커지면 목록도 그때 한 번 늘어난다.
                blockers = blockers ?? new List<Blocker>(size);
                seen = seen ?? new List<UnitLink>(size);
            }

            if (listening)
            {
                return;
            }

            link = GetComponent<UnitLink>();
            controller = GetComponent<CharacterController>();
            if (link != null)
            {
                link.Bound += OnBound;
                listening = true;
            }
        }

        /// <summary>버퍼의 앞 count칸에서 막을 수 있는 유닛을 골라 results에 더한다. 이미 넣은 유닛은 건너뛴다.</summary>
        private void AddUnits(int count, Vector3 origin, bool checkHeight, float selfMin, float selfMax,
            List<Blocker> results)
        {
            for (var i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit == null)
                {
                    continue;
                }

                var other = hit.GetComponentInParent<UnitLink>();
                if (other == null || other == link || seen.Contains(other))
                {
                    continue;
                }

                var unit = other.Unit;
                if (unit == null || unit.IsRemoved)
                {
                    seen.Add(other);
                    continue;
                }

                // 상대에게 CharacterController가 없으면 이 콜라이더로 높이를 잰다. 그래서 높이가 맞지 않으면
                // 같은 유닛의 다른 콜라이더를 볼 수 있게 seen에 넣지 않는다.
                if (checkHeight && !OverlapsVertically(other, hit, selfMin, selfMax))
                {
                    continue;
                }

                seen.Add(other);
                var offset = other.transform.position - origin;
                offset.y = 0f;
                results.Add(new Blocker(offset.ToNumerics(), RadiusOf(other.gameObject, defaultRadius)));
            }
        }

        private static bool OverlapsVertically(UnitLink other, Collider hit, float selfMin, float selfMax)
        {
            float min;
            float max;
            if (other.TryGetComponent<CharacterController>(out var otherController))
            {
                VerticalSpan(otherController, out min, out max);
            }
            else
            {
                var bounds = hit.bounds;
                min = bounds.min.y;
                max = bounds.max.y;
            }

            return min < selfMax && max > selfMin;
        }

        /// <summary>
        /// 막는 것들을 왼쪽·오른쪽으로 비켜 가는 데 필요한 거리만큼 NavMesh 경계가 있는지 본다.
        /// 필요한 거리는 Core가 막는 것으로 보는 것들(앞쪽, 틈 &lt; L, 옆 거리 &lt; 경로 폭) 가운데 가장 먼 값이다.
        /// 오른쪽으로 d만큼 옮기면 옆 거리가 lateral − d가 되므로, 경로 폭 w 밖으로 비키려면 d = w + lateral이 필요하다.
        /// 기준 막는 것이 덩어리(지나갈 수 없는 틈으로 이어진 유닛들)에 들면 그 바깥까지 가야 하는 거리
        /// (<see cref="BlockSteering.TryGetSideClearance"/>) + 여유가 더 클 수 있어 둘 중 큰 값을 본다.
        /// </summary>
        private void FindBlockedSides(Vector3 desiredDirection, IReadOnlyList<Blocker> nearby, out bool leftBlocked,
            out bool rightBlocked)
        {
            leftBlocked = false;
            rightBlocked = false;

            var forward = new Vector3(desiredDirection.x, 0f, desiredDirection.z).normalized;
            var right = new Vector3(forward.z, 0f, -forward.x);
            var selfRadius = SelfRadius();
            var stepSettings = Settings();
            var needLeft = 0f;
            var needRight = 0f;
            for (var i = 0; i < nearby.Count; i++)
            {
                var blocker = nearby[i];
                var offset = blocker.RelativePosition.ToUnity();
                var along = offset.x * forward.x + offset.z * forward.z;
                var lateral = offset.x * right.x + offset.z * right.z;
                var combined = selfRadius + blocker.Radius;
                var halfWidth = combined + stepSettings.Clearance;
                if (!(along > 0f) || !(along - combined < stepSettings.LookAhead) || !(Mathf.Abs(lateral) < halfWidth))
                {
                    continue;
                }

                needRight = Mathf.Max(needRight, halfWidth + lateral);
                needLeft = Mathf.Max(needLeft, halfWidth - lateral);
            }

            // 덩어리(지나갈 수 없는 틈으로 이어진 유닛들)를 바깥으로 돌려면 더 가야 할 수 있다. Core가 잰 거리에 여유를 더해 본다.
            if (BlockSteering.TryGetSideClearance(desiredDirection.ToNumerics(), selfRadius, nearby, stepSettings,
                    PreferLeftOnTie(), out var clusterLeft, out var clusterRight))
            {
                needLeft = Mathf.Max(needLeft, clusterLeft + stepSettings.Clearance);
                needRight = Mathf.Max(needRight, clusterRight + stepSettings.Clearance);
            }

            if (!(needLeft > 0f) && !(needRight > 0f))
            {
                return;
            }

            if (!NavMesh.SamplePosition(transform.position, out var onMesh, NavMeshSampleDistance, NavMesh.AllAreas))
            {
                return;
            }

            leftBlocked = IsNavMeshEdgeWithin(onMesh.position, -right, needLeft);
            rightBlocked = IsNavMeshEdgeWithin(onMesh.position, right, needRight);
        }

        private static bool IsNavMeshEdgeWithin(Vector3 from, Vector3 direction, float distance)
        {
            if (!(distance > 0f) || float.IsInfinity(distance))
            {
                return false;
            }

            // 목표 지점까지 가기 전에 걸을 수 있는 영역의 경계에 닿으면 true.
            return NavMesh.Raycast(from, from + direction * distance, out _, NavMesh.AllAreas);
        }

        /// <summary>
        /// 막힘 안전망. 고른 쪽이 같은 동안 쪽 유지 시간마다 움직인 수평 거리를 재서, 거의 못 움직였으면 그쪽을 막힌 것으로 기록한다.
        /// 고른 쪽이 없어지면 기록을 지운다. 쪽 유지 시간이 0이면 재지 않는다.
        /// </summary>
        private void TrackProgress(float deltaTime)
        {
            var side = State.Side;
            if (side != BlockSide.Left && side != BlockSide.Right)
            {
                tracking = false;
                stuckSide = BlockSide.None;
                return;
            }

            var position = transform.position;
            if (!tracking || trackedSide != side)
            {
                tracking = true;
                trackedSide = side;
                trackStart = position;
                trackTime = 0f;
            }

            if (!(deltaTime > 0f) || float.IsInfinity(deltaTime))
            {
                return;
            }

            var window = Settings().SideHoldTime;
            if (!(window > 0f))
            {
                stuckSide = BlockSide.None;
                return;
            }

            trackTime += deltaTime;
            if (trackTime < window)
            {
                return;
            }

            var moved = position - trackStart;
            moved.y = 0f;
            var limit = !(stuckDistance >= 0f) || float.IsInfinity(stuckDistance) ? 0f : stuckDistance;
            stuckSide = moved.sqrMagnitude < limit * limit ? side : BlockSide.None;
            trackStart = position;
            trackTime = 0f;
        }

        /// <summary>직렬화된 수치로 만든 설정. 잘못된 값은 BlockSteeringSettings.Default의 값으로 바꾼다.</summary>
        private BlockSteeringSettings Settings()
        {
            if (settings != null)
            {
                return settings;
            }

            var fallback = BlockSteeringSettings.Default;
            // 조건을 뒤집어 써서 NaN도 걸러낸다. 무한대는 따로 막는다.
            var safeLookAhead = !(lookAhead > 0f) || float.IsInfinity(lookAhead) ? fallback.LookAhead : lookAhead;
            var safeHold = !(sideHoldTime >= 0f) || float.IsInfinity(sideHoldTime)
                ? fallback.SideHoldTime
                : sideHoldTime;
            var safeClearance = !(clearance >= 0f) || float.IsInfinity(clearance) ? fallback.Clearance : clearance;
            settings = new BlockSteeringSettings(safeLookAhead, safeHold, safeClearance);
            return settings;
        }

        private float SelfRadius()
        {
            return RadiusOf(gameObject, defaultRadius);
        }

        private float SafeDefaultRadius()
        {
            return !(defaultRadius >= 0f) || float.IsInfinity(defaultRadius) ? 0f : defaultRadius;
        }

        private bool PreferLeftOnTie()
        {
            var unit = link != null ? link.Unit : null;
            var id = unit != null ? unit.Id : GetInstanceID();
            return (id & 1) == 1;
        }

        private static bool HasDirection(Vector3 direction)
        {
            // 길이가 넘치지 않게 성분으로만 본다. NaN·무한대는 방향이 없는 것으로 본다.
            if (float.IsNaN(direction.x) || float.IsInfinity(direction.x)
                || float.IsNaN(direction.z) || float.IsInfinity(direction.z))
            {
                return false;
            }

            return direction.x != 0f || direction.z != 0f;
        }

        private void OnBound(UnitLink boundLink)
        {
            // 다시 쓰는 오브젝트가 새 유닛을 받으면 이전 유닛이 고른 쪽을 이어 가지 않는다.
            ResetState();
        }
    }
}
