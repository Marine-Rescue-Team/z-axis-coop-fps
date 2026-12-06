using System;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 맵 물체 하나와 코어 Destructible(파괴 가능한 물체) 하나를 잇는다. 이 오브젝트의 콜라이더(자식 포함)를 맞히면 그 Destructible이 피해 대상이다.
    /// 부서지면(Destructible.Broken) 그 즉시 자기와 자식의 콜라이더와 렌더러를 끈다. 그래서 같은 프레임의 돌진 이동과 사격에 막히지 않는다.
    /// 새 Destructible을 Bind하면 다시 켠다. 새 판마다 MatchRunner가 씬의 모든 DestructibleLink에 ResetNew를 부른다.
    /// 끄고 켜는 콜라이더와 렌더러는 처음 Bind할 때 찾아 둔다(나중에 붙은 표시 프리팹은 건드리지 않는다).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DestructibleLink : MonoBehaviour, IDamageableSource
    {
        [Tooltip("ResetNew로 새로 만들 때의 최대 체력.")]
        [SerializeField, Min(1)] private int maxHealth = 50;

        private Collider[] colliders;
        private Renderer[] renderers;

        /// <summary>연결된 물체. 연결 전·해제 후 null.</summary>
        public Destructible Destructible { get; private set; }

        /// <summary>피해 대상. 연결된 물체와 같다.</summary>
        public IDamageable Damageable => Destructible;

        /// <summary>Bind 직후. 표시(DestructibleFeedback)가 이걸 듣고 새 물체에 붙는다.</summary>
        public event Action<DestructibleLink> Bound;

        /// <summary>Unbind 직후. 연결돼 있었을 때만 올린다. 듣는 쪽은 이미 Destructible이 null인 상태를 본다.</summary>
        public event Action<DestructibleLink> Unbound;

        /// <summary>
        /// 연결한다. 이미 다른 물체에 연결돼 있으면 바꾼다(이때 Unbound는 올리지 않고 Bound만 올린다).
        /// 콜라이더와 렌더러는 새 물체가 부서지지 않았으면 켜고, 이미 부서졌으면 끈다.
        /// </summary>
        public void Bind(Destructible destructible)
        {
            if (destructible == null)
            {
                throw new ArgumentNullException(nameof(destructible));
            }

            Release();
            Destructible = destructible;
            destructible.Broken += OnBroken;
            SetPartsEnabled(!destructible.IsBroken);
            Bound?.Invoke(this);
        }

        /// <summary>인스펙터의 최대 체력으로 새 Destructible을 만들어 Bind한다(새 판에서 되살리기).</summary>
        public void ResetNew()
        {
            Bind(new Destructible(maxHealth));
        }

        /// <summary>연결을 푼다. 콜라이더와 렌더러는 다시 켠다. 연결돼 있지 않으면 아무 일도 하지 않는다.</summary>
        public void Unbind()
        {
            if (!Release())
            {
                return;
            }

            SetPartsEnabled(true);
            Unbound?.Invoke(this);
        }

        // 연결을 풀기만 하고 알리지 않는다. 연결돼 있었으면 true.
        private bool Release()
        {
            if (Destructible == null)
            {
                return false;
            }

            Destructible.Broken -= OnBroken;
            Destructible = null;
            return true;
        }

        private void OnBroken(Destructible broken)
        {
            SetPartsEnabled(false);
        }

        private void SetPartsEnabled(bool enabledNow)
        {
            if (colliders == null)
            {
                colliders = GetComponentsInChildren<Collider>(true);
                renderers = GetComponentsInChildren<Renderer>(true);
            }

            foreach (var part in colliders)
            {
                if (part != null)
                {
                    part.enabled = enabledNow;
                }
            }

            foreach (var part in renderers)
            {
                if (part != null)
                {
                    part.enabled = enabledNow;
                }
            }
        }

        private void OnDestroy()
        {
            Release();
        }
    }
}
