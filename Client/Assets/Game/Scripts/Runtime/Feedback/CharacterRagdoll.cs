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
    /// 래그돌 뼈끼리는 부딪친다(팔이 몸통을 뚫지 않게). 다만 기본 자세에서 이미 겹친 쌍(ignoredPairs, 빌더가 잰다)과
    /// 앉은 채 또는 두 다리가 함께 파묻힌 자세(옆걸음)로 쓰러지는 순간 깊이 겹친 쌍(정강이와 골반 등)은 무너질 때 충돌을 끈다.
    /// </para>
    /// <list type="bullet">
    /// <item>쓰러지면: 뼈의 로컬 자세를 기억하고, 애니메이터를 끄고, 강체를 움직이게(연속 충돌) 하고 충돌체를 켠다. 쓰러지기 직전 이 오브젝트가
    /// 움직이던 속도(maxInheritedSpeed까지)를 모든 뼈에 넣어 달리다 쓰러지면 앞으로 넘어진다. 거의 서 있었으면 발을 축으로 몸 전체를 뒤로
    /// 넘어뜨리기 시작한다(standingTipRate). 그대로 두면 무릎과 뿔로 버틴 채 엎드려 서기 쉽다.
    /// 쓰러뜨린 피해에 방향이 있으면(IUnitView.DownedDirection, #267) 뒤로 넘어뜨리는 대신 서 있든 달리든 그 수평 방향으로
    /// hitTipRate만큼 넘어뜨린다(이어받은 속도에 더한다).</item>
    /// <item>멈추면: 모든 뼈가 restSpeed보다 느린 상태가 restHoldTime 이어지거나 maxFallTime이 지나면 강체를 kinematic으로 돌려 그 자세로 굳힌다.
    /// 관절 한계와 바닥이 맞서 생기는 잔떨림이 없어지고 물리 계산도 멈춘다. 충돌체는 켜 둔다(다른 물체가 얹힐 수 있게).
    /// 굳을 때 닿아 있던 지형(받침)이 꺼지거나 없어지면(부서진 상자) 다시 움직인다.</item>
    /// <item>벽·상자에 막혀 선 채로 버티면(Collapse) 굳히지 않고 미끄럽게 해서 트인 쪽으로 밀어 무너뜨린다. 서 있던 자세에서 이미 벽 속에
    /// 들어가 있던 뼈(벽을 뚫던 총 등)는 그 벽과 부딪치지 않게 한다.</item>
    /// <item>되살아나면: 강체를 멈춰 kinematic으로 되돌리고 충돌체를 끄고, 기억한 뼈 자세를 되돌린 뒤 애니메이터를 켠다(순간 전환).
    /// 부활 자리로 옮기는 것은 UnitLink가 먼저 한다(Revived를 먼저 듣는다). 뼈는 이 오브젝트의 자식이라 옮겨진 자리에 그대로 선다.</item>
    /// <item>연결이 풀리면 되돌린다. 다만 제거된 유닛(쓰러지자마자 빠지는 적)이면 오브젝트가 남은 동안 무너진 채로 둔다(DownedBodyColliders와 같다).
    /// 새 유닛을 연결하면 그 유닛의 상태를 따른다.</item>
    /// </list>
    /// 충돌: 뼈는 프리팹에서 Ignore Raycast 레이어다. 사격·돌진·넉백·접지 판정은 Physics.DefaultRaycastLayers로 보므로 몸을 보지 않는다.
    /// 플레이어와 적의 CharacterController는 지형과 같은 Default 레이어라 레이어로 가를 수 없어, 무너져 있는 동안 매 프레임
    /// characterScanRadius 안의 CharacterController와 유닛(UnitLink 아래)의 충돌체와 Physics.IgnoreCollision을 건다(DroppedMagazine과 같은 방식).
    /// 자기 캡슐(쓰러진 플레이어의 CharacterController는 켜져 있을 수도, 꺼져 있을 수도 있다. 어느 쪽이든 같다)도 여기에 든다. 그래서 몸은 지형하고만 부딪친다.
    /// 그래픽이 없는 실행(전용 서버)에서는 무너뜨리지 않는다. 각 PC가 따로 계산하므로 무너진 자세는 PC마다 다를 수 있다.
    /// 쓰러지는 순간(쓰러뜨린 피해와 Downed 사이)에 이 오브젝트가 옮겨지면(공중에서 쓰러진 캡슐을 바닥에 내려놓기 등) 몸은 옮겨지기 전의
    /// 월드 자리에서 무너지기 시작한다(보이던 자리에서 이어받은 속도로 떨어진다). 부활하면 뼈의 로컬 자세가 돌아와 오브젝트 자리에 선다.
    /// 카메라와 캡슐(이 오브젝트)은 움직이지 않는다. 몸 모델만 무너진다. 무너져 있는 동안 몸 스킨 메시의 경계는 뼈를 따라 다시 잰다(멀리 굴러가도 그려지게).
    /// <para>
    /// 손에 든 물건(heldItems, 3인칭 소총. #269): 쓰러지면 손을 놓는다. 그 물건은 자기 강체·충돌체를 가진 따로 떨어지는 물체가 되어
    /// 몸 모델의 뿌리(애니메이터 오브젝트) 아래로 옮겨지고, 손이 있던 자리(쓰러지는 순간 옮겨졌으면 보이던 자리)에서 뼈와 같은 속도로 떨어진다.
    /// 몸(래그돌 뼈)과는 부딪치지 않는다. 쥐고 있던 손·아래팔과 겹친 채 시작하므로 부딪치게 하면 튀고, 빠져나온 뒤에 부딪치게 해도
    /// 벽에 기대 쓰러질 때 총이 몸과 벽 사이에 끼어 몸을 받쳐 선 채로 굳는다. 그래서 몸이 총 위로 넘어지면 총이 몸에 가려질 수 있다.
    /// 지형과는 부딪치고, 캐릭터와는 뼈처럼 충돌을 끈다. 굳히기·받침 감시는 뼈와 함께 한다. 서 있던 자세에서 이미 벽 속에 있던 물건은
    /// 그 벽을 무시하지 않고 벽 밖(긴 축을 따라 뒤로, 또는 몸 쪽)까지 옮겨 떨어뜨린다(벽 너머로 떨어지지 않게). 되살아나면 원래 부모(손의 소켓 자리)에
    /// 원래 로컬 위치·방향·크기로 돌아간다. 렌더러의 레이어는 바꾸지 않는다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitLink))]
    public sealed class CharacterRagdoll : MonoBehaviour
    {
        /// <summary>몸을 무너뜨릴 수 있는지(그래픽 장치가 있는지). 전용 서버는 그래픽이 없다. 테스트가 바꾼다.</summary>
        internal static Func<bool> HasGraphics = () => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        private static Collider[] nearby = new Collider[64];

        // 애니메이터 기본 층의 앉은 이동 상태(서 있는 것 포함).
        private static readonly int CrouchStateId = Animator.StringToHash("CrouchLocomotion");

        // 수평으로 이보다(m/s) 느리면 서 있던 것으로 본다.
        private const float StandingSpeed = 1f;

        // 초. 쓰러지고 이만큼은 버팀을 보지 않는다(처음에는 누구나 서 있다. 열린 곳에서는 이 사이에 저절로 넘어진다).
        private const float PropGraceTime = 0.6f;

        // 버티는 몸의 골반이 수평으로 이보다(m/s) 빠르면 이미 미끄러져 가는 것으로 보고 마찰을 되돌린다.
        // 허리가 접힌 몸은 골반이 (수직 포함) 이보다 빠르면 버티는 것으로 보지 않는다.
        private const float MaxSlideSpeed = 1f;

        [Tooltip("몸 모델의 애니메이터. 무너져 있는 동안 끈다.")]
        [SerializeField] private Animator animator;

        [Tooltip("래그돌 뼈의 강체. 첫 칸이 뿌리(골반). RagdollBuilder가 채운다.")]
        [SerializeField] private Rigidbody[] bodies = Array.Empty<Rigidbody>();

        [Tooltip("손에 든 물건(3인칭 무기)의 강체. 쓰러지면 손을 놓아 따로 떨어진다. RagdollBuilder가 채운다.")]
        [SerializeField] private Rigidbody[] heldItems = Array.Empty<Rigidbody>();

        [Tooltip("기본 자세에서 이미 겹쳐 있어 서로 충돌을 끄는 래그돌 충돌체 쌍(두 칸씩). RagdollBuilder가 채운다.")]
        [SerializeField] private Collider[] ignoredPairs = Array.Empty<Collider>();

        [Tooltip("무너질 때 이어받는 이동 속도의 상한, m/s.")]
        [SerializeField, Min(0f)] private float maxInheritedSpeed = 8f;

        [Tooltip("rad/s. 거의 서 있다(수평 1m/s 미만) 쓰러지면 발을 축으로 몸 전체를 뒤로 이 각속도로 넘어뜨리기 시작한다.")]
        [SerializeField, Min(0f)] private float standingTipRate = 2f;

        [Tooltip("rad/s. 쓰러뜨린 피해에 방향이 있으면(총알·투사체가 날아온 쪽, 폭발의 바깥쪽) 뒤로 넘어뜨리는 대신 발을 축으로 몸 전체를 그 방향으로 이 각속도로 넘어뜨리기 시작한다. 달리던 속도는 그대로 이어받고 여기에 더한다.")]
        [SerializeField, Min(0f)] private float hitTipRate = 2.5f;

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

        [Tooltip("골반이 발밑 지형에서 서 있을 때 높이의 이 비율보다 높으면 아직 무너지지 않은 것으로 본다(벽·상자에 막혀 선 채로 버팀). 몸통이 서 있으면 쓰러진 자리의 발 높이에서도 재고(상자에 걸터앉음), 허리가 접혔으면 멈춰 갈 때만 본다.")]
        [SerializeField, Range(0f, 1f)] private float uprightHipRatio = 0.7f;

        [Tooltip("m/s². 아직 무너지지 않았으면 윗몸을 가장 트인 쪽으로, 골반을 아래로 이 가속도로 민다.")]
        [SerializeField, Min(0f)] private float collapsePush = 10f;

        [Tooltip("초. 이만큼 밀어도 무너지지 않으면 그대로 굳힌다(물리 계산을 끝없이 하지 않게).")]
        [SerializeField, Min(0f)] private float maxStuckTime = 6f;

        [Tooltip("rad/s. 손에서 놓인 물건(무기)이 떨어지기 시작할 때 자기 긴 축(+Z) 둘레로 구르는 각속도. 옆으로 눕게 한다(바닥면으로 선 채 멈추지 않게).")]
        [SerializeField, Min(0f)] private float heldItemSpin = 3f;

        [Tooltip("m. 손에서 놓인 물건이 멈췄는지 볼 때 각속도에 곱하는 길이(무기 끝이 도는 빠르기). 넘어지는 중에 선 채로 굳지 않게 한다.")]
        [SerializeField, Min(0f)] private float heldItemRestRadius = 0.3f;

        private readonly List<Collider> colliders = new List<Collider>();

        // 움직이는 강체 전체(뼈 다음에 손에 든 물건)와 손에 든 물건의 충돌체.
        private readonly List<Rigidbody> moving = new List<Rigidbody>();
        private readonly List<Collider> itemColliders = new List<Collider>();
        private Transform[] itemParents = Array.Empty<Transform>();
        private Vector3[] itemPositions = Array.Empty<Vector3>();
        private Quaternion[] itemRotations = Array.Empty<Quaternion>();
        private Vector3[] itemScales = Array.Empty<Vector3>();
        private bool itemsReleased;

        // 손에서 놓인 물건마다: 옆으로 눕지 않은 채 거의 멈춰 있던 시간, 눕히려고 민 횟수(쓰러질 때마다 0).
        private float[] itemStillTime = Array.Empty<float>();
        private int[] itemTips = Array.Empty<int>();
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
        private float standingHip;
        private float standingTorso;
        private float standingTop;
        private int topIndex;
        private Vector3 pushDirection;
        private bool[] kneeBodies = Array.Empty<bool>();
        private static PhysicsMaterial Slippery;
        private PhysicsMaterial[] originalMaterials = Array.Empty<PhysicsMaterial>();
        private bool isSlippery;
        // 쓰러질 때 이미 겹쳐 있어 충돌을 끈 쌍(두 칸씩: 뼈와 벽, 뼈와 뼈). 되살아날 때 되돌린다.
        private readonly List<Collider> startInside = new List<Collider>();
        private float nextDirectionTime;
        private readonly List<Collider> supports = new List<Collider>();
        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static Collider[] overlaps = new Collider[32];

        // 쓰러뜨린 피해(Damaged, 이미 Downed 상태)를 받았을 때 이 오브젝트의 자리. Downed까지 그 사이에 옮겨지면 몸은 이 자리 기준으로 무너진다.
        private Vector3 rootAtDowningDamage;
        private bool hasRootAtDowningDamage;

        /// <summary>무너지는 중인데 아직 서 있거나 허리만 접은 자세로 버티는지(벽·상자에 막힘). 이 동안은 굳히지 않고 밀어 무너뜨린다.</summary>
        public bool IsPropped { get; private set; }

        /// <summary>몸이 무너져 있는지.</summary>
        public bool IsActive { get; private set; }

        /// <summary>무너진 몸이 멈춰 그 자세로 굳었는지(강체를 kinematic으로 돌렸다. 충돌체는 켜 둔다).</summary>
        public bool IsResting { get; private set; }

        /// <summary>몸 모델의 애니메이터.</summary>
        public Animator Animator => animator;

        /// <summary>래그돌 뼈의 강체. 첫 칸이 뿌리.</summary>
        public IReadOnlyList<Rigidbody> Bodies => bodies;

        /// <summary>손에 든 물건(3인칭 무기)의 강체. 쓰러지면 손을 놓아 따로 떨어진다.</summary>
        public IReadOnlyList<Rigidbody> HeldItems => heldItems;

        /// <summary>래그돌 뼈의 충돌체(손에 든 물건의 것 포함).</summary>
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

        /// <summary>방향 있는 피해로 쓰러질 때 그 방향으로 넘어뜨리는 각속도, rad/s.</summary>
        public float HitTipRate => hitTipRate;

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
            return ragdoll != null && (Array.IndexOf(ragdoll.bodies, collider.attachedRigidbody) >= 0 ||
                                       Array.IndexOf(ragdoll.heldItems, collider.attachedRigidbody) >= 0);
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
                WakeIfUnsupported();
            }
        }

        private void FixedUpdate()
        {
            Collapse(Time.fixedDeltaTime);
        }

        /// <summary>
        /// 무너지는 중에 몸이 아직 버티는지 본다. 쓰러지고 PropGraceTime이 지난 뒤, 골반이 바로 아래 지형에서 서 있을 때 높이의
        /// uprightHipRatio보다 높으면 버팀이다. 몸통이 45° 넘게 서 있으면 쓰러진 자리의 발 높이에서 재어 높아도 버팀이다(상자에 걸터앉음).
        /// 허리를 접고 엉덩이만 든 자세는 멈춰 가기 시작해야(calmTime) 버팀이고, 골반이 MaxSlideSpeed보다 빨라지면 아니다
        /// (떨어지거나 구르는 몸을 밀지 않는다). 벽이나 상자에 막혀 이어받은 속도·뒤로 넘어뜨리는 속도가 사라지고, 곧게 편 다리가
        /// 발의 마찰로 버티면 그렇게 된다.
        /// 버티는 동안은 몸을 마찰 없게 하고(골반이 수평으로 MaxSlideSpeed보다 빨리 미끄러져 가면 되돌린다), 윗몸을 가장 트인 쪽(0.5초마다 8방향 중 가장 멀리 트인 쪽, 뒤를 조금 선호, 사방이 막혔으면 밀지 않음)으로,
        /// 무릎을 앞으로, 골반을 아래로 collapsePush로 민다. 그동안은 굳히지 않는다(maxStuckTime까지).
        /// FixedUpdate가 부르고, 테스트는 직접 부른다.
        /// </summary>
        internal void Collapse(float dt)
        {
            var ground = 0f;
            var propped = IsActive && !IsResting && dt > 0f && fallTime >= PropGraceTime && bodies.Length >= 2 && bodies[0] != null &&
                          bodies[topIndex] != null && TryGroundBelow(bodies[0].position, out ground);
            if (propped)
            {
                var hipHeight = bodies[0].position.y;
                var uprightHip = uprightHipRatio * standingHip;
                var torsoUpright = bodies[topIndex].position.y - hipHeight >= 0.7f * standingTorso;
                // 허리가 접힌 몸은 멈춰 굳으려 할 때만 버팀이다. 떨어지거나 구르는 몸도 골반이 높은데, 그때 밀면 멀리 날아가거나 더 굴러 내려간다.
                propped = torsoUpright
                    ? hipHeight - Mathf.Min(ground, transform.position.y) >= uprightHip
                    : hipHeight - ground >= uprightHip && (calmTime > 0f || IsPropped) && bodies[0].linearVelocity.magnitude < MaxSlideSpeed;
            }

            IsPropped = propped;
            // 버티는 동안은 몸을 미끄럽게 한다. 곧게 선 다리는 발의 마찰로 버티므로, 미끄러지면 발이 빠지며 주저앉는다.
            // 이미 미끄러져 가는 몸은 마찰을 되돌린다. 계속 미끄러우면 미는 힘에 끝없이 빨라져 몇 미터씩 간다.
            // 떨어지는 몸(수직 속도가 수평의 절반을 넘음)은 그대로 둔다. 되돌리면 내려앉으며 발이 걸려 앞으로 더 굴러간다.
            var slippery = propped;
            if (propped)
            {
                var velocity = bodies[0].linearVelocity;
                var slide = new Vector2(velocity.x, velocity.z).magnitude;
                slippery = slide < MaxSlideSpeed || Mathf.Abs(velocity.y) > 0.5f * slide;
            }

            SetSlippery(slippery);
            if (!propped)
            {
                return;
            }

            if (fallTime >= nextDirectionTime)
            {
                nextDirectionTime = fallTime + 0.5f;
                var hipPosition = bodies[0].position;
                pushDirection = OpenestDirection(bodies[topIndex].position, new Vector3(hipPosition.x, ground + 0.3f, hipPosition.z));
            }

            var facing = transform.forward;
            facing.y = 0f;
            facing = facing.normalized;
            for (var i = 1; i < bodies.Length; i++)
            {
                var body = bodies[i];
                if (body == null || body.isKinematic)
                {
                    continue;
                }

                if (i < kneeBodies.Length && kneeBodies[i])
                {
                    // 무릎(서 있을 때 골반 아래쪽 뼈)은 앞으로 밀어 곧게 편 다리가 버티지 않고 접히게 한다.
                    body.AddForce(facing * collapsePush, ForceMode.Acceleration);
                    continue;
                }

                // 윗몸은 높은 뼈일수록 세게(발을 축으로 넘어뜨리는 모양).
                var share = Mathf.Clamp01((body.position.y - ground) / Mathf.Max(0.01f, standingTop));
                body.AddForce(pushDirection * (collapsePush * share), ForceMode.Acceleration);
            }

            if (!bodies[0].isKinematic)
            {
                // 골반은 아래로(주저앉는 모양), 그리고 트인 쪽으로 조금(상자 모서리에 걸터앉으면 미끄러져 내려오게).
                bodies[0].AddForce((Vector3.down + pushDirection * 0.5f) * collapsePush, ForceMode.Acceleration);
            }
        }

        // 래그돌 충돌체의 재질을 마찰 없는 재질로 바꾸거나 원래(프리팹의 것)로 되돌린다.
        private void SetSlippery(bool slippery)
        {
            if (slippery == isSlippery)
            {
                return;
            }

            isSlippery = slippery;
            if (slippery && Slippery == null)
            {
                Slippery = new PhysicsMaterial("RagdollSlippery")
                {
                    dynamicFriction = 0f,
                    staticFriction = 0f,
                    frictionCombine = PhysicsMaterialCombine.Minimum,
                    hideFlags = HideFlags.DontSave,
                };
            }

            if (originalMaterials.Length != colliders.Count)
            {
                originalMaterials = new PhysicsMaterial[colliders.Count];
                for (var i = 0; i < colliders.Count; i++)
                {
                    originalMaterials[i] = colliders[i] != null ? colliders[i].sharedMaterial : null;
                }
            }

            for (var i = 0; i < colliders.Count; i++)
            {
                if (colliders[i] != null)
                {
                    colliders[i].sharedMaterial = slippery ? Slippery : originalMaterials[i];
                }
            }
        }

        // 아래로 가장 가까운 지형(캐릭터·래그돌 뼈 제외)의 높이.
        private bool TryGroundBelow(Vector3 from, out float height)
        {
            height = 0f;
            var best = float.PositiveInfinity;
            var count = Physics.RaycastNonAlloc(from, Vector3.down, Hits, 5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                if (Hits[i].distance < best && IsTerrain(Hits[i].collider))
                {
                    best = Hits[i].distance;
                }
            }

            if (float.IsPositiveInfinity(best))
            {
                return false;
            }

            height = from.y - best;
            return true;
        }

        // 8방향 중 가장 멀리(1.5m까지) 트인 쪽. 트인 거리는 chest 높이와 low 높이(지형 위 0.3m, 걸터앉은 상자처럼 낮은 것) 중 짧은 쪽이다.
        // 같으면 뒤(-forward)에 가까운 쪽. 어느 쪽도 0.6m 넘게 트이지 않았으면(사방이 막힌 좁은 곳) 0을 돌려 옆으로는 밀지 않는다
        // (벽을 밀면 끼어 올라탄다). 그때는 무릎과 골반만 밀어 주저앉힌다.
        private Vector3 OpenestDirection(Vector3 chest, Vector3 low)
        {
            const float Reach = 1.5f;
            var back = -transform.forward;
            back.y = 0f;
            back = back.sqrMagnitude > 1e-6f ? back.normalized : Vector3.back;
            var bestScore = float.NegativeInfinity;
            var best = back;
            for (var k = 0; k < 8; k++)
            {
                var direction = Quaternion.AngleAxis(45f * k, Vector3.up) * back;
                var open = Mathf.Min(OpenDistance(chest, direction, Reach), OpenDistance(low, direction, Reach));
                var score = open + 0.1f * Vector3.Dot(direction, back);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = direction;
                }
            }

            return bestScore - 0.1f * Vector3.Dot(best, back) > 0.6f ? best : Vector3.zero;
        }

        // from에서 direction으로 지형까지의 거리(reach까지).
        private float OpenDistance(Vector3 from, Vector3 direction, float reach)
        {
            var open = reach;
            var count = Physics.RaycastNonAlloc(from, direction, Hits, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                if (Hits[i].distance < open && IsTerrain(Hits[i].collider))
                {
                    open = Hits[i].distance;
                }
            }

            return open;
        }

        // 몸이 부딪치는 지형인지(자기 뼈, 캐릭터 캡슐, 유닛의 충돌체가 아님).
        private bool IsTerrain(Collider other)
        {
            return other != null && !(other is CharacterController) && !colliders.Contains(other) && other.GetComponentInParent<UnitLink>() == null;
        }

        // 굳을 때 몸에 닿아 있던 지형(받침). 굳어 있는 동안 매 프레임 이것들이 꺼지거나 없어졌는지만 본다.
        private void CollectSupports()
        {
            supports.Clear();
            foreach (var part in colliders)
            {
                if (part == null || !part.enabled)
                {
                    continue;
                }

                var count = Around(part, 0.05f);
                for (var i = 0; i < count; i++)
                {
                    var other = overlaps[i];
                    overlaps[i] = null;
                    if (IsTerrain(other) && !supports.Contains(other))
                    {
                        supports.Add(other);
                    }
                }
            }
        }

        // part의 경계 상자(margin만큼 넓힌) 안의 충돌체를 overlaps에 모은다. 가득 차면 늘려서 다시 모은다.
        private static int Around(Collider part, float margin)
        {
            var bounds = part.bounds;
            var extents = bounds.extents + Vector3.one * margin;
            var count = Physics.OverlapBoxNonAlloc(bounds.center, extents, overlaps, Quaternion.identity, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            while (count == overlaps.Length)
            {
                overlaps = new Collider[overlaps.Length * 2];
                count = Physics.OverlapBoxNonAlloc(bounds.center, extents, overlaps, Quaternion.identity, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore);
            }

            return count;
        }

        // 서 있던 자세에서 이미 옆쪽 지형(벽) 속에 깊이 들어가 있던 뼈(벽에 붙어 선 채 벽을 뚫고 있던 총·팔 등)는 그 지형과 부딪치지
        // 않게 한다. 그대로 켜면 벽이 뼈를 밀어내며 몸을 띄우거나 좁은 곳에 끼워 올린다. 바닥처럼 아래에서 받치는 것(밀어내는 방향이 위)은
        // 그대로 둔다. 되살아날 때 되돌린다.
        private void IgnoreWallsAlreadyInside()
        {
            foreach (var part in colliders)
            {
                if (part == null || itemColliders.Contains(part))
                {
                    continue;
                }

                var count = Around(part, 0f);
                for (var i = 0; i < count; i++)
                {
                    var other = overlaps[i];
                    overlaps[i] = null;
                    if (!IsTerrain(other) || Physics.GetIgnoreCollision(part, other))
                    {
                        continue;
                    }

                    var pose = part.transform;
                    var wall = other.transform;
                    if (Physics.ComputePenetration(part, pose.position, pose.rotation, other, wall.position, wall.rotation, out var away,
                            out var depth) && depth > 0.02f && Mathf.Abs(away.y) < 0.7f)
                    {
                        Physics.IgnoreCollision(part, other, true);
                        startInside.Add(part);
                        startInside.Add(other);
                    }
                }
            }
        }

        // 앉은 자세를 보이다(ShowsCrouch) 쓰러지거나 정강이가 둘 이상의 쌍에서 깊이 겹친 자세로 쓰러지면, 그 순간 이미 깊이 겹쳐 있던 두 뼈는
        // 서로 부딪치지 않게 한다. 그대로 켜면 겹침은 두 뼈를 밀어내고 관절 한계는 도로 당겨, 맞서는 힘이 몸을 띄우고 바닥을 따라 밀고 가거나
        // 선 채로 굳힌다(#301). 살짝 닿은 쌍은 그대로 부딪친다. 관절로 이은 두 뼈는 관절이 이미 충돌을 끈다. 되살아날 때 되돌린다.
        // 옆걸음은 두 정강이가 모두 골반에 파묻히거나 두 다리가 엇갈려 겹친다. 앞으로 달릴 때는 접은 정강이 하나만 겹치고, 그것만으로는
        // 끄지 않는다. 끄면 다리가 골반 밑으로 접혀 들어가 좁은 곳에서 무릎 꿇고 앉은 채 굳는다. 걷는 속도나 방향이 아니라 자세를 본다.
        // 벽에 막히거나 방향을 바꾸는 동안에는 속도가 자세와 다르다.
        private void IgnoreBonesAlreadyOverlapping(bool crouched)
        {
            var first = startInside.Count;
            var calfPairs = 0;
            for (var i = 0; i < colliders.Count; i++)
            {
                for (var j = i + 1; j < colliders.Count; j++)
                {
                    var a = colliders[i];
                    var b = colliders[j];
                    if (a == null || b == null || a.attachedRigidbody == b.attachedRigidbody || AreJoined(a.attachedRigidbody, b.attachedRigidbody) ||
                        Physics.GetIgnoreCollision(a, b))
                    {
                        continue;
                    }

                    var poseA = a.transform;
                    var poseB = b.transform;
                    if (Physics.ComputePenetration(a, poseA.position, poseA.rotation, b, poseB.position, poseB.rotation, out _, out var depth) &&
                        depth > 0.02f)
                    {
                        startInside.Add(a);
                        startInside.Add(b);
                        if (IsCalf(a) || IsCalf(b))
                        {
                            calfPairs++;
                        }
                    }
                }
            }

            if (!crouched && calfPairs < 2)
            {
                startInside.RemoveRange(first, startInside.Count - first);
                return;
            }

            for (var i = first; i < startInside.Count; i += 2)
            {
                Physics.IgnoreCollision(startInside[i], startInside[i + 1], true);
            }
        }

        private static bool IsCalf(Collider part) => part.name.EndsWith("_Calf", StringComparison.Ordinal);

        // 애니메이터가 앉은 자세를 보이고 있는지. 앉거나 일어서며 섞이는 중(지금 상태나 다음 상태)도 다리가 접혀 있으므로 든다.
        // 모터나 앉기 입력이 아니라 화면에 나온 자세를 본다. 원격 캐릭터는 모터가 돌지 않고, 앉기를 푼 값이 쓰러짐보다 먼저 올 수도 있다.
        private bool ShowsCrouch()
        {
            if (animator == null || !animator.isActiveAndEnabled || !animator.isInitialized || animator.runtimeAnimatorController == null)
            {
                return false;
            }

            return animator.GetCurrentAnimatorStateInfo(0).shortNameHash == CrouchStateId ||
                   (animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).shortNameHash == CrouchStateId);
        }

        private static bool AreJoined(Rigidbody a, Rigidbody b)
        {
            return (a.TryGetComponent<Joint>(out var jointA) && jointA.connectedBody == b) ||
                   (b.TryGetComponent<Joint>(out var jointB) && jointB.connectedBody == a);
        }

        // 굳은 몸의 받침이 꺼지거나 없어지면(부서진 상자 등) 다시 움직이게 해 떨어지게 한다.
        internal void WakeIfUnsupported()
        {
            if (!IsResting)
            {
                return;
            }

            foreach (var support in supports)
            {
                if (support == null || !support.enabled || !support.gameObject.activeInHierarchy)
                {
                    IsResting = false;
                    fallTime = 0f;
                    calmTime = 0f;
                    Array.Clear(itemTips, 0, itemTips.Length);
                    nextDirectionTime = 0f;
                    supports.Clear();
                    SetPhysical(true);
                    return;
                }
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
            foreach (var body in moving)
            {
                if (body != null)
                {
                    fastest = Mathf.Max(fastest, body.linearVelocity.magnitude);
                    if (Array.IndexOf(heldItems, body) >= 0)
                    {
                        // 손에서 놓인 물건은 제자리에서 넘어지는 중에도(선 채로 기우는 처음) 중심은 거의 움직이지 않는다. 도는 빠르기도 본다.
                        fastest = Mathf.Max(fastest, body.angularVelocity.magnitude * heldItemRestRadius);
                    }
                }
            }

            TipStandingItems(dt);
            calmTime = fastest < restSpeed && !IsPropped && fallTime >= PropGraceTime ? calmTime + dt : 0f;
            if (calmTime < restHoldTime && fallTime < (IsPropped ? maxStuckTime : maxFallTime))
            {
                return;
            }

            IsResting = true;
            CollectSupports();
            foreach (var body in moving)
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
            var count = Physics.OverlapSphereNonAlloc(bodies[0].position, characterScanRadius, nearby, Physics.AllLayers,
                QueryTriggerInteraction.Ignore);
            while (count == nearby.Length)
            {
                // 가득 찼으면 빠진 콜라이더가 있을 수 있다. 늘려서 다시 모은다(DroppedMagazine과 같다).
                nearby = new Collider[nearby.Length * 2];
                count = Physics.OverlapSphereNonAlloc(bodies[0].position, characterScanRadius, nearby, Physics.AllLayers,
                    QueryTriggerInteraction.Ignore);
            }
            for (var i = 0; i < count; i++)
            {
                var other = nearby[i];
                nearby[i] = null;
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
            view.Damaged += OnDamaged;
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
                view.Damaged -= OnDamaged;
                view.Downed -= OnDowned;
                view.Revived -= OnRevived;
            }

            view = null;
            hasRootAtDowningDamage = false;
        }

        // 쓰러뜨린 피해는 Downed보다 먼저 온다. 그때의 자리를 기억해 두면 Downed를 먼저 들은 쪽(UnitLink)이 그 사이에 옮긴 만큼만 알 수 있다.
        // 부활 자리로 옮기기는 이보다 먼저(Revived) 일어나므로 섞이지 않는다.
        private void OnDamaged()
        {
            if (view != null && view.State == Game.Core.UnitLifeState.Downed)
            {
                rootAtDowningDamage = transform.position;
                hasRootAtDowningDamage = true;
            }
        }

        private void OnDowned()
        {
            Apply(true);
        }

        private void OnRevived()
        {
            hasRootAtDowningDamage = false;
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
            Array.Clear(itemTips, 0, itemTips.Length);
            Array.Clear(itemStillTime, 0, itemStillTime.Length);
            SavePose();
            var crouched = ShowsCrouch(); // 애니메이터를 끄기 전에 본다.
            if (animator != null)
            {
                animatorWasEnabled = animator.enabled;
                animator.enabled = false;
            }

            // 강체를 지금 뼈 자리에서 시작하게 한다. 같은 물리 프레임 안에 옮겨졌으면(부활 자리로 옮긴 직후 등) 강체는 아직 예전 자리에 있다
            // (autoSyncTransforms 꺼짐). 맞추지 않으면 그 예전 자리에서 무너진다.
            foreach (var body in bodies)
            {
                if (body != null)
                {
                    body.transform.GetPositionAndRotation(out var position, out var rotation);
                    body.position = position;
                    body.rotation = rotation;
                }
            }

            // 서 있을 때의 높이(아직 무너지지 않았는지 보는 기준). 가장 높은 뼈(머리)를 몸통 끝으로 본다.
            nextDirectionTime = 0f;
            supports.Clear();
            var feetHeight = transform.position.y;
            topIndex = 0;
            for (var i = 1; i < bodies.Length; i++)
            {
                if (bodies[i] != null && (bodies[topIndex] == null || bodies[i].position.y > bodies[topIndex].position.y))
                {
                    topIndex = i;
                }
            }

            standingHip = bodies[0] != null ? bodies[0].position.y - feetHeight : 0f;
            standingTop = bodies[topIndex] != null ? bodies[topIndex].position.y - feetHeight : 0f;
            standingTorso = standingTop - standingHip;
            if (kneeBodies.Length != bodies.Length)
            {
                kneeBodies = new bool[bodies.Length];
            }

            for (var i = 0; i < bodies.Length; i++)
            {
                kneeBodies[i] = i > 0 && bodies[i] != null && bodies[i].position.y - feetHeight < 0.75f * standingHip;
            }

            // 쓰러지는 순간에 옮겨진 만큼(rootShift) 몸을 되돌려, 옮겨지기 전에 보이던 자리에서 무너지게 한다.
            var rootShift = hasRootAtDowningDamage ? transform.position - rootAtDowningDamage : Vector3.zero;
            hasRootAtDowningDamage = false;
            if (rootShift.sqrMagnitude > 1e-8f)
            {
                ShiftBodies(-rootShift);
            }

            // 손에 든 물건은 손을 놓는다(손이 지금 있는 자리에서 따로 떨어진다).
            ReleaseItems();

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

            IgnoreBodyForItems();
            IgnoreBonesAlreadyOverlapping(crouched);
            IgnoreNearbyCharacters();
            PushItemsOutOfWalls();
            IgnoreWallsAlreadyInside();
            TrackSkinBounds(true);
            var inherited = Vector3.ClampMagnitude(velocity, maxInheritedSpeed);
            // 거의 서 있던 몸은 그대로 주저앉아 무릎과 머리(뿔)로 버티고 엎드린 채 서는 일이 잦아, 발을 축으로 몸 전체를
            // 뒤로 standingTipRate(rad/s)만큼 돌리기 시작하게 한다(뼈마다 발에서의 높이 × 각속도).
            // 쓰러뜨린 피해에 방향이 있으면 뒤 대신 그 수평 방향으로 hitTipRate만큼 넘어뜨린다. 달리던 속도에도 더한다.
            var flat = inherited;
            flat.y = 0f;
            var tipDirection = -transform.forward;
            var tipRate = flat.magnitude < StandingSpeed ? standingTipRate : 0f;
            if (TryHitDirection(out var hitDirection))
            {
                tipDirection = hitDirection;
                tipRate = hitTipRate;
            }

            var feet = transform.position.y - rootShift.y;
            foreach (var body in moving)
            {
                if (body != null)
                {
                    var height = Mathf.Max(0f, body.position.y - feet);
                    body.linearVelocity = inherited + tipDirection * (tipRate * height);
                    body.angularVelocity = Array.IndexOf(heldItems, body) >= 0 ? ItemSpin(body) : Vector3.zero;
                }
            }
        }

        // 손에서 놓인 물건이 도는 각속도: 자기 긴 축(앞 +Z, 무기는 총구 쪽) 둘레로 굴러 옆으로 눕게 한다.
        // 윗면이 수평으로 움직이는 쪽으로 넘어가는 방향으로 돌리고, 거의 제자리면 한쪽(오른쪽)으로 굴린다.
        private Vector3 ItemSpin(Rigidbody item)
        {
            var flat = item.linearVelocity;
            flat.y = 0f;
            var side = Vector3.Dot(item.transform.right, flat);
            var sign = side > 0.01f ? -1f : 1f;
            return item.transform.forward * (sign * heldItemSpin);
        }

        // 손에서 놓인 물건이 옆으로 눕지 않은 채(탄창 쪽·윗면·끝으로 섬) ItemTipHoldTime 동안 거의 멈춰 있으면, 옆면이 위로 오게 넘어가는 쪽으로
        // ItemTipSpin만큼 돌려 눕힌다. 바닥 한가운데서 상자 바닥면으로 선 채 멈추지 않게 한다. 벽에 막혀 넘어가지 못하면(기댐) 몇 번(MaxItemTips)만 민다.
        // 중심 둘레로 도는 빠르기라 모서리를 넘을 만큼(상자 바닥면이 좁고 높은 소총이 넘어가는 것을 보고 정함) 크게 둔다.
        private void TipStandingItems(float dt)
        {
            const float ItemTipHoldTime = 0.15f;
            const int MaxItemTips = 3;
            const float ItemTipSpin = 7f;
            if (itemStillTime.Length != heldItems.Length)
            {
                itemStillTime = new float[heldItems.Length];
                itemTips = new int[heldItems.Length];
            }

            for (var i = 0; i < heldItems.Length; i++)
            {
                var item = heldItems[i];
                if (item == null || item.isKinematic || itemTips[i] >= MaxItemTips)
                {
                    continue;
                }

                var right = item.rotation * Vector3.right;
                var still = item.linearVelocity.magnitude < restSpeed && item.angularVelocity.magnitude * heldItemRestRadius < restSpeed;
                itemStillTime[i] = still && Mathf.Abs(right.y) < 0.7f ? itemStillTime[i] + dt : 0f;
                if (itemStillTime[i] < ItemTipHoldTime)
                {
                    continue;
                }

                // 오른쪽 축을 위로 돌리는 축(오른쪽 × 위). 탄창 쪽으로 서 있으면 긴 축, 끝으로 서 있으면 윗면 축이 된다.
                var axis = Vector3.Cross(right, Vector3.up);
                if (axis.sqrMagnitude < 1e-6f)
                {
                    continue;
                }

                item.angularVelocity = axis.normalized * ItemTipSpin;
                itemStillTime[i] = 0f;
                itemTips[i]++;
            }
        }

        // 쓰러뜨린 피해의 수평 방향(길이 1). 뷰가 없거나, 방향 없는 피해였거나, 거의 위아래로만 민 피해면 false.
        private bool TryHitDirection(out Vector3 direction)
        {
            direction = view != null ? view.DownedDirection : Vector3.zero;
            direction.y = 0f;
            if (!(direction.sqrMagnitude > 0.01f) || float.IsInfinity(direction.sqrMagnitude))
            {
                direction = Vector3.zero;
                return false;
            }

            direction.Normalize();
            return true;
        }

        // 뼈를 월드에서 offset만큼 옮긴다(트랜스폼과 강체 모두). 뼈는 서로 부모·자식이라 월드 자리를 먼저 잰 뒤 위쪽 뼈부터 놓는다.
        private void ShiftBodies(Vector3 offset)
        {
            var targets = new Vector3[bodies.Length];
            var depths = new int[bodies.Length];
            for (var i = 0; i < bodies.Length; i++)
            {
                if (bodies[i] == null)
                {
                    continue;
                }

                targets[i] = bodies[i].transform.position + offset;
                for (var parent = bodies[i].transform.parent; parent != null; parent = parent.parent)
                {
                    depths[i]++;
                }
            }

            var order = new int[bodies.Length];
            for (var i = 0; i < order.Length; i++)
            {
                order[i] = i;
            }

            Array.Sort(order, (a, b) => depths[a].CompareTo(depths[b]));
            foreach (var i in order)
            {
                if (bodies[i] != null)
                {
                    bodies[i].transform.position = targets[i];
                }
            }

            foreach (var body in bodies)
            {
                if (body != null)
                {
                    body.position = body.transform.position;
                }
            }
        }

        private void Deactivate()
        {
            IsActive = false;
            IsResting = false;
            IsPropped = false;
            SetSlippery(false);
            supports.Clear();
            for (var i = 0; i + 1 < startInside.Count; i += 2)
            {
                if (startInside[i] != null && startInside[i + 1] != null)
                {
                    Physics.IgnoreCollision(startInside[i], startInside[i + 1], false);
                }
            }

            startInside.Clear();
            foreach (var body in moving)
            {
                if (body != null && !body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
            }

            SetPhysical(false);
            RestorePose();
            RestoreItems();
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
            CacheColliders();
            foreach (var body in moving)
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

            moving.Clear();
            itemColliders.Clear();
            foreach (var body in bodies)
            {
                AddColliders(body, colliders);
            }

            foreach (var item in heldItems)
            {
                AddColliders(item, itemColliders);
            }

            colliders.AddRange(itemColliders);
        }

        // 강체 body의 충돌체(그 오브젝트와 강체가 없는 자식의 것. 다른 강체 아래의 것은 그 강체의 몫이다)를 list에 넣고 body를 moving에 넣는다.
        private void AddColliders(Rigidbody body, List<Collider> list)
        {
            if (body == null)
            {
                return;
            }

            moving.Add(body);
            foreach (var part in body.GetComponentsInChildren<Collider>(true))
            {
                if (part.GetComponentInParent<Rigidbody>(true) == body)
                {
                    list.Add(part);
                }
            }
        }

        // 손에 든 물건을 손에서 떼어 몸 모델의 뿌리 아래로 옮긴다(월드 자리·크기는 그대로). 원래 부모와 로컬 자세는 되살아날 때 쓴다.
        private void ReleaseItems()
        {
            if (itemParents.Length != heldItems.Length)
            {
                itemParents = new Transform[heldItems.Length];
                itemPositions = new Vector3[heldItems.Length];
                itemRotations = new Quaternion[heldItems.Length];
                itemScales = new Vector3[heldItems.Length];
            }

            var holder = animator != null ? animator.transform : transform;
            for (var i = 0; i < heldItems.Length; i++)
            {
                var item = heldItems[i];
                if (item == null)
                {
                    continue;
                }

                var t = item.transform;
                itemParents[i] = t.parent;
                itemPositions[i] = t.localPosition;
                itemRotations[i] = t.localRotation;
                itemScales[i] = t.localScale;
                t.SetParent(holder, true);
                t.GetPositionAndRotation(out var position, out var rotation);
                item.position = position;
                item.rotation = rotation;
            }

            itemsReleased = true;
        }

        // 손에 든 물건을 원래 부모(손의 소켓 자리)에 원래 로컬 자세로 되돌린다.
        private void RestoreItems()
        {
            if (!itemsReleased)
            {
                return;
            }

            itemsReleased = false;
            for (var i = 0; i < heldItems.Length && i < itemParents.Length; i++)
            {
                var item = heldItems[i];
                if (item == null || itemParents[i] == null)
                {
                    continue;
                }

                var t = item.transform;
                t.SetParent(itemParents[i], false);
                t.SetLocalPositionAndRotation(itemPositions[i], itemRotations[i]);
                t.localScale = itemScales[i];
            }
        }

        // 손에 든 물건은 몸(래그돌 뼈)과 부딪치지 않는다. 충돌체를 켠 뒤에 건다(껐다 켜면 풀릴 수 있다).
        private void IgnoreBodyForItems()
        {
            foreach (var item in itemColliders)
            {
                if (item == null)
                {
                    continue;
                }

                foreach (var part in colliders)
                {
                    if (part != null && !itemColliders.Contains(part) && !Physics.GetIgnoreCollision(item, part))
                    {
                        Physics.IgnoreCollision(item, part, true);
                    }
                }
            }
        }

        // 서 있던 자세에서 옆쪽 지형(벽) 속에 들어가 있던 손에 든 물건(벽을 뚫던 총)을 수평으로 조금씩 옮겨 벽 밖에 놓는다.
        // 벽을 무시하게 하면 벽 너머로 떨어지고, 그대로 켜면 물리가 벽 밖으로 밀어내는데 많이 박혀 있으면 벽 반대편으로 밀려 나간다.
        // 옮기는 쪽은 둘이다: 물건의 긴 축을 따라 뒤로(총구 반대쪽, 손이 있는 내 쪽) 당기기와 몸(골반) 쪽. 0.05m씩 늘리며 먼저 빠지는 자리에 둔다.
        // 최대 거리는 물건의 크기(경계 대각선) + ItemPullMargin이라 긴 무기가 벽을 끝까지 뚫고 있어도 빠진다.
        // 그래도 빠지지 않으면(사방이 막힘) 골반 자리(수평)에 두고, 거기서도 박혀 있는 벽은 그 물건과 부딪치지 않게 해 벽 반대편으로 밀려 나가지 않게 한다.
        private void PushItemsOutOfWalls()
        {
            const float Step = 0.05f;
            const float ItemPullMargin = 0.3f;
            if (bodies.Length == 0 || bodies[0] == null)
            {
                return;
            }

            var hip = bodies[0].position;
            foreach (var part in itemColliders)
            {
                if (part == null || part.attachedRigidbody == null)
                {
                    continue;
                }

                var body = part.attachedRigidbody;
                var start = body.position;
                var rotation = body.rotation;
                var reach = part.bounds.size.magnitude + ItemPullMargin;
                var radius = reach + part.bounds.extents.magnitude + 0.5f;
                var count = Physics.OverlapSphereNonAlloc(start, radius, nearby, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                while (count == nearby.Length)
                {
                    nearby = new Collider[nearby.Length * 2];
                    count = Physics.OverlapSphereNonAlloc(start, radius, nearby, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                }

                walls.Clear();
                for (var i = 0; i < count; i++)
                {
                    if (IsTerrain(nearby[i]))
                    {
                        walls.Add(nearby[i]);
                    }

                    nearby[i] = null;
                }

                if (InsideWall(part, start, rotation))
                {
                    var back = rotation * Vector3.back;
                    back.y = 0f;
                    var toHip = hip - start;
                    toHip.y = 0f;
                    var moved = false;
                    for (var distance = Step; distance <= reach + 1e-4f && !moved; distance += Step)
                    {
                        moved = TryPlaceItem(part, body, back, start, distance, rotation) ||
                                TryPlaceItem(part, body, toHip, start, distance, rotation);
                    }

                    if (!moved)
                    {
                        var fallback = new Vector3(hip.x, start.y, hip.z);
                        MoveItem(body, fallback);
                        IgnoreWallsInside(part, fallback, rotation);
                    }
                }

                walls.Clear();
            }
        }

        // direction(수평, 길이 무관) 쪽으로 distance 옮긴 자리가 벽 밖이면 거기로 옮기고 true.
        private bool TryPlaceItem(Collider part, Rigidbody body, Vector3 direction, Vector3 start, float distance, Quaternion rotation)
        {
            if (direction.sqrMagnitude < 1e-6f)
            {
                return false;
            }

            var position = start + direction.normalized * distance;
            if (InsideWall(part, position, rotation))
            {
                return false;
            }

            MoveItem(body, position);
            return true;
        }

        private static void MoveItem(Rigidbody body, Vector3 position)
        {
            body.transform.position = position;
            body.position = position;
        }

        // 물건이 position에 있을 때 옆으로 깊이 박혀 있는 walls는 그 물건과 부딪치지 않게 한다(되살아날 때 되돌린다).
        private void IgnoreWallsInside(Collider part, Vector3 position, Quaternion rotation)
        {
            foreach (var wall in walls)
            {
                if (wall != null && Penetrates(part, position, rotation, wall))
                {
                    Physics.IgnoreCollision(part, wall, true);
                    startInside.Add(part);
                    startInside.Add(wall);
                }
            }
        }

        private readonly List<Collider> walls = new List<Collider>();

        // 물건의 충돌체 part가 강체 자리 position·rotation에 있을 때 walls 중 하나에 옆으로(밀어내는 방향이 위가 아님) 깊이 들어가 있는지.
        private bool InsideWall(Collider part, Vector3 position, Quaternion rotation)
        {
            foreach (var wall in walls)
            {
                if (wall != null && Penetrates(part, position, rotation, wall))
                {
                    return true;
                }
            }

            return false;
        }

        // 물건의 충돌체 part가 강체 자리 position·rotation에 있을 때 wall에 옆으로(밀어내는 방향이 위가 아님) 0.02m보다 깊이 들어가 있는지.
        private static bool Penetrates(Collider part, Vector3 position, Quaternion rotation, Collider wall)
        {
            // 충돌체는 강체 오브젝트에 있다고 본다(빌더가 그렇게 만든다). 자식에 있으면 강체 기준 상대 자세를 옮겨 쓴다.
            var pose = part.transform;
            var body = part.attachedRigidbody.transform;
            var partPosition = position + rotation * Quaternion.Inverse(body.rotation) * (pose.position - body.position);
            var partRotation = rotation * Quaternion.Inverse(body.rotation) * pose.rotation;
            var w = wall.transform;
            return Physics.ComputePenetration(part, partPosition, partRotation, wall, w.position, w.rotation, out var away, out var depth) &&
                   depth > 0.02f && Mathf.Abs(away.y) < 0.7f;
        }
    }
}
