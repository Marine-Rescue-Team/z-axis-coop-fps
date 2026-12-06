using Game.Core;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 파괴 가능한 물체(Destructible) 사건을 임시 표시 프리팹으로 보인다(같은 오브젝트의 DestructibleLink에 연결된 물체). 규칙은 바꾸지 않는다.
    /// <para>
    /// 띄우는 자리 = anchor 위치 + anchor 회전 × offset(월드 m), 회전 = anchor 회전. 슬롯이 비어 있으면 띄우지 않는다.
    /// 피해 표시는 anchor의 자식으로 붙인다. 부서짐 표시는 물체가 꺼지므로 자식으로 붙이지 않고 그 자리에 둔다.
    /// </para>
    /// <para>
    /// 다시 연결(DestructibleLink.Bound, 새 판)과 연결 해제(Unbound), 컴포넌트가 꺼지거나 파괴될 때 띄운 것을 모두 지운다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(DestructibleLink))]
    public sealed class DestructibleFeedback : MonoBehaviour
    {
        [Tooltip("표시를 띄울 곳. 비우면 이 오브젝트.")]
        [SerializeField] private Transform anchor;

        [Tooltip("anchor에서 띄울 자리까지, m. anchor의 회전을 따른다(스케일은 따르지 않는다).")]
        [SerializeField] private Vector3 offset;

        [Tooltip("1회. Destructible.Damaged마다(부순 피해 포함) anchor에 붙여 띄운다. 수명은 프리팹의 FeedbackLifetime.")]
        [SerializeField] private GameObject damagedPrefab;

        [Tooltip("1회. Destructible.Broken(사격이든 돌진이든)에 그 자리에 띄운다(자식으로 붙이지 않는다). 수명은 프리팹의 FeedbackLifetime.")]
        [SerializeField] private GameObject brokenPrefab;

        private readonly FeedbackInstances instances = new FeedbackInstances();

        private DestructibleLink link;
        private Destructible destructible;

        /// <summary>남은 표시 인스턴스 수. 테스트용.</summary>
        internal int InstanceCount => instances.Count;

        private Transform Anchor => anchor != null ? anchor : transform;

        private bool CanSpawn => this != null && enabled && gameObject.activeInHierarchy;

        private void Awake()
        {
            Initialize();
        }

        /// <summary>
        /// DestructibleLink를 듣기 시작한다. 이미 연결돼 있으면 바로 붙는다. 두 번째부터는 아무 일도 하지 않는다.
        /// 씬에서는 Awake가 부른다(Awake가 불리지 않는 EditMode 테스트용으로 연다).
        /// </summary>
        internal void Initialize()
        {
            if (link != null)
            {
                return;
            }

            link = GetComponent<DestructibleLink>();
            link.Bound += OnLinkBound;
            link.Unbound += OnLinkUnbound;
            if (link.Destructible != null)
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
            instances.Clear();
        }

        private void OnLinkBound(DestructibleLink boundLink)
        {
            Detach();
            destructible = boundLink.Destructible;
            destructible.Damaged += OnDamaged;
            destructible.Broken += OnBroken;
        }

        private void OnLinkUnbound(DestructibleLink unboundLink)
        {
            Detach();
        }

        private void Detach()
        {
            if (destructible != null)
            {
                destructible.Damaged -= OnDamaged;
                destructible.Broken -= OnBroken;
            }

            destructible = null;
            instances.Clear();
        }

        private void OnDamaged(Destructible damaged, DamageInfo damage)
        {
            Spawn(damagedPrefab, true);
        }

        private void OnBroken(Destructible broken)
        {
            Spawn(brokenPrefab, false);
        }

        private void Spawn(GameObject prefab, bool attach)
        {
            if (prefab == null || !CanSpawn)
            {
                return;
            }

            var target = Anchor;
            instances.Spawn(prefab, target.position + target.rotation * offset, target.rotation,
                attach ? target : null, this);
        }
    }
}
