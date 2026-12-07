using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 이 오브젝트의 콜라이더가 머리 판정이라는 표시. 적(UnitLink) 아래 자식 오브젝트에 콜라이더(트리거 아님)와 함께 단다.
    /// PlayerWeapon은 맞힌 유닛의 머리 판정이 사격 레이에 걸리면 HitZone.Head로 피해를 준다(Attack.ApplyHit). 배율은 무기 데이터가 정한다.
    /// 머리 콜라이더는 몸 콜라이더(CharacterController) 안에 넣는 것을 기본으로 한다. 그러면 몸이 이미 차지한 자리라 이동 충돌이 바뀌지 않고,
    /// 몸을 뚫고 머리에 닿는 레이는 머리 높이로 들어온 레이뿐이다(PlayerWeapon.ResolveZone 참고).
    /// 트리거가 아니어야 하는 이유: 사격 레이는 트리거를 보지 않고(QueryTriggerInteraction.Ignore),
    /// 쓰러진 적의 몸을 판정에서 빼는 규칙(DownedBodyColliders)도 트리거가 아닌 콜라이더만 끈다. 그래서 쓰러진 적의 머리도 함께 빠진다.
    /// 범위 공격은 부위를 보지 않는다(이 표시를 보지 않고 Attack.ApplyHit(target, distance)를 쓴다).
    /// 자세한 사용법은 README_HeadHitbox.md.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider))]
    public sealed class HeadHitbox : MonoBehaviour
    {
        /// <summary>collider가 머리 판정이면 HitZone.Head, 아니거나 null이면 HitZone.Body. 같은 오브젝트에 이 표시가 있는지만 본다.</summary>
        public static HitZone ZoneOf(Collider collider)
        {
            return collider != null && collider.TryGetComponent<HeadHitbox>(out _) ? HitZone.Head : HitZone.Body;
        }

        private void Awake()
        {
            IgnoreOwnController();
        }

        /// <summary>
        /// 위쪽의 CharacterController(몸)가 이 머리 콜라이더와 부딪히지 않게 한다. 머리가 몸 밖으로 나와 있으면
        /// 점프나 밀림 때 자기 머리에 걸릴 수 있어서다. 이 설정은 콜라이더를 껐다 켜도 남는다.
        /// </summary>
        internal void IgnoreOwnController()
        {
            var controller = GetComponentInParent<CharacterController>(true);
            if (controller == null)
            {
                return;
            }

            foreach (var ownCollider in GetComponents<Collider>())
            {
                if (ownCollider != controller)
                {
                    Physics.IgnoreCollision(controller, ownCollider);
                }
            }
        }
    }
}
