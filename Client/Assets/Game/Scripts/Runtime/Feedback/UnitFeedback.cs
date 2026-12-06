using Game.Core;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 유닛 사건을 임시 표시 프리팹으로 보인다. 적, 표적, 플레이어가 함께 쓴다(같은 오브젝트의 UnitLink에 연결된 유닛).
    /// 코어 사건(Unit.Damaged/Downed/Revived, IsInvincible)을 듣기만 하고 규칙은 바꾸지 않는다.
    /// <para>
    /// 모든 슬롯 공통: 띄우는 자리 = anchor 위치 + anchor 회전 × offset(월드 m), 회전 = anchor 회전(프리팹 +Z가 anchor 정면).
    /// anchor의 자식으로 붙인다(월드 크기를 지키므로 늘어난 스케일의 부모에서도 모양이 그대로다). 슬롯이 비어 있으면 띄우지 않는다.
    /// 적은 anchor를 비우고(자기 오브젝트) offset을 몸 위로, 플레이어는 anchor를 카메라로 두고 화면 앞 표시(화면 가장자리 틀)를 넣는다.
    /// </para>
    /// <para>
    /// 다시 연결(UnitLink.Bound, 새 판)과 연결 해제(Unbound, 유닛 Removed 포함), 컴포넌트가 꺼지거나 파괴될 때 띄운 것을 모두 지운다.
    /// 판이 끝나도 따로 하지 않는다(1회 표시는 수명대로 사라지고 지속 표시는 상태대로 남는다).
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitLink))]
    public sealed class UnitFeedback : MonoBehaviour
    {
        [Tooltip("표시를 붙일 곳. 비우면 이 오브젝트. 플레이어는 카메라.")]
        [SerializeField] private Transform anchor;

        [Tooltip("anchor에서 띄울 자리까지, m. anchor의 회전을 따른다(스케일은 따르지 않는다). 적은 몸 위.")]
        [SerializeField] private Vector3 offset;

        [Tooltip("1회. Unit.Damaged마다(쓰러뜨린 피해 포함) anchor에 붙여 띄운다. 수명은 프리팹의 FeedbackLifetime.")]
        [SerializeField] private GameObject damagedPrefab;

        [Tooltip("지속(FeedbackLifetime 0). 쓰러진 동안 anchor에 붙어 있다. Downed에 띄우고 Revived·연결 해제·다시 연결에서 지운다.")]
        [SerializeField] private GameObject downedPrefab;

        [Tooltip("1회. Unit.Revived마다 anchor에 붙여 띄운다.")]
        [SerializeField] private GameObject revivedPrefab;

        [Tooltip("지속(FeedbackLifetime 0). Unit.IsInvincible(부활 직후 무적)인 동안 anchor에 붙어 있다. 끝 사건이 없어 매 프레임 상태를 본다.")]
        [SerializeField] private GameObject invinciblePrefab;

        private readonly FeedbackInstances instances = new FeedbackInstances();

        private UnitLink link;
        private Unit unit;
        private FeedbackSlot downed;
        private FeedbackSlot invincible;

        /// <summary>남은 표시 인스턴스 수. 테스트용.</summary>
        internal int InstanceCount => instances.Count;

        /// <summary>쓰러짐 표시 인스턴스. 없으면 null. 테스트용.</summary>
        internal GameObject DownedInstance => downed.Instance;

        /// <summary>무적 표시 인스턴스. 없으면 null. 테스트용.</summary>
        internal GameObject InvincibleInstance => invincible.Instance;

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

            // 꺼져 있는 동안의 연결도 따라가도록 켜기·끄기가 아니라 수명 동안 듣는다.
            link = GetComponent<UnitLink>();
            link.Bound += OnLinkBound;
            link.Unbound += OnLinkUnbound;
            if (link.Unit != null)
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

        private void OnDisable()
        {
            ClearAll();
        }

        private void LateUpdate()
        {
            UpdatePersistent();
        }

        /// <summary>지속 표시(쓰러짐, 무적)를 지금 상태에 맞춘다. 씬에서는 LateUpdate가 매 프레임 부른다.</summary>
        internal void UpdatePersistent()
        {
            var active = enabled && gameObject.activeInHierarchy && unit != null && !unit.IsRemoved;
            if (instances.Toggle(ref downed, active && unit.State == UnitLifeState.Downed))
            {
                downed.Instance = SpawnAtAnchor(downedPrefab);
            }

            if (instances.Toggle(ref invincible, active && unit.IsInvincible))
            {
                invincible.Instance = SpawnAtAnchor(invinciblePrefab);
            }
        }

        private void OnLinkBound(UnitLink boundLink)
        {
            Detach();
            unit = boundLink.Unit;
            unit.Damaged += OnDamaged;
            unit.Downed += OnDowned;
            unit.Revived += OnRevived;
            UpdatePersistent();
        }

        private void OnLinkUnbound(UnitLink unboundLink)
        {
            Detach();
        }

        private void Detach()
        {
            if (unit != null)
            {
                unit.Damaged -= OnDamaged;
                unit.Downed -= OnDowned;
                unit.Revived -= OnRevived;
            }

            unit = null;
            ClearAll();
        }

        private void ClearAll()
        {
            instances.Clear();
            downed = default;
            invincible = default;
        }

        private void OnDamaged(Unit damaged, DamageInfo damage)
        {
            SpawnAtAnchor(damagedPrefab);
        }

        private void OnDowned(Unit downedUnit)
        {
            UpdatePersistent();
        }

        private void OnRevived(Unit revived)
        {
            UpdatePersistent();
            SpawnAtAnchor(revivedPrefab);
        }

        private GameObject SpawnAtAnchor(GameObject prefab)
        {
            // 파괴 중(OnDestroy 순서가 정해지지 않은 사건)이거나 꺼져 있으면 띄우지 않는다.
            if (prefab == null || this == null || !enabled || !gameObject.activeInHierarchy)
            {
                return null;
            }

            var target = Anchor;
            return instances.Spawn(prefab, target.position + target.rotation * offset, target.rotation, target, this);
        }
    }
}
