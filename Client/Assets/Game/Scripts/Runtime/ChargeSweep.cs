using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 돌진 공통 처리(Unity 쪽). 돌진기 드라이버 하나가 하나씩 가지고, 매 프레임 이동(AddDisplacement, CharacterController.Move) 전에 BeforeMove를 부른다.
    /// 이번 프레임의 돌진 이동(ICharge.ChargeStep) 앞을 CharacterController 캡슐로 살펴 두 가지를 한다.
    /// <list type="bullet">
    /// <item>파괴 가능한 물체(DestructibleLink): ICharge.Breaker로 부순다. 부서지면 링크가 그 호출 안에서 콜라이더를 끈다.</item>
    /// <item>쓰러진 적(UnitLink, Downed): 부수지도 밀지도 않고, 닿을 콜라이더를 잠시 끈다. 콜라이더가 CharacterController이면
    /// 같은 오브젝트의 UnitMotorDriver도 함께 끈다(꺼진 컨트롤러로 Move하지 않게). 쓰러진 적은 어차피 움직이지 않고 피해도 받지 않는다.</item>
    /// </list>
    /// 그래서 같은 프레임의 이동이 막히지 않는다. 끈 것은 돌진 이동이 없거나 그 유닛이 더는 쓰러진 상태가 아니게 된 뒤,
    /// 돌진한 캡슐과 겹치지 않게 됐을 때 다시 켠다(겹친 채 돌진이 끝나면 걸어서 빠져나올 때까지 그대로 둔다. 튕겨 나가거나 끼지 않는다).
    /// Physics.IgnoreCollision을 쓰지 않는 이유: CharacterController는 주변 콜라이더를 캐시해 두어, 이동 중에 건 무시 설정이 바로 듣지 않는다.
    /// 어느 돌진기든 ICharge만 넘기면 쓸 수 있다(엠버는 EmberKitDriver).
    /// </summary>
    public sealed class ChargeSweep
    {
        private struct PassedBody
        {
            public CharacterController Controller;
            public Collider Collider;
            public UnitMotorDriver Motor;
            public UnitLink Link;

            // 끌 때의 월드 경계와 그때의 오브젝트 위치. 꺼진 콜라이더는 경계를 주지 않아 저장해 두고, 오브젝트가 옮겨지면 그만큼 민다.
            public Bounds Bounds;
            public Vector3 Position;
        }

        // 이동 거리와 컨트롤러의 접촉 여유(skinWidth)에 더해 앞을 더 살핀다, m.
        // 상대의 접촉 여유(CharacterController인 적은 그 skinWidth)만큼 먼저 막히므로 그보다 넉넉하게 둔다.
        private const float ExtraDistance = 0.25f;

        private static readonly RaycastHit[] Hits = new RaycastHit[32];

        private readonly List<PassedBody> passed = new List<PassedBody>();

        /// <summary>지금 꺼 둔 쓰러진 적 콜라이더 수. 테스트용.</summary>
        internal int PassedCount => passed.Count;

        /// <summary>
        /// 이동 전에 부른다. 앞을 살펴 닿을 파괴 가능한 물체를 부수고 쓰러진 적의 콜라이더를 끈 뒤, 부순 개수를 돌려준다.
        /// 돌진 이동이 없으면 살피지 않고, 꺼 둔 것 가운데 되돌릴 수 있는 것만 다시 켠다. 컨트롤러가 없거나 꺼져 있으면 아무 일도 하지 않고 0.
        /// </summary>
        public int BeforeMove(ICharge charge, CharacterController controller)
        {
            if (charge == null || controller == null || !controller.enabled)
            {
                return 0;
            }

            var step = charge.ChargeStep.ToUnity();
            var length = step.magnitude;
            var moving = length > 1e-6f;
            var broken = moving ? SweepAhead(charge, controller, step, length) : 0;
            RestoreFinished(controller, moving);
            return broken;
        }

        /// <summary>꺼 둔 쓰러진 적 콜라이더를 겹침과 상관없이 모두 다시 켠다. 드라이버가 연결을 풀 때 부른다.</summary>
        public void RestoreAll()
        {
            foreach (var body in passed)
            {
                Restore(body);
            }

            passed.Clear();
        }

        private int SweepAhead(ICharge charge, CharacterController controller, Vector3 step, float length)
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
                if (destructible != null)
                {
                    if (destructible.Destructible != null && charge.Breaker.TryBreak(destructible.Destructible))
                    {
                        broken++;
                    }

                    continue;
                }

                var unitLink = hitCollider.GetComponentInParent<UnitLink>();
                if (IsDowned(unitLink))
                {
                    PassThrough(controller, hitCollider, unitLink);
                }
            }

            return broken;
        }

        private void PassThrough(CharacterController controller, Collider body, UnitLink link)
        {
            var motor = body is CharacterController ? body.GetComponent<UnitMotorDriver>() : null;
            passed.Add(new PassedBody
            {
                Controller = controller,
                Collider = body,
                Motor = motor != null && motor.enabled ? motor : null,
                Link = link,
                Bounds = body.bounds,
                Position = body.transform.position,
            });

            body.enabled = false;
            if (motor != null)
            {
                motor.enabled = false;
            }
        }

        private void RestoreFinished(CharacterController controller, bool moving)
        {
            for (var i = passed.Count - 1; i >= 0; i--)
            {
                var body = passed[i];
                if (body.Collider == null)
                {
                    passed.RemoveAt(i);
                    continue;
                }

                // 돌진 중이고 아직 쓰러져 있으면 계속 지나간다. 되살아난 적은 살아 있는 적으로 다룬다(코어가 민다).
                if (moving && IsDowned(body.Link))
                {
                    continue;
                }

                if (body.Controller == controller && IsOverlapping(controller, body))
                {
                    continue;
                }

                Restore(body);
                passed.RemoveAt(i);
            }
        }

        private static void Restore(PassedBody body)
        {
            if (body.Collider != null)
            {
                body.Collider.enabled = true;
            }

            if (body.Motor != null)
            {
                body.Motor.enabled = true;
            }
        }

        private static bool IsDowned(UnitLink link)
        {
            var unit = link != null ? link.Unit : null;
            return unit != null && !unit.IsRemoved && unit.State == UnitLifeState.Downed;
        }

        // 돌진한 캡슐의 경계와 꺼 둔 콜라이더의 (옮겨진 만큼 민) 경계가 겹치는지. 경계 상자라 조금 넉넉하게 겹친다고 본다.
        private static bool IsOverlapping(CharacterController controller, PassedBody body)
        {
            GetCapsule(controller, out var top, out var bottom, out var radius);
            var own = new Bounds((top + bottom) * 0.5f,
                new Vector3(radius * 2f, (top - bottom).magnitude + radius * 2f, radius * 2f));
            var other = body.Bounds;
            other.center += body.Collider.transform.position - body.Position;
            return own.Intersects(other);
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
