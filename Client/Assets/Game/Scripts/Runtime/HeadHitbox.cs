using System.Collections.Generic;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 적의 머리 판정. 콜라이더가 아니라 이 오브젝트의 transform 기준 구(Center, Radius)다. 적(UnitLink) 아래 자식에 단다.
    /// PlayerWeapon은 사격 레이가 맞힌 유닛을 정한 뒤, 그 레이가 같은 유닛의 머리 구를 지나면 HitZone.Head로 피해를 준다(배율은 무기 데이터).
    /// 콜라이더를 쓰지 않는 이유: 자식 콜라이더는 물리 위치가 움직이는 몸(CharacterController.Move)을 1~2프레임 늦게 따라와
    /// 머리가 없던 자리를 맞히는 오판정이 나고, 단단한 콜라이더라 돌진·겹친 자리 빠져나오기 같은 이동도 막았다(#99 검증).
    /// 구는 쏘는 순간의 transform에서 계산하므로 늦지 않고, 물리에 아무 영향이 없다(이동, 돌진, 상자 재생성 자리 검사, 쓰러진 몸 규칙과 무관).
    /// 머리 구는 몸 안에 둔다. 그러면 머리를 지나는 레이는 늘 몸에 먼저 맞으므로, 몸을 맞힌 레이만 보면 된다.
    /// 몸은 CharacterController에 선언된 캡슐이다(PlayerWeapon.FindHit, BodyHitShape, #237). 물리 모양(약 0.8배)이 아니다.
    /// 쓰러진 적·플레이어는 몸 콜라이더가 꺼져(DownedBodyColliders) 레이가 몸을 맞히지 않으므로 머리도 맞지 않는다.
    /// 범위 공격은 부위를 보지 않는다(Attack.ApplyHit(target, distance)는 몸). 사용법은 README_HeadHitbox.md.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HeadHitbox : MonoBehaviour
    {
        private static readonly List<HeadHitbox> Found = new List<HeadHitbox>();

        [Tooltip("구의 중심. 이 오브젝트 기준(로컬) 위치.")]
        [SerializeField] private Vector3 center;

        [Tooltip("구의 반경, m(이 오브젝트의 크기 배율이 곱해진다). 몸(CharacterController 캡슐) 안에 들어가게 둔다.")]
        [SerializeField, Min(0.01f)] private float radius = 0.3f;

        /// <summary>구의 중심(로컬).</summary>
        public Vector3 Center
        {
            get => center;
            set => center = value;
        }

        /// <summary>구의 반경(로컬, m). 0.01 이상으로 맞춘다.</summary>
        public float Radius
        {
            get => radius;
            set => radius = Mathf.Max(0.01f, value);
        }

        /// <summary>지금 transform 기준 구의 중심(월드).</summary>
        public Vector3 WorldCenter => transform.TransformPoint(center);

        /// <summary>지금 transform 기준 구의 반경(월드). 크기 배율 가운데 가장 큰 축을 쓴다.</summary>
        public float WorldRadius
        {
            get
            {
                var scale = transform.lossyScale;
                return radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            }
        }

        /// <summary>ray가 원점에서 maxDistance 안에서 이 구를 지나면 true(원점이 구 안이어도 true).</summary>
        public bool Intersects(Ray ray, float maxDistance)
        {
            var toCenter = WorldCenter - ray.origin;
            var r = WorldRadius;
            var along = Vector3.Dot(toCenter, ray.direction.normalized);
            var closestSqr = toCenter.sqrMagnitude - along * along;
            if (closestSqr > r * r)
            {
                return false;
            }

            var half = Mathf.Sqrt(r * r - closestSqr);
            // 들어가는 거리와 나오는 거리. 나오는 곳이 원점 뒤거나 들어가는 곳이 최대 거리 너머면 지나지 않는다.
            return along + half >= 0f && along - half <= maxDistance;
        }

        /// <summary>
        /// owner 유닛의 머리 구 가운데 ray가 maxDistance 안에서 지나는 것이 있으면 true.
        /// owner 아래라도 다른 UnitLink 아래에 있는 머리(그 유닛의 몫)와 꺼진 오브젝트·컴포넌트는 보지 않는다.
        /// </summary>
        public static bool RayHitsHeadOf(UnitLink owner, Ray ray, float maxDistance)
        {
            if (owner == null)
            {
                return false;
            }

            owner.GetComponentsInChildren(false, Found);
            var hit = false;
            foreach (var head in Found)
            {
                if (head.enabled && head.GetComponentInParent<UnitLink>() == owner && head.Intersects(ray, maxDistance))
                {
                    hit = true;
                    break;
                }
            }

            Found.Clear();
            return hit;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.9f);
            Gizmos.DrawWireSphere(WorldCenter, WorldRadius);
        }
    }
}
