using Game.Core;
using Game.Pooling;
using Game.Runtime;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>정한 시간이 지나면 유닛을 판에서 뺀다(#356, 루돌프 터렛). 서버에서만 돈다(클라에서는 Begin을 부르지 않는다).</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitLink))]
    public sealed class UnitLifetime : MonoBehaviour, IPoolable
    {
        private Unit owner;
        private float remaining;

        /// <summary>지금 연결된 유닛의 남은 시간을 정한다.</summary>
        public void Begin(float duration)
        {
            owner = GetComponent<UnitLink>().Unit;
            remaining = duration;
        }

        public void OnSpawned()
        {
        }

        public void OnDespawned()
        {
            owner = null;
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        internal void Step(float deltaTime)
        {
            if (owner == null || owner.IsRemoved || owner.State != UnitLifeState.Alive)
            {
                return;
            }

            remaining -= deltaTime;
            if (remaining <= 0f)
            {
                owner.Remove();
            }
        }
    }
}
