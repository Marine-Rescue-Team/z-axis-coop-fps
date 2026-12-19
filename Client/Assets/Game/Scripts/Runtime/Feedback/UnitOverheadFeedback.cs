using Game.Core;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 유닛 머리 위의 지속 표시(체력바, 기절, 붙잡힘)를 임시 표시 프리팹으로 보인다. 플레이어 캐릭터와 적 유닛(보스 포함)에 붙인다.
    /// 같은 오브젝트의 UnitLink에 연결된 유닛의 읽기 전용 상태(UnitLink.View)를 매 프레임 읽기만 하고 규칙은 바꾸지 않는다.
    /// 유닛이 아닌 것(상자, 거점 문, 설치물)에는 붙이지 않는다. UnitLink가 없으면 붙일 수도 없다.
    /// <para>
    /// 어떤 외관을 쓸지는 이 컴포넌트를 붙인 프리팹이 슬롯으로 정한다(적은 적용 체력바, 플레이어 캐릭터는 아군용, 보스는 보스용).
    /// 띄우는 자리와 방식은 UnitFeedback과 같다: anchor 위치 + anchor 회전 × offset에 띄워 anchor의 자식으로 붙인다(월드 크기 유지).
    /// 띄운 직후 인스턴스의 모든 IFeedbackUnit에 유닛의 상태(IUnitView)를 넘기고(체력바가 체력을 읽는 길), 화면을 향하는 부분(FeedbackKeepInView, FeedbackBillboard)을
    /// 그 자리에서 한 번 맞춘다(뜬 프레임부터 제자리·제 크기로 보이게).
    /// </para>
    /// <para>
    /// 내 캐릭터(1인칭): <see cref="IsLocalPlayer"/>가 true면 아무것도 띄우지 않는다(내 체력은 HUD에 있다).
    /// 플레이어 프리팹에서는 꺼 두고, 같은 오브젝트의 PlayerLocality가 내 캐릭터에만 켠다(오브젝트마다 실행 중에 정한다).
    /// </para>
    /// <para>
    /// 다시 연결(UnitLink.Bound, 새 판·풀에서 다시 꺼냄)과 연결 해제(Unbound, 유닛 Removed 포함), 컴포넌트가 꺼지거나 파괴될 때
    /// 띄운 것을 모두 지운다. 그래서 다시 쓰는 적은 가득 찬 새 체력바로 시작한다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitLink))]
    public sealed class UnitOverheadFeedback : MonoBehaviour
    {
        [Tooltip("표시를 붙일 곳. 비우면 이 오브젝트.")]
        [SerializeField] private Transform anchor;

        [Tooltip("anchor에서 띄울 자리까지, m. 보통 머리 꼭대기 조금 위. anchor의 회전을 따른다(스케일은 따르지 않는다).")]
        [SerializeField] private Vector3 offset;

        [Tooltip("내 캐릭터(1인칭)면 켠다. 켜면 아무것도 띄우지 않는다. 남의 캐릭터와 적은 끈다.")]
        [SerializeField] private bool localPlayer;

        [Tooltip("지속. 살아 있는 동안(쓰러지거나 연결이 풀리기 전까지) 붙어 있다. 체력바.")]
        [SerializeField] private GameObject alivePrefab;

        [Tooltip("지속. 기절(StunRemaining > 0)인 동안 붙어 있다.")]
        [SerializeField] private GameObject stunnedPrefab;

        [Tooltip("지속. IsHeld(붙잡혀 끌려가는 중)인 동안 붙어 있다.")]
        [SerializeField] private GameObject heldPrefab;

        private readonly FeedbackInstances instances = new FeedbackInstances();

        private UnitLink link;
        private IUnitView unit;
        private FeedbackSlot alive;
        private FeedbackSlot stunned;
        private FeedbackSlot held;

        /// <summary>
        /// 내 캐릭터(1인칭)인지. true면 아무것도 띄우지 않고, 떠 있던 것은 다음 갱신에서 지운다.
        /// 멀티플레이에서 로컬과 원격을 가르는 지점이다.
        /// </summary>
        public bool IsLocalPlayer
        {
            get => localPlayer;
            set => localPlayer = value;
        }

        /// <summary>체력바 인스턴스. 없으면 null. 테스트용.</summary>
        internal GameObject AliveInstance => alive.Instance;

        /// <summary>기절 표시 인스턴스. 없으면 null. 테스트용.</summary>
        internal GameObject StunnedInstance => stunned.Instance;

        /// <summary>붙잡힘 표시 인스턴스. 없으면 null. 테스트용.</summary>
        internal GameObject HeldInstance => held.Instance;

        private Transform Anchor => anchor != null ? anchor : transform;

        private void Awake()
        {
            Initialize();
        }

        /// <summary>
        /// UnitLink를 듣기 시작한다. 이미 연결돼 있으면 바로 붙는다. 두 번째부터는 아무 일도 하지 않는다.
        /// 씬에서는 Awake가 부른다(Awake가 불리지 않는 EditMode 테스트용으로 연다).
        /// </summary>
        internal void Initialize()
        {
            if (link != null)
            {
                return;
            }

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

            unit = null;
            ClearAll();
        }

        private void OnDisable()
        {
            ClearAll();
        }

        private void LateUpdate()
        {
            UpdatePersistent();
        }

        /// <summary>표시를 지금 상태에 맞춘다. 씬에서는 LateUpdate가 매 프레임 부른다.</summary>
        internal void UpdatePersistent()
        {
            var active = !localPlayer && this != null && enabled && gameObject.activeInHierarchy
                         && unit != null && !unit.IsRemoved;
            if (instances.Toggle(ref alive, active && unit.State == UnitLifeState.Alive))
            {
                alive.Instance = SpawnAtAnchor(alivePrefab);
            }

            if (instances.Toggle(ref stunned, active && unit.StunRemaining > 0f))
            {
                stunned.Instance = SpawnAtAnchor(stunnedPrefab);
            }

            if (instances.Toggle(ref held, active && unit.IsHeld))
            {
                held.Instance = SpawnAtAnchor(heldPrefab);
            }
        }

        private void OnLinkBound(UnitLink boundLink)
        {
            // 다른 유닛을 이으면 이전 유닛의 표시(깎인 체력바 포함)를 버리고 새로 띄운다.
            ClearAll();
            unit = boundLink.View;
            UpdatePersistent();
        }

        private void OnLinkUnbound(UnitLink unboundLink)
        {
            unit = null;
            ClearAll();
        }

        private void ClearAll()
        {
            instances.Clear();
            alive = default;
            stunned = default;
            held = default;
        }

        // 새로 띄운 표시의 LateUpdate는 이 프레임에 돌지 않을 수 있다(이 컴포넌트의 LateUpdate에서 띄웠을 때).
        // 그대로 두면 뜬 프레임에 화면을 향하지 않은 채 제 크기·제자리가 아닌 모습으로 한 번 그려지므로, 띄운 직후 바로 맞춘다.
        private static void FaceCameraNow(GameObject instance, Camera camera)
        {
            if (instance == null)
            {
                return;
            }

            foreach (var keep in instance.GetComponentsInChildren<FeedbackKeepInView>(true))
            {
                keep.Apply(camera);
            }

            foreach (var billboard in instance.GetComponentsInChildren<FeedbackBillboard>(true))
            {
                billboard.Face(camera);
            }
        }

        private GameObject SpawnAtAnchor(GameObject prefab)
        {
            var target = Anchor;
            var instance = instances.Spawn(prefab, target.position + target.rotation * offset, target.rotation, target,
                this);
            FeedbackInstances.SetUnit(instance, unit);
            FaceCameraNow(instance, Camera.main);
            return instance;
        }
    }
}
