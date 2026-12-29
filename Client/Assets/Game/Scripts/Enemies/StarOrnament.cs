using Game.Core;
using Game.Pooling;
using Game.Runtime;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 트리 맨의 머리 위에 뜨는 별(#355). 유닛이라 체력이 있고 총에 맞는다. 보스를 따라다니고 스스로 움직이지 않는다.
    /// 정한 시간 안에 부수지 못하면 사라지며 모두를 별로 보이게 한다(StarVision). 보스가 먼저 쓰러지면 아무 일 없이 사라진다.
    /// 서버에서만 돈다. 클라의 별은 다른 적처럼 받은 위치로 움직인다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitLink))]
    public sealed class StarOrnament : MonoBehaviour, IPoolable
    {
        [Tooltip("모두를 별로 보일 때 씌울 모양. 콜라이더가 없어야 한다.")]
        [SerializeField] private GameObject disguisePrefab;

        [Tooltip("별의 반지름, m. 천장에 묻히지 않게 자리를 잡을 때 쓴다.")]
        [SerializeField, Min(0.01f)] private float radius = 0.6f;

        // 보스 머리에서 별 아래까지, m. 사이에 보스 체력바가 보인다.
        private const float Gap = 0.6f;

        private Unit boss;
        private Transform bossBody;
        private Unit owner;
        private StarVision vision;
        private string typeId;
        private float bossHeight;
        private float remaining;
        private float disguiseTime;

        public GameObject DisguisePrefab => disguisePrefab;

        /// <summary>지금 연결된 유닛의 별로 시작한다.</summary>
        /// <param name="starTypeId">이 별의 적 종류. 클라가 씌울 모양을 찾는 데 쓴다.</param>
        public void Initialize(UnitLink bossLink, float height, float duration, StarVision starVision, string starTypeId,
            float disguiseDuration)
        {
            boss = bossLink.Unit;
            bossBody = bossLink.transform;
            owner = GetComponent<UnitLink>().Unit;
            vision = starVision;
            typeId = starTypeId;
            bossHeight = height;
            remaining = duration;
            disguiseTime = disguiseDuration;
            Follow();
        }

        /// <summary>키가 height인 보스의 머리 위 별 자리. 천장이 낮으면 그 아래로 내린다.</summary>
        internal static Vector3 Place(Vector3 feet, float height, float radius)
        {
            var head = feet + Vector3.up * height;
            var top = LineOfSight.ClearPointToward(head, head + Vector3.up * (Gap + radius * 2f), LineOfSight.Layers);
            return top - Vector3.up * radius;
        }

        public void OnSpawned()
        {
        }

        public void OnDespawned()
        {
            boss = null;
            bossBody = null;
            owner = null;
            vision = null;
        }

        private void LateUpdate()
        {
            Step(Time.deltaTime);
        }

        internal void Step(float deltaTime)
        {
            if (owner == null || owner.IsRemoved || owner.State != UnitLifeState.Alive)
            {
                return;
            }

            if (boss.IsRemoved || boss.State != UnitLifeState.Alive || bossBody == null)
            {
                owner.Remove();
                return;
            }

            Follow();
            remaining -= deltaTime;
            if (remaining > 0f)
            {
                return;
            }

            // Remove가 이 오브젝트를 풀에 돌려주며 값을 비운다.
            var stars = vision;
            var id = typeId;
            var time = disguiseTime;
            owner.Remove();
            if (stars != null)
            {
                stars.Begin(id, disguisePrefab, time);
            }
        }

        private void Follow()
        {
            transform.position = Place(bossBody.position, bossHeight, radius);
        }
    }
}
