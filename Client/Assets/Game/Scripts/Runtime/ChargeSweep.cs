using System;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 돌진 공통 처리(Unity 쪽). 돌진기 드라이버 하나가 하나씩 가지고, 매 프레임 이동(AddDisplacement, CharacterController.Move) 전에 BeforeMove를 부른다.
    /// 이번 프레임의 돌진 이동(ICharge.ChargeStep) 앞을 CharacterController 캡슐로 살펴 가까운 것부터 본다.
    /// <list type="bullet">
    /// <item>파괴 가능한 물체(DestructibleLink): ICharge.Breaker로 부순다. 링크가 그 호출 안에서 콜라이더를 끄므로 이어지는 이동이 막히지 않는다.
    /// 부순 뒤 돌진이 어떻게 되는지는 돌진기가 정한다. 그 자리에서 끝나는 돌진기는 ChargeStep이 그 물체에 닿기까지의 거리
    /// (처음부터 겹쳐 있으면 0)로 줄어들고, 엠버는 닿은 자리에서 잠깐 멈췄다가 이어 간다(EmberKit.Breaker, #127).</item>
    /// <item>벽: 유닛이 아니고 부술 수 없는 콜라이더의 면을 ICharge.TryStopAtWall에 넘긴다. 정면으로 막혔으면 돌진이 끝난다.
    /// 이번 이동은 그대로 두고, 벽 앞에서 막히는 것은 CharacterController의 충돌이 한다.
    /// 바닥·걸어 오를 수 있는 경사(법선이 위를 향함), 처음부터 겹쳐 있던 콜라이더(밟고 선 바닥 등), 올라설 수 있는 턱은 벽으로 보지 않는다.
    /// 턱인지는 엠버가 선 높이가 아니라 닿은 자리에서 정한다(IsClimbableStep): 닿은 면 바로 안쪽의 윗면이 걸을 수 있는 면이고,
    /// 그 면 바로 앞(엠버 쪽)의 바닥보다 stepOffset 이하로 높으면 턱이다. 그래서 몇 칸 앞의 계단도 턱으로 보고,
    /// 올라설 수 없는 가파른 경사(윗면이 걸을 수 없는 면)는 벽으로 본다. 닿은 점이 앞 칸에 가려진 자리면(바닥부터 쌓은 계단) 앞 칸 윗면 높이에서 본다(#216).
    /// 비스듬히 스치는 벽은 ICharge 쪽 규칙(ChargeWallRule)이 뺀다.</item>
    /// <item>유닛(UnitLink): 살아 있는 적·아군·보스는 돌진을 멈추지 않으므로 건너뛴다. 쓰러진 적·플레이어의 몸은 UnitLink(DownedBodyColliders)가
    /// 늘 판정에서 빼 두므로 여기 걸리지 않는다.</item>
    /// </list>
    /// 돌진이 멈출 자리(가장 가까운 부순 물체나 정면 벽)가 정해지면, 그 자리에서 접촉 여유 안에 있는 물체까지만 부수고 그 뒤는 보지 않는다.
    /// 그래서 한 프레임에 나란히 닿은 상자는 모두 부서지고, 벽 너머나 멈춘 자리보다 먼 상자는 부서지지 않는다.
    /// 부순 뒤에도 돌진이 이어지는 돌진기는 이번 프레임에 실제로 가는 거리(부순 뒤의 ChargeStep)가 그 자리다. 줄지 않았으면 끝까지 살핀다.
    /// 어느 돌진기든 ICharge만 넘기면 쓸 수 있다(엠버는 EmberKitDriver).
    /// </summary>
    public sealed class ChargeSweep
    {
        // 이동 거리와 컨트롤러의 접촉 여유(skinWidth)에 더해 앞을 더 살핀다, m.
        // 상대 콜라이더의 접촉 여유(contactOffset, 기본 0.01)만큼 먼저 막히므로 그보다 조금 넉넉하게 둔다.
        // 상자에 닿으면 멈추므로 크게 두지 않는다(멀리서 미리 부수고 그 앞에서 멈추지 않게).
        private const float ExtraDistance = 0.05f;

        // 턱인지 볼 때 닿은 면에서 안쪽·바깥쪽으로 떨어져 내려다보는 거리, m.
        private const float StepProbe = 0.05f;

        // 닿은 면 안쪽으로 들어가 윗면을 내려다보는 거리, m. 얇은 턱(연석 등)도 넘어가지 않게 아주 작게 둔다.
        private const float StepProbeInside = 0.005f;

        private static readonly RaycastHit[] Hits = new RaycastHit[32];
        private static readonly RaycastHit[] DownHits = new RaycastHit[8];

        /// <summary>
        /// 이동 전에 부른다. 앞을 살펴 닿을 파괴 가능한 물체를 부수고(돌진기에 따라 돌진이 끝나거나 잠깐 멈춘다) 정면 벽이면 돌진을 끝낸 뒤,
        /// 부순 개수를 돌려준다. 돌진 이동이 없거나 컨트롤러가 없거나 꺼져 있으면 아무 일도 하지 않고 0.
        /// </summary>
        public int BeforeMove(ICharge charge, CharacterController controller)
        {
            return BeforeMove(charge, controller, out _);
        }

        /// <summary>
        /// BeforeMove와 같고, 이번 살핌에서 정면 벽에 막혀 돌진이 끝났으면(ICharge.TryStopAtWall이 true) 그 벽에 닿은 캐스트의 hit을
        /// wallStop에 준다(point·normal이 닿은 지점과 면 법선, #170: 벽에 부딪힌 자리 표시). 아니면 null.
        /// </summary>
        /// <param name="hitCrate">
        /// 상자를 직접 부수지 않는 PC(#195)가 넘긴다. (상자, 이번 프레임에 닿기까지의 거리)로 부르고, 새로 닿은 상자로 처리했으면 true를 돌려준다.
        /// null이면 ICharge.Breaker로 부순다.
        /// </param>
        public int BeforeMove(ICharge charge, CharacterController controller, out RaycastHit? wallStop,
            Func<DestructibleLink, float, bool> hitCrate = null)
        {
            wallStop = null;
            if (charge == null || controller == null || !controller.enabled)
            {
                return 0;
            }

            var step = charge.ChargeStep.ToUnity();
            var length = step.magnitude;
            return length > 1e-6f ? SweepAhead(charge, controller, step, length, hitCrate, ref wallStop) : 0;
        }

        private static int SweepAhead(ICharge charge, CharacterController controller, Vector3 step, float length,
            Func<DestructibleLink, float, bool> hitCrate, ref RaycastHit? wallStop)
        {
            GetCapsule(controller, out var top, out var bottom, out var radius);
            var contact = controller.skinWidth + ExtraDistance;
            var stepOffset = controller.stepOffset * Mathf.Abs(controller.transform.lossyScale.y);

            // 처음부터 겹쳐 있는 콜라이더도 거리 0으로 들어온다.
            var count = Physics.CapsuleCastNonAlloc(top, bottom, radius, step / length, Hits, length + contact,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            SortByDistance(count);

            var broken = 0;
            var stopDistance = float.PositiveInfinity;
            for (var i = 0; i < count; i++)
            {
                var hit = Hits[i];
                Hits[i] = default;
                var hitCollider = hit.collider;
                if (hitCollider == null || hitCollider == controller || !hitCollider.enabled
                    || hit.distance > stopDistance + contact)
                {
                    continue;
                }

                var destructible = hitCollider.GetComponentInParent<DestructibleLink>();
                if (destructible != null)
                {
                    if (hitCrate != null
                            ? hitCrate(destructible, hit.distance)
                            : destructible.Destructible != null && charge.Breaker.TryBreak(destructible.Destructible, hit.distance))
                    {
                        broken++;

                        // 부수고도 이어 가는 돌진기는 이번 프레임에 실제로 가는 거리(부순 뒤의 ChargeStep)까지 살핀다.
                        // 지속이 끝나는 프레임에는 IsCharging이 이미 false라, 이어 가는지는 ChargeStep이 줄었는지로 본다
                        // (그 자리에서 멈추는 돌진기는 ChargeStep이 닿은 거리 이하로 줄어 있다).
                        var reach = Mathf.Max(hit.distance, charge.ChargeStep.ToUnity().magnitude);
                        stopDistance = Mathf.Min(stopDistance, reach);
                    }

                    continue;
                }

                // 처음부터 겹친 콜라이더는 법선이 이동 반대 방향, 점이 0으로 들어와 면을 알 수 없다.
                var overlapping = hit.distance <= 0f && hit.point == Vector3.zero;
                if (overlapping || Mathf.Abs(hit.normal.normalized.y) >= ChargeWallRule.WallNormalMaxY
                    || hitCollider.GetComponentInParent<UnitLink>() != null
                    || IsClimbableStep(hit, controller, stepOffset))
                {
                    continue;
                }

                if (charge.TryStopAtWall(hit.normal.ToNumerics()))
                {
                    stopDistance = Mathf.Min(stopDistance, hit.distance);
                    wallStop ??= hit;
                }
            }

            return broken;
        }

        // 닿은 자리가 올라설 수 있는 턱인지. 닿은 면 바로 안쪽을 위에서 내려다봐 윗면(걸을 수 있는 면)을 찾고,
        // 면 바로 바깥쪽(엠버 쪽)을 내려다봐 그 앞 바닥을 찾아, 높이 차가 stepOffset 이하면 턱이다.
        // 윗면이 닿은 점에서 stepOffset 위까지 없거나(높은 벽: 시작점이 벽 안이라 맞지 않는다) 걸을 수 없는 면(가파른 경사)이면,
        // 또는 앞 바닥이 윗면보다 stepOffset 넘게 낮으면 턱이 아니다.
        // 닿은 점 바로 앞(엠버 쪽)이 다른 콜라이더에 덮여 있으면(바닥부터 쌓은 계단에서 앞 칸에 가려진 뒤 칸 앞면, #216)
        // 그 면은 앞 콜라이더의 윗면부터 드러나므로, 닿은 점 대신 그 높이에서 같은 검사를 한다. 드러난 부분이 높은 벽이면 여전히 벽이다.
        // 끌고 가는 적의 막힘 판정(Knockback.TryFindBlocker, stepAtContact)도 같은 기준으로 쓴다.
        internal static bool IsClimbableStep(RaycastHit hit, CharacterController controller, float stepOffset)
        {
            var flat = new Vector3(hit.normal.x, 0f, hit.normal.z);
            if (flat.sqrMagnitude < 1e-6f)
            {
                return false;
            }

            flat.Normalize();
            var outside = hit.point + flat * StepProbe;
            var faceY = hit.point.y;
            if (CastDown(new Vector3(outside.x, faceY + stepOffset + StepProbe, outside.z), stepOffset + StepProbe,
                    controller, out var cover) && cover.point.y > faceY)
            {
                faceY = cover.point.y;
            }

            var inside = hit.point - flat * StepProbeInside;
            if (!CastDown(new Vector3(inside.x, faceY + stepOffset + StepProbe, inside.z),
                    stepOffset + StepProbe * 2f, controller, out var top)
                || top.normal.y < ChargeWallRule.WallNormalMaxY)
            {
                return false;
            }

            return CastDown(new Vector3(outside.x, top.point.y + StepProbe, outside.z), stepOffset + StepProbe,
                       controller, out var ground)
                   && ground.normal.y >= ChargeWallRule.WallNormalMaxY
                   && top.point.y - ground.point.y <= stepOffset;
        }

        // 아래로 쏴 가장 가까운 면을 찾는다. 엠버 자신, 꺼진 콜라이더, 유닛의 몸은 뺀다. 시작점을 품은 콜라이더는 맞지 않는다.
        private static bool CastDown(Vector3 origin, float length, CharacterController controller, out RaycastHit nearest)
        {
            nearest = default;
            var found = false;
            var count = Physics.RaycastNonAlloc(origin, Vector3.down, DownHits, length, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var hit = DownHits[i];
                DownHits[i] = default;
                if (hit.collider == null || hit.collider == controller || !hit.collider.enabled
                    || (found && hit.distance >= nearest.distance)
                    || hit.collider.GetComponentInParent<UnitLink>() != null)
                {
                    continue;
                }

                nearest = hit;
                found = true;
            }

            return found;
        }

        // 가까운 것부터 보도록 거리순으로 늘어놓는다. 많아야 Hits 길이라 삽입 정렬로 충분하다.
        private static void SortByDistance(int count)
        {
            for (var i = 1; i < count; i++)
            {
                var hit = Hits[i];
                var j = i - 1;
                while (j >= 0 && Hits[j].distance > hit.distance)
                {
                    Hits[j + 1] = Hits[j];
                    j--;
                }

                Hits[j + 1] = hit;
            }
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
