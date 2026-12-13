using Game.Core;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 거점(Gate) 사건을 임시 표시 프리팹으로 보인다(같은 오브젝트의 GateLink에 연결된 Gate). 규칙은 바꾸지 않는다.
    /// <para>
    /// 모든 슬롯 공통: 띄우는 자리 = anchor 위치 + anchor 회전 × offset(월드 m), 회전 = anchor 회전.
    /// anchor의 자식으로 붙인다(월드 크기를 지키므로 늘어난 스케일의 부모에서도 모양이 그대로다). 슬롯이 비어 있으면 띄우지 않는다.
    /// </para>
    /// <para>
    /// 다시 연결(GateLink.Bound, 새 판)과 연결 해제(Unbound), 컴포넌트가 꺼지거나 파괴될 때 띄운 것을 모두 지운다.
    /// 판이 끝나도 따로 하지 않는다(파괴 표시는 다시 시작할 때까지 남는다).
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(GateLink))]
    public sealed class GateFeedback : MonoBehaviour
    {
        [Tooltip("표시를 붙일 곳. 비우면 이 오브젝트.")]
        [SerializeField] private Transform anchor;

        [Tooltip("anchor에서 띄울 자리까지, m. anchor의 회전을 따른다(스케일은 따르지 않는다).")]
        [SerializeField] private Vector3 offset;

        [Tooltip("1회. Gate.Damaged마다(파괴시킨 피해 포함) anchor에 붙여 띄운다. 수명은 프리팹의 FeedbackLifetime.")]
        [SerializeField] private GameObject damagedPrefab;

        [Tooltip("지속(FeedbackLifetime 0). Gate.Destroyed부터 다시 연결(새 판)·연결 해제까지 anchor에 붙어 있다.")]
        [SerializeField] private GameObject destroyedPrefab;

        private readonly FeedbackInstances instances = new FeedbackInstances();

        private GateLink link;
        private Gate gate;
        private FeedbackSlot destroyed;

        /// <summary>남은 표시 인스턴스 수. 테스트용.</summary>
        internal int InstanceCount => instances.Count;

        /// <summary>파괴 표시 인스턴스. 없으면 null. 테스트용.</summary>
        internal GameObject DestroyedInstance => destroyed.Instance;

        private Transform Anchor => anchor != null ? anchor : transform;

        private void Awake()
        {
            Initialize();
        }

        /// <summary>
        /// GateLink를 듣기 시작한다. 이미 연결돼 있으면 바로 붙는다. 두 번째부터는 아무 일도 하지 않는다.
        /// 씬에서는 Awake가 부른다(Awake가 불리지 않는 EditMode 테스트용으로 연다).
        /// </summary>
        internal void Initialize()
        {
            if (link != null)
            {
                return;
            }

            link = GetComponent<GateLink>();
            link.Bound += OnLinkBound;
            link.Unbound += OnLinkUnbound;
            if (link.Gate != null)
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

        private void OnEnable()
        {
            // 꺼져 있던 동안 지운 파괴 표시를 다시 띄운다.
            UpdateDestroyed();
        }

        private void OnLinkBound(GateLink boundLink)
        {
            Detach();
            gate = boundLink.Gate;
            gate.Damaged += OnDamaged;
            gate.Destroyed += OnDestroyed;
            UpdateDestroyed();
        }

        private void OnLinkUnbound(GateLink unboundLink)
        {
            Detach();
        }

        private void Detach()
        {
            if (gate != null)
            {
                gate.Damaged -= OnDamaged;
                gate.Destroyed -= OnDestroyed;
            }

            gate = null;
            ClearAll();
        }

        private void ClearAll()
        {
            instances.Clear();
            destroyed = default;
        }

        private void UpdateDestroyed()
        {
            if (instances.Toggle(ref destroyed, CanSpawn && gate != null && gate.IsDestroyed))
            {
                destroyed.Instance = SpawnAtAnchor(destroyedPrefab);
            }
        }

        private void OnDamaged(Gate damaged, DamageInfo damage)
        {
            SpawnAtAnchor(damagedPrefab);
        }

        private void OnDestroyed(Gate destroyedGate)
        {
            UpdateDestroyed();
        }

        private bool CanSpawn => this != null && enabled && gameObject.activeInHierarchy;

        private GameObject SpawnAtAnchor(GameObject prefab)
        {
            if (prefab == null || !CanSpawn)
            {
                return null;
            }

            var target = Anchor;
            return instances.Spawn(prefab, target.position + target.rotation * offset, target.rotation, target, this);
        }
    }
}
