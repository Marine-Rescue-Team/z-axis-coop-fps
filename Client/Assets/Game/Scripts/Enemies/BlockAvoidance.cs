using System;
using System.Collections.Generic;
using Game.Core;
using Game.Pooling;
using Game.Runtime;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 몸으로 막기의 연결부. 주변의 다른 유닛을 모아 Core의 BlockSteering으로 넘기고, 조향된 방향을 돌려준다.
    /// 움직이지는 않는다. 같은 오브젝트의 드라이버가 이동 의도를 넣기 직전에 <see cref="Steer"/>를 거친다.
    /// <para>
    /// 막는 것: <c>Physics.OverlapSphereNonAlloc</c>으로 훑어 부모 쪽에 <see cref="UnitLink"/>가 있는 콜라이더만 모은다.
    /// 자기 자신, 유닛이 연결되지 않은 link, 쓰러졌거나 제거된 유닛은 뺀다. 유닛이 아닌 것(벽, 거점, 투척물)도 뺀다.
    /// 벽은 EnemyNavigator가 맡는다. 트리거 콜라이더는 보지 않는다. 한 유닛에 콜라이더가 여럿이면 한 번만 넣는다.
    /// 상대 위치는 UnitLink 오브젝트의 위치, 반지름은 그 오브젝트의 CharacterController 반지름 × 수평 스케일이다.
    /// CharacterController가 없으면 <see cref="defaultRadius"/>를 쓴다.
    /// </para>
    /// <para>
    /// 훑는 반경: 앞을 보는 거리 + 자기 반지름 × 2 + 여유. 막는 것으로 볼 수 있는 유닛의 콜라이더는 상대 반지름과 상관없이
    /// 모두 이 구 안에 걸린다(상대 표면에서 자기 중심까지의 거리가 √((L+r)² + (r+c)²) 이하이고 이는 L + 2r + c 이하다).
    /// </para>
    /// <para>
    /// 버퍼 한계: 구에 걸린 콜라이더가 버퍼보다 많으면 Unity는 그중 아무것이나 버퍼만큼 돌려준다(가까운 순이 아니다).
    /// 그래서 버퍼가 가득 차면 반경을 절반으로 줄여 다시 훑는다(최대 <see cref="MaxShrinkCount"/>번). 가까운 것일수록
    /// 줄인 구에도 남으므로 놓칠 가능성이 줄어든다. 그래도 자기 몸 바로 둘레(자기 반지름 + 여유)에 버퍼보다 많은
    /// 콜라이더가 붙어 있으면 그중 일부는 놓칠 수 있다. 또 줄인 반경 바깥의 먼 막는 것은 그 스텝에서 보지 않는다.
    /// </para>
    /// <para>
    /// 상태(고른 쪽과 유지 시간)는 풀에서 꺼낼 때, 풀에 넣을 때, UnitLink가 새 유닛에 묶일 때 처음으로 되돌린다.
    /// 정면으로 완전히 막혔을 때 고르는 쪽은 유닛 id 홀짝으로 정한다(홀수면 왼쪽).
    /// </para>
    /// <para>매 스텝 부르므로 할당하지 않는다(버퍼와 목록은 처음 쓸 때 한 번 만든다).</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BlockAvoidance : MonoBehaviour, IPoolable
    {
        /// <summary>버퍼가 가득 찼을 때 반경을 줄여 다시 훑는 최대 횟수.</summary>
        internal const int MaxShrinkCount = 2;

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

        [Tooltip("한 번에 훑는 콜라이더 수. 가득 차면 반경을 줄여 다시 훑는다.")]
        [SerializeField, Min(1)] private int bufferSize = 32;

        private UnitLink link;
        private CharacterController controller;
        private bool listening;

        private BlockSteeringSettings settings;
        private Collider[] hits;
        private List<Blocker> blockers;
        private List<UnitLink> seen;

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
                State = BlockSteeringState.None;
                return Vector3.zero;
            }

            EnsureComponents();
            CollectBlockers(blockers);
            return Steer(desiredDirection, deltaTime, blockers);
        }

        /// <summary>
        /// 막는 것 목록을 직접 받아 조향한다(테스트용, 물리 질의 없음). blockers는 자기 기준 상대 위치다.
        /// 원하는 방향이 0이면 0을 돌려주고 상태를 처음으로 되돌린다.
        /// </summary>
        internal Vector3 Steer(Vector3 desiredDirection, float deltaTime, IReadOnlyList<Blocker> nearby)
        {
            if (!HasDirection(desiredDirection))
            {
                State = BlockSteeringState.None;
                return Vector3.zero;
            }

            EnsureComponents();
            var steered = BlockSteering.Steer(desiredDirection.ToNumerics(), SelfRadius(), nearby, Settings(), State,
                deltaTime, PreferLeftOnTie(), out var next);
            State = next;
            return steered.ToUnity();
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
            var scanRadius = Settings().LookAhead + selfRadius * 2f + Settings().Clearance;
            var center = controller != null ? transform.TransformPoint(controller.center) : origin;

            var count = Physics.OverlapSphereNonAlloc(center, scanRadius, hits, layerMask,
                QueryTriggerInteraction.Ignore);
            for (var shrink = 0; count >= hits.Length && shrink < MaxShrinkCount; shrink++)
            {
                // 가득 찼으면 돌려준 것이 가까운 것이라는 보장이 없다. 반경을 줄여 가까운 것부터 다시 본다.
                scanRadius *= 0.5f;
                count = Physics.OverlapSphereNonAlloc(center, scanRadius, hits, layerMask,
                    QueryTriggerInteraction.Ignore);
            }

            for (var i = 0; i < count; i++)
            {
                var hit = hits[i];
                hits[i] = null;
                if (hit == null)
                {
                    continue;
                }

                var other = hit.GetComponentInParent<UnitLink>();
                if (other == null || other == link || seen.Contains(other))
                {
                    continue;
                }

                seen.Add(other);
                var unit = other.Unit;
                if (unit == null || unit.IsRemoved || unit.State != UnitLifeState.Alive)
                {
                    continue;
                }

                var offset = other.transform.position - origin;
                offset.y = 0f;
                results.Add(new Blocker(offset.ToNumerics(), RadiusOf(other.gameObject, defaultRadius)));
            }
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

        /// <summary>풀에서 꺼낸 직후. 조향 상태를 처음으로 되돌린다.</summary>
        public void OnSpawned()
        {
            EnsureComponents();
            State = BlockSteeringState.None;
        }

        /// <summary>풀에 넣기 직전. 조향 상태를 처음으로 되돌린다.</summary>
        public void OnDespawned()
        {
            EnsureComponents();
            State = BlockSteeringState.None;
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
            State = BlockSteeringState.None;
        }
    }
}
