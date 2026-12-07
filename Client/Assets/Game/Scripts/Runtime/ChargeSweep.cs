using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 돌진 공통 처리(Unity 쪽). 돌진기 드라이버 하나가 하나씩 가지고, 매 프레임 이동(AddDisplacement, CharacterController.Move) 전에 BeforeMove를 부른다.
    /// 이번 프레임의 돌진 이동(ICharge.ChargeStep) 앞을 CharacterController 캡슐로 살펴, 닿을 파괴 가능한 물체(DestructibleLink)를
    /// ICharge.Breaker로 부순다. 부서지면 링크가 그 호출 안에서 콜라이더를 끄므로 같은 프레임의 이동이 막히지 않는다.
    /// 쓰러진 적은 여기서 다루지 않는다. 쓰러진 적의 몸은 UnitLink(DownedBodyColliders)가 늘 판정에서 빼 두므로 돌진도 그대로 지나간다.
    /// 어느 돌진기든 ICharge만 넘기면 쓸 수 있다(엠버는 EmberKitDriver).
    /// </summary>
    public sealed class ChargeSweep
    {
        // 이동 거리와 컨트롤러의 접촉 여유(skinWidth)에 더해 앞을 더 살핀다, m.
        // 상대의 접촉 여유만큼 먼저 막히므로 그보다 넉넉하게 둔다.
        private const float ExtraDistance = 0.25f;

        private static readonly RaycastHit[] Hits = new RaycastHit[32];

        /// <summary>
        /// 이동 전에 부른다. 앞을 살펴 닿을 파괴 가능한 물체를 부순 뒤, 부순 개수를 돌려준다.
        /// 돌진 이동이 없거나 컨트롤러가 없거나 꺼져 있으면 아무 일도 하지 않고 0.
        /// </summary>
        public int BeforeMove(ICharge charge, CharacterController controller)
        {
            if (charge == null || controller == null || !controller.enabled)
            {
                return 0;
            }

            var step = charge.ChargeStep.ToUnity();
            var length = step.magnitude;
            return length > 1e-6f ? SweepAhead(charge, controller, step, length) : 0;
        }

        private static int SweepAhead(ICharge charge, CharacterController controller, Vector3 step, float length)
        {
            GetCapsule(controller, out var top, out var bottom, out var radius);

            // 처음부터 겹쳐 있는 콜라이더도 거리 0으로 들어온다.
            var count = Physics.CapsuleCastNonAlloc(top, bottom, radius, step / length, Hits,
                length + controller.skinWidth + ExtraDistance, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            var broken = 0;
            for (var i = 0; i < count; i++)
            {
                var hitCollider = Hits[i].collider;
                Hits[i] = default;
                if (hitCollider == null || hitCollider == controller || !hitCollider.enabled)
                {
                    continue;
                }

                var destructible = hitCollider.GetComponentInParent<DestructibleLink>();
                if (destructible != null && destructible.Destructible != null
                    && charge.Breaker.TryBreak(destructible.Destructible))
                {
                    broken++;
                }
            }

            return broken;
        }

        // CharacterController의 캡슐(월드). 회전과 상관없이 늘 세로로 선다.
        private static void GetCapsule(CharacterController controller, out Vector3 top, out Vector3 bottom,
            out float radius)
        {
            var controllerTransform = controller.transform;
            var scale = controllerTransform.lossyScale;
            radius = controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            var height = Mathf.Max(controller.height * Mathf.Abs(scale.y), radius * 2f);
            var center = controllerTransform.TransformPoint(controller.center);
            var half = Vector3.up * (height * 0.5f - radius);
            top = center + half;
            bottom = center - half;
        }
    }
}
