using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 쓰러진 캐릭터의 몸(3인칭 모델)을 래그돌로 무너뜨린다(#264). 표시 전용이라 규칙(쓰러짐, 부활 자리·시간, 무적)은 바꾸지 않는다.
    /// 같은 오브젝트의 UnitLink.View(IUnitView)의 Downed·Revived와 State만 보고 코어 Unit은 보지 않는다(#192).
    /// <para>
    /// 구성(뼈별 강체·충돌체·CharacterJoint)은 손으로 붙이지 않는다. 에디터 메뉴 Game/Characters/Build Ember Ragdoll(RagdollBuilder)이
    /// 뼈 이름 매핑에서 만들어 bodies에 넣는다. 첫 칸이 뿌리(골반)이고, 나머지 뼈(손가락, 손, 발, 목 등)는 부모 뼈를 따라간다.
    /// 평소에는 강체를 kinematic, 충돌체를 끈 채 두어 애니메이션·판정·성능에 영향이 없다.
    /// 래그돌 뼈끼리는 부딪친다(팔이 몸통을 뚫지 않게). 다만 기본 자세에서 이미 겹친 쌍(ignoredPairs, 빌더가 잰다)은 무너질 때 충돌을 끈다.
    /// </para>
    /// <list type="bullet">
    /// <item>쓰러지면: 뼈의 로컬 자세를 기억하고, 애니메이터를 끄고, 강체를 움직이게(연속 충돌) 하고 충돌체를 켠다. 쓰러지기 직전 이 오브젝트가
    /// 움직이던 속도(maxInheritedSpeed까지)를 모든 뼈에 넣어 달리다 쓰러지면 앞으로 넘어진다. 거의 서 있었으면 발을 축으로 몸 전체를 뒤로
    /// 넘어뜨리기 시작한다(standingTipRate). 그대로 두면 무릎과 뿔로 버틴 채 엎드려 서기 쉽다. 마지막으로 맞은 방향은 뷰가 주지 않아 쓰지 않는다.</item>
    /// <item>멈추면: 모든 뼈가 restSpeed보다 느린 상태가 restHoldTime 이어지거나 maxFallTime이 지나면 강체를 kinematic으로 돌려 그 자세로 굳힌다.
    /// 관절 한계와 바닥이 맞서 생기는 잔떨림이 없어지고 물리 계산도 멈춘다. 충돌체는 켜 둔다(다른 물체가 얹힐 수 있게).</item>
    /// <item>되살아나면: 강체를 멈춰 kinematic으로 되돌리고 충돌체를 끄고, 기억한 뼈 자세를 되돌린 뒤 애니메이터를 켠다(순간 전환).
    /// 부활 자리로 옮기는 것은 UnitLink가 먼저 한다(Revived를 먼저 듣는다). 뼈는 이 오브젝트의 자식이라 옮겨진 자리에 그대로 선다.</item>
    /// <item>연결이 풀리면 되돌린다. 다만 제거된 유닛(쓰러지자마자 빠지는 적)이면 오브젝트가 남은 동안 무너진 채로 둔다(DownedBodyColliders와 같다).
    /// 새 유닛을 연결하면 그 유닛의 상태를 따른다.</item>
    /// </list>
    /// 충돌: 뼈는 프리팹에서 Ignore Raycast 레이어다. 사격·돌진·넉백·접지 판정은 Physics.DefaultRaycastLayers로 보므로 몸을 보지 않는다.
    /// 플레이어와 적의 CharacterController는 지형과 같은 Default 레이어라 레이어로 가를 수 없어, 무너져 있는 동안 매 프레임
    /// characterScanRadius 안의 CharacterController와 유닛(UnitLink 아래)의 충돌체와 Physics.IgnoreCollision을 건다(DroppedMagazine과 같은 방식).
    /// 자기 캡슐(쓰러진 플레이어의 CharacterController는 켜진 채다)도 여기에 든다. 그래서 몸은 지형하고만 부딪친다.
    /// 그래픽이 없는 실행(전용 서버)에서는 무너뜨리지 않는다. 각 PC가 따로 계산하므로 무너진 자세는 PC마다 다를 수 있다.
    /// 카메라와 캡슐(이 오브젝트)은 움직이지 않는다. 몸 모델만 무너진다. 무너져 있는 동안 몸 스킨 메시의 경계는 뼈를 따라 다시 잰다(멀리 굴러가도 그려지게).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitLink))]
    public sealed class CharacterRagdoll : MonoBehaviour
    {
        /// <summary>몸을 무너뜨릴 수 있는지(그래픽 장치가 있는지). 전용 서버는 그래픽이 없다. 테스트가 바꾼다.</summary>
        internal static Func<bool> HasGraphics = () => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        private static readonly Collider[] Nearby = new Collider[64];

        // 수평으로 이보다(m/s) 느리면 서 있던 것으로 본다.
        private const float StandingSpeed = 1f;

        [Tooltip("몸 모델의 애니메이터. 무너져 있는 동안 끈다.")]
        [SerializeField] private Animator animator;

        [Tooltip("래그돌 뼈의 강체. 첫 칸이 뿌리(골반). RagdollBuilder가 채운다.")]
        [SerializeField] private Rigidbody[] bodies = Array.Empty<Rigidbody>();

        [Tooltip("기본 자세에서 이미 겹쳐 있어 서로 충돌을 끄는 래그돌 충돌체 쌍(두 칸씩). RagdollBuilder가 채운다.")]
        [SerializeField] private Collider[] ignoredPairs = Array.Empty<Collider>();

        [Tooltip("무너질 때 이어받는 이동 속도의 상한, m/s.")]
        [SerializeField, Min(0f)] private float maxInheritedSpeed = 8f;

        [Tooltip("rad/s. 거의 서 있다(수평 1m/s 미만) 쓰러지면 발을 축으로 몸 전체를 뒤로 이 각속도로 넘어뜨리기 시작한다.")]
        [SerializeField, Min(0f)] private float standingTipRate = 2f;

        [Tooltip("한 프레임 이동을 속도로 볼 상한, m/s. 이보다 빠른 이동(부활 자리로 옮기기 등)은 버린다.")]
        [SerializeField, Min(0.01f)] private float maxTrackedSpeed = 40f;

        [Tooltip("m. 무너져 있는 동안 매 프레임 골반에서 이 반경 안의 캐릭터와 충돌을 끈다. 가장 빠른 캐릭터가 한 프레임에 오는 거리보다 크게 둔다.")]
        [SerializeField, Min(0f)] private float characterScanRadius = 3f;

        [Tooltip("m/s. 모든 뼈가 이보다 느린 상태가 restHoldTime 이어지면 멈춘 것으로 보고 몸을 그 자세로 굳힌다(관절과 바닥이 맞서 생기는 잔떨림을 없앤다).")]
        [SerializeField, Min(0f)] private float restSpeed = 0.3f;

        [Tooltip("초. restSpeed 아래로 이만큼 이어지면 굳힌다.")]
        [SerializeField, Min(0f)] private float restHoldTime = 0.5f;

        [Tooltip("초. 쓰러진 뒤 이만큼 지나면 아직 움직여도 굳힌다.")]
        [SerializeField, Min(0f)] private float maxFallTime = 5f;

        private readonly List<Collider> colliders = new List<Collider>();
        private SkinnedMeshRenderer[] skins;
        private bool[] skinsWereUpdatingOffscreen = Array.Empty<bool>();
        private Vector3[] savedPositions = Array.Empty<Vector3>();
        private Quaternion[] savedRotations = Array.Empty<Quaternion>();
        private UnitLink link;
        private IUnitView view;
        private bool initialized;
        private bool animatorWasEnabled;
        private Vector3 lastPosition;
        private bool hasLastPosition;
        private Vector3 velocity;
        private float fallTime;
        private float calmTime;

        /// <summary>몸이 무너져 있는지.</summary>
        public bool IsActive { get; private set; }

        /// <summary>무너진 몸이 멈춰 그 자세로 굳었는지(강체를 kinematic으로 돌렸다. 충돌체는 켜 둔다).</summary>
        public bool IsResting { get; private set; }

        /// <summary>몸 모델의 애니메이터.</summary>
        public Animator Animator => animator;

        /// <summary>래그돌 뼈의 강체. 첫 칸이 뿌리.</summary>
        public IReadOnlyList<Rigidbody> Bodies => bodies;

        /// <summary>래그돌 뼈의 충돌체.</summary>
        internal IReadOnlyList<Collider> Colliders
        {
            get
            {
                CacheColliders();
                return colliders;
            }
        }

        /// <summary>기본 자세에서 겹쳐 서로 충돌을 끄는 충돌체 쌍의 수.</summary>
        public int IgnoredPairCount => ignoredPairs.Length / 2;

        /// <summary>서로 충돌을 끄는 i번째 쌍.</summary>
        internal (Collider, Collider) IgnoredPair(int index) => (ignoredPairs[index * 2], ignoredPairs[index * 2 + 1]);

        /// <summary>무너질 때 이어받는 속도의 상한, m/s.</summary>
        public float MaxInheritedSpeed => maxInheritedSpeed;

        /// <summary>캐릭터와 충돌을 끄는 반경, m.</summary>
        public float CharacterScanRadius => characterScanRadius;

        /// <summary>이 콜라이더가 어떤 래그돌의 뼈인지. DownedBodyColliders가 래그돌의 몸을 건드리지 않게 본다.</summary>
        internal static bool IsRagdollPart(Collider collider)
        {
            if (collider == null || collider.attachedRigidbody == null)
            {
                return false;
            }

            var ragdoll = collider.GetComponentInParent<CharacterRagdoll>(true);
            return ragdoll != null && Array.IndexOf(ragdoll.bodies, collider.attachedRigidbody) >= 0;
        }

        private void Awake()
        {
            Initialize();
        }

        /// <summary>
        /// 몸을 평소 상태(kinematic, 충돌체 꺼짐)로 두고 UnitLink를 듣기 시작한다. 이미 연결돼 있으면 바로 그 상태를 따른다.
        /// 두 번째부터는 아무 일도 하지 않는다. 씬에서는 Awake가 부른다(Awake가 불리지 않는 EditMode 테스트용으로 연다).
        /// </summary>
        internal void Initialize()
        {
            if (initialized)
            {
                return;
            }

            initialized = true;
            CacheColliders();
            SetPhysical(false);
            // 꺼져 있는 동안의 연결도 따라가도록 켜기·끄기가 아니라 수명 동안 듣는다(UnitFeedback과 같다).
            link = GetComponent<UnitLink>();
            link.Bound += OnLinkBound;
            link.Unbound += OnLinkUnbound;
            if (link.View != null)
            {
                OnLinkBound(link);
            }
        }

        private void OnDestroy()
        {
            if (link != null)
            {
                link.Bound -= OnLinkBound;
                link.Unbound -= OnLinkUnbound;
            }

            Detach();
        }

        private void Update()
        {
            Track(Time.deltaTime);
            if (IsActive)
            {
                IgnoreNearbyCharacters();
                Settle(Time.deltaTime);
            }
        }

        /// <summary>
        /// 무너진 몸이 멈췄는지 보고, 멈췄거나(모든 뼈가 restSpeed보다 느린 상태가 restHoldTime 이어짐) maxFallTime이 지나면
        /// 강체를 멈춰 kinematic으로 굳힌다. Update가 부르고, 테스트는 직접 부른다.
        /// </summary>
        internal void Settle(float dt)
        {
            if (!IsActive || IsResting || !(dt > 0f))
            {
                return;
            }

            fallTime += dt;
            var fastest = 0f;
            foreach (var body in bodies)
            {
                if (body != null)
                {
                    fastest = Mathf.Max(fastest, body.linearVelocity.magnitude);
                }
            }

            calmTime = fastest < restSpeed ? calmTime + dt : 0f;
            if (calmTime < restHoldTime && fallTime < maxFallTime)
            {
                return;
            }

            IsResting = true;
            foreach (var body in bodies)
            {
                if (body != null)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                    body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                    body.isKinematic = true;
                    body.interpolation = RigidbodyInterpolation.None;
                }
            }
        }

        /// <summary>이 오브젝트의 이동 속도를 잰다(무너질 때 이어받는다). Update가 부르고, 테스트는 직접 부른다.</summary>
        internal void Track(float dt)
        {
            if (!(dt > 0f))
            {
                return;
            }

            var position = transform.position;
            if (hasLastPosition)
            {
                var moved = position - lastPosition;
                velocity = moved.magnitude <= maxTrackedSpeed * dt ? moved / dt : Vector3.zero;
            }

            lastPosition = position;
            hasLastPosition = true;
        }

        /// <summary>
        /// 골반 둘레 characterScanRadius 안의 CharacterController와 유닛(UnitLink 아래)의 충돌체와 래그돌 뼈의 충돌을 끈다.
        /// 무너져 있는 동안 Update가 부르고, 무너질 때 바로 한 번 부른다. 테스트는 직접 부른다.
        /// </summary>
        internal void IgnoreNearbyCharacters()
        {
            if (bodies.Length == 0 || bodies[0] == null)
            {
                return;
            }

            CacheColliders();
            var count = Physics.OverlapSphereNonAlloc(bodies[0].position, characterScanRadius, Nearby, Physics.AllLayers,
                QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var other = Nearby[i];
                Nearby[i] = null;
                if (other == null || colliders.Contains(other))
                {
                    continue;
                }

                if (!(other is CharacterController) && other.GetComponentInParent<UnitLink>() == null)
                {
                    continue;
                }

                Ignore(other);
            }

            // 자기 캡슐은 반경과 상관없이 늘 뺀다(멀리 굴러가도 다시 일어설 때까지 부딪치지 않게).
            if (TryGetComponent<CharacterController>(out var own))
            {
                Ignore(own);
            }
        }

        // 쌍마다 지금 무시 중인지 보고 건다. 기억해 두지 않는 이유: 상대 충돌체를 껐다 켜면(부활 자리로 옮길 때 등) 무시가 풀린다.
        private void Ignore(Collider other)
        {
            foreach (var part in colliders)
            {
                if (part != null && !Physics.GetIgnoreCollision(part, other))
                {
                    Physics.IgnoreCollision(part, other, true);
                }
            }
        }

        private void OnLinkBound(UnitLink boundLink)
        {
            Detach();
            view = boundLink.View;
            view.Downed += OnDowned;
            view.Revived += OnRevived;
            Apply(view.State == Game.Core.UnitLifeState.Downed && !view.IsRemoved);
        }

        private void OnLinkUnbound(UnitLink unboundLink)
        {
            // 제거된 유닛(쓰러지자마자 빠지는 적)의 몸은 오브젝트가 남은 동안 무너진 채로 둔다.
            var keep = view != null && view.IsRemoved && IsActive;
            Detach();
            if (!keep)
            {
                Apply(false);
            }
        }

        private void Detach()
        {
            if (view != null)
            {
                view.Downed -= OnDowned;
                view.Revived -= OnRevived;
            }

            view = null;
        }

        private void OnDowned()
        {
            Apply(true);
        }

        private void OnRevived()
        {
            Apply(false);
        }

        // 무너뜨리거나 되돌린다. 같은 상태면 아무 일도 하지 않는다. 그래픽이 없으면 무너뜨리지 않는다.
        private void Apply(bool fallen)
        {
            if (fallen == IsActive || (fallen && (!HasGraphics() || bodies.Length == 0)))
            {
                return;
            }

            if (fallen)
            {
                Activate();
            }
            else
            {
                Deactivate();
            }
        }

        private void Activate()
        {
            IsActive = true;
            IsResting = false;
            fallTime = 0f;
            calmTime = 0f;
            SavePose();
            if (animator != null)
            {
                animatorWasEnabled = animator.enabled;
                animator.enabled = false;
            }

            // 충돌체를 켠 같은 프레임(다음 물리 계산 전)에 캐릭터와의 충돌을 끈다. 쓰러진 자리에 다른 캐릭터가 겹쳐 있어도 밀어내지 않는다.
            // 충돌체를 껐다 켜면 무시 설정이 풀릴 수 있어 켠 뒤에 건다.
            SetPhysical(true);
            for (var i = 0; i + 1 < ignoredPairs.Length; i += 2)
            {
                if (ignoredPairs[i] != null && ignoredPairs[i + 1] != null)
                {
                    Physics.IgnoreCollision(ignoredPairs[i], ignoredPairs[i + 1], true);
                }
            }

            IgnoreNearbyCharacters();
            TrackSkinBounds(true);
            var inherited = Vector3.ClampMagnitude(velocity, maxInheritedSpeed);
            // 거의 서 있던 몸은 그대로 주저앉아 무릎과 머리(뿔)로 버티고 엎드린 채 서는 일이 잦아, 발을 축으로 몸 전체를
            // 뒤로 standingTipRate(rad/s)만큼 돌리기 시작하게 한다(뼈마다 발에서의 높이 × 각속도).
            var flat = inherited;
            flat.y = 0f;
            var tipRate = flat.magnitude < StandingSpeed ? standingTipRate : 0f;
            var feet = transform.position.y;
            foreach (var body in bodies)
            {
                if (body != null)
                {
                    var height = Mathf.Max(0f, body.position.y - feet);
                    body.linearVelocity = inherited - transform.forward * (tipRate * height);
                    body.angularVelocity = Vector3.zero;
                }
            }
        }

        private void Deactivate()
        {
            IsActive = false;
            IsResting = false;
            foreach (var body in bodies)
            {
                if (body != null && !body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
            }

            SetPhysical(false);
            RestorePose();
            TrackSkinBounds(false);
            if (animator != null)
            {
                animator.enabled = animatorWasEnabled || animator.enabled;
            }
        }

        // 움직이는 몸: 강체를 움직이게 하고 충돌체를 켠다. 평소: kinematic, 충돌체 꺼짐, 보간 없음
        // (kinematic 강체를 애니메이터가 옮길 때 보간이 끼어들지 않게).
        private void SetPhysical(bool physical)
        {
            foreach (var body in bodies)
            {
                if (body == null)
                {
                    continue;
                }

                // 움직이는 동안은 연속 충돌(ContinuousDynamic)로 얇은 바닥(평면 메시)을 뚫고 빠지지 않게 한다. kinematic은 이 모드를 쓰지 못해 Discrete로 둔다.
                if (physical)
                {
                    body.isKinematic = false;
                    body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                }
                else
                {
                    body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                    body.isKinematic = true;
                }

                body.interpolation = physical ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
            }

            foreach (var part in colliders)
            {
                if (part != null)
                {
                    part.enabled = physical;
                }
            }
        }

        /// <summary>
        /// 무너져 있는 동안 몸 스킨 메시의 경계를 실제 뼈 위치로 매 프레임 다시 잰다(updateWhenOffscreen). 스킨 메시의 경계는
        /// rootBone(골반이 아니라 캡슐에 남는 뿌리 뼈)을 따라가므로, 몸이 캡슐에서 굴러가면 경계가 카메라 밖으로 판정돼 몸이 그려지지 않는다
        /// (그림자는 빛 기준이라 남는다). 되살아나면 원래 값으로 돌린다.
        /// </summary>
        private void TrackSkinBounds(bool fallen)
        {
            if (skins == null)
            {
                skins = (animator != null ? (Component)animator : this).GetComponentsInChildren<SkinnedMeshRenderer>(true);
                skinsWereUpdatingOffscreen = new bool[skins.Length];
            }

            for (var i = 0; i < skins.Length; i++)
            {
                if (skins[i] == null)
                {
                    continue;
                }

                if (fallen)
                {
                    skinsWereUpdatingOffscreen[i] = skins[i].updateWhenOffscreen;
                    skins[i].updateWhenOffscreen = true;
                }
                else
                {
                    skins[i].updateWhenOffscreen = skinsWereUpdatingOffscreen[i];
                }
            }
        }

        private void SavePose()
        {
            if (savedPositions.Length != bodies.Length)
            {
                savedPositions = new Vector3[bodies.Length];
                savedRotations = new Quaternion[bodies.Length];
            }

            for (var i = 0; i < bodies.Length; i++)
            {
                if (bodies[i] != null)
                {
                    var bone = bodies[i].transform;
                    savedPositions[i] = bone.localPosition;
                    savedRotations[i] = bone.localRotation;
                }
            }
        }

        private void RestorePose()
        {
            for (var i = 0; i < bodies.Length && i < savedPositions.Length; i++)
            {
                if (bodies[i] != null)
                {
                    bodies[i].transform.SetLocalPositionAndRotation(savedPositions[i], savedRotations[i]);
                }
            }
        }

        private void CacheColliders()
        {
            if (colliders.Count > 0)
            {
                return;
            }

            foreach (var body in bodies)
            {
                if (body != null)
                {
                    // 뼈의 충돌체와, 강체가 없는 자식(손에 든 무기 등)에 붙인 충돌체. 다른 래그돌 뼈 아래의 것은 그 뼈의 몫이다.
                    foreach (var part in body.GetComponentsInChildren<Collider>(true))
                    {
                        if (part.GetComponentInParent<Rigidbody>(true) == body)
                        {
                            colliders.Add(part);
                        }
                    }
                }
            }
        }
    }
}
