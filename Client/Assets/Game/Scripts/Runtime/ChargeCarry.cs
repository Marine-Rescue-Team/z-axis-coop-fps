using System;
using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 뿔 들이받기가 끌고 가는 적을 옮긴다(#127, Unity 쪽). EmberKitDriver가 하나 가지고, 매 프레임 kit.Tick 뒤
    /// 엠버의 앞 살핌(ChargeSweep)과 엠버의 이동보다 먼저 Move를 부른다. 규칙(누가 끌려가는지, 자리, 막히면 어떻게 되는지)은
    /// EmberKit과 ChargeCarryRule에 있다.
    /// <list type="bullet">
    /// <item>자리: 끌고 가는 적마다 엠버 기준의 지금 자리(오브젝트 위치)에서 kit.GetCarryLayout의 자리로 ChargeCarryRule.Smooth만큼 다가가고
    /// (KeepClear로 엠버 몸과 겹치지 않게), 그 자리를 이번 프레임에 엠버가 갈 곳(엠버 위치 + kit.ChargeStep) 기준으로 놓는다.
    /// 그래서 적은 엠버의 돌진만큼 함께 가고, 자리 보정은 부드럽게 더해진다.</item>
    /// <item>순서: 엠버와 적의 이동 드라이버가 같은 실행 순서(0)라 누가 먼저 움직일지 정해지지 않는다. 그래서 적은 여기서
    /// UnitMotorDriver.MoveNow로 바로 옮긴다(엠버보다 먼저, 앞에 있는 적부터). 적 자신의 이동(중력, 낙하)은 그 뒤 적의 드라이버가 한다.</item>
    /// <item>이어 닿기: 옮기기 전에 각 적의 캡슐로 이번 이동 방향을 살펴, 몸이 닿을 살아 있는 유닛을 kit.TryCarry에 넘긴다
    /// (닿을 수 있는 적이면 끌고 가는 목록에 들어간다). 들어온 적이 있으면 자리를 다시 정해 그 적도 이번 프레임에 함께 옮긴다.</item>
    /// <item>막힘: Knockback과 같은 기준(Knockback.TryFindBlocker: 유닛이 아닌 가파른 면, stepOffset 위)에 더해, 닿은 자리에서 턱인지도
    /// 본다(stepAtContact, ChargeSweep.IsClimbableStep과 같음: 계단은 넘어간다). 벽에 막히면 이번 이동은 하고(벽 앞에서 멈추는 것은
    /// 컨트롤러의 충돌이 한다), 옮긴 자리를 Unit.Position에 맞춘 뒤 kit.TryCarryBlocked에 null을 넘긴다.
    /// 엠버의 길에 있는지는 kit이 그 실제 옆 위치로 본다.
    /// 상자(DestructibleLink)에 막히면 옮기기 전에 kit.TryCarryBlocked에 그 상자를 넘겨 먼저 부순 뒤 옮긴다(#127: 상자는 부서지고
    /// 적은 계속 끌려간다. 링크가 그 호출 안에서 콜라이더를 끄므로 이번 이동이 막히지 않는다).</item>
    /// </list>
    /// 벽에 부딪힌 자리 알림(#170): Step에 wallHit을 넘기면, 벽에 막힌 적마다 그 적의 캐스트 hit(닿은 지점, 면 법선)으로 한 번 부른다.
    /// 상자에 막힌 것은 알리지 않는다. 엠버의 길이 막혀 함께 놓인 적(옮기지 않는다)은 이번 이동으로 그 적도 벽에 닿았을 때만 알린다
    /// (줄 뒤에 서서 벽에 닿지 않은 적은 알리지 않는다). 벽에 막힌 적은 놓여 더 끌려가지 않으므로 한 번의 돌진에 적마다 많아야 한 번이다.
    /// 끌고 가는 적의 오브젝트(UnitLink)나 UnitMotorDriver·CharacterController가 없거나 꺼져 있으면 그 적은 옮기지 않는다.
    /// 프레임 사이에 남기는 상태는 없다.
    /// </summary>
    internal sealed class ChargeCarry
    {
        // 이어 닿기를 살피는 거리에 컨트롤러의 접촉 여유(skinWidth)에 더해 앞을 더 본다, m. Knockback·ChargeSweep과 같은 값이다.
        private const float ContactExtra = 0.05f;

        // 한 프레임에 이어 닿기로 목록을 다시 정하는 최대 횟수. 한 번에 한 겹씩 늘어나므로 뭉친 무리도 몇 번이면 끝난다.
        private const int MaxChainPasses = 4;

        private struct Move
        {
            public Unit Unit;
            public UnitLink Link;
            public UnitMotorDriver Motor;
            public CharacterController Controller;
            public Vector3 Displacement;

            // 옮기는 동안 엠버와의 충돌을 여기서 껐는지.
            public bool IgnoresEmber;

            // 정한 자리의 앞 위치. 앞에 있는 적부터 옮긴다.
            public float Forward;
        }

        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        private readonly List<System.Numerics.Vector2> layout = new List<System.Numerics.Vector2>();
        private readonly List<Move> moves = new List<Move>();

        /// <summary>이번 프레임의 끌고 가기. 끌고 가는 적이 없거나 엠버의 컨트롤러가 없거나 꺼져 있으면 아무 일도 하지 않는다.</summary>
        /// <param name="movedFrom">
        /// 엠버를 다른 PC가 옮길 때(#195)만: 지난번에 끌고 가기를 했을 때의 엠버 자리. 엠버는 이미 받은 위치에 있으므로, 적은 그 자리에서
        /// 지금 자리까지 함께 간다. 받은 위치는 한 번에 여러 걸음을 건너뛰어 엠버가 적보다 앞에 가 있을 수 있어, 그동안 적이 엠버 몸에 막히지 않는다.
        /// </param>
        /// <param name="passCrate">
        /// 상자를 직접 부수지 않는 PC의 미리 보기(ChargeCarryPreview)만: 적이 상자에 막히면 부수는 대신 부른다. 지나갈 수 있게 해 둬야 한다.
        /// </param>
        public void Step(EmberKit kit, CharacterController ember, float deltaTime,
            Action<Unit, CharacterController, RaycastHit> wallHit = null, Vector3? movedFrom = null,
            Action<CharacterController, DestructibleLink> passCrate = null)
        {
            if (kit == null || ember == null || !ember.enabled || kit.Carried.Count == 0)
            {
                return;
            }

            Plan(kit, ember, deltaTime, movedFrom);
            for (var pass = 0; pass < MaxChainPasses && AddTouched(kit); pass++)
            {
                Plan(kit, ember, deltaTime, movedFrom);
            }

            moves.Sort((a, b) => b.Forward.CompareTo(a.Forward));
            if (movedFrom.HasValue)
            {
                IgnoreEmber(ember, true);
            }

            var wallBlocked = false;
            foreach (var move in moves)
            {
                // 앞서 엠버의 길이 막혀 함께 놓인 적은 옮기지 않는다(그 자리에 남는다).
                if (!Contains(kit.Carried, move.Unit))
                {
                    // 그 적도 이번 이동으로 벽에 닿았을 자리면 부딪힌 자리를 알린다(#170).
                    if (wallBlocked && wallHit != null && move.Unit.State == UnitLifeState.Alive && !move.Unit.IsRemoved
                        && Knockback.TryFindBlocker(move.Controller, move.Displacement, out var besideHit, true)
                        && besideHit.collider.GetComponentInParent<DestructibleLink>() == null)
                    {
                        wallHit(move.Unit, move.Controller, besideHit);
                    }

                    continue;
                }

                var blocked = Knockback.TryFindBlocker(move.Controller, move.Displacement, out var blocker, true);
                var destructible = blocked ? blocker.collider.GetComponentInParent<DestructibleLink>() : null;
                if (destructible != null && (passCrate != null || destructible.Destructible != null))
                {
                    // 상자: 먼저 부수고 지나간다. 추가 피해로 쓰러졌으면 끌고 가는 목록에서 빠져 옮기지 않는다.
                    if (passCrate != null)
                    {
                        passCrate(move.Controller, destructible);
                    }
                    else
                    {
                        kit.TryCarryBlocked(move.Unit, destructible.Destructible);
                    }

                    if (Contains(kit.Carried, move.Unit))
                    {
                        move.Motor.MoveNow(move.Displacement);
                    }

                    continue;
                }

                move.Motor.MoveNow(move.Displacement);
                if (blocked)
                {
                    move.Link.SyncPosition();
                    if (kit.TryCarryBlocked(move.Unit, null))
                    {
                        wallBlocked = true;
                        wallHit?.Invoke(move.Unit, move.Controller, blocker);
                    }
                }
            }

            if (movedFrom.HasValue)
            {
                IgnoreEmber(ember, false);
            }

            moves.Clear();
        }

        // CharacterController.detectCollisions는 같은 프레임의 이동에 바로 듣지 않아 쓰지 않는다.
        // 바깥에서 이미 꺼 둔 충돌(ReplicaCharge)은 건드리지 않는다.
        private void IgnoreEmber(CharacterController ember, bool ignore)
        {
            for (var i = 0; i < moves.Count; i++)
            {
                var move = moves[i];
                if (move.Controller == null || (ignore ? Physics.GetIgnoreCollision(ember, move.Controller) : !move.IgnoresEmber))
                {
                    continue;
                }

                Physics.IgnoreCollision(ember, move.Controller, ignore);
                move.IgnoresEmber = ignore;
                moves[i] = move;
            }
        }

        /// <summary>
        /// 다른 PC가 옮기는 엠버가 상자에 닿았다는 보고를 받았을 때(#195): 상자를 부수기 전에, 엠버가 닿은 자리까지 displacement만큼 함께 갔다면
        /// 끌고 가는 적이 먼저 그 상자에 막혔을지 본다. 그러면 혼자 하는 판처럼 그 적(가장 앞의 것)이 부순 것으로 kit에 알린다. 옮기지는 않는다.
        /// </summary>
        public void BreakByCarried(EmberKit kit, Vector3 displacement, DestructibleLink crate)
        {
            displacement.y = 0f;
            var forward = kit.ChargeDirection;
            Unit first = null;
            foreach (var unit in kit.Carried)
            {
                if (UnitLink.TryFind(unit, out var link) && link.TryGetComponent<CharacterController>(out var controller)
                    && controller.enabled && Knockback.TryFindBlocker(controller, displacement, out var blocker, true)
                    && blocker.collider.GetComponentInParent<DestructibleLink>() == crate
                    && (first == null || System.Numerics.Vector3.Dot(unit.Position - first.Position, forward) > 0f))
                {
                    first = unit;
                }
            }

            if (first != null)
            {
                kit.TryCarryBlocked(first, crate.Destructible);
            }
        }

        /// <summary>
        /// 자리를 정할 때 쓰는 컨트롤러 몸의 수평 반지름(월드), m. 없으면 0.
        /// 컨트롤러끼리는 반지름 합에 접촉 여유(skinWidth)만큼 더 떨어져 막히므로, 반지름에 접촉 여유의 절반을 더한다.
        /// 그래서 두 몸의 반지름 합이 실제로 막히는 거리가 되고, 엠버의 길(ChargeCarryRule.IsInPath)도 실제로 몸이 닿는 폭이 된다.
        /// </summary>
        internal static float Radius(CharacterController body)
        {
            if (body == null)
            {
                return 0f;
            }

            var scale = body.transform.lossyScale;
            return (body.radius + body.skinWidth * 0.5f) * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        }

        /// <summary>유닛에 이어진 오브젝트의 몸 반지름(Radius). 이어진 것이 없으면 0.</summary>
        internal static float RadiusOf(Unit unit)
        {
            return UnitLink.TryFind(unit, out var link) ? Radius(link.GetComponent<CharacterController>()) : 0f;
        }

        // 끌고 가는 적마다 이번 프레임에 옮길 만큼을 정한다.
        private void Plan(EmberKit kit, CharacterController ember, float deltaTime, Vector3? movedFrom)
        {
            moves.Clear();
            kit.GetCarryLayout(layout);
            var forward = kit.ChargeDirection.ToUnity();
            var right = new Vector3(forward.z, 0f, -forward.x);
            var emberEnd = ember.transform.position + kit.ChargeStep.ToUnity();
            var emberPosition = movedFrom ?? ember.transform.position;
            var emberRadius = Radius(ember);
            var carried = kit.Carried;
            for (var i = 0; i < carried.Count; i++)
            {
                var unit = carried[i];
                if (!UnitLink.TryFind(unit, out var link) || !link.isActiveAndEnabled
                    || !link.TryGetComponent<UnitMotorDriver>(out var motor) || !motor.enabled
                    || !motor.TryGetComponent<CharacterController>(out var controller) || !controller.enabled)
                {
                    continue;
                }

                var position = motor.transform.position;
                var offset = position - emberPosition;
                var current = new System.Numerics.Vector2(Vector3.Dot(offset, right), Vector3.Dot(offset, forward));
                var next = ChargeCarryRule.KeepClear(
                    ChargeCarryRule.Smooth(current, layout[i], deltaTime, kit.Definition.CarrySmoothTime),
                    emberRadius + Radius(controller));
                var displacement = emberEnd + right * next.X + forward * next.Y - position;
                displacement.y = 0f;
                moves.Add(new Move
                {
                    Unit = unit, Link = link, Motor = motor, Controller = controller, Displacement = displacement,
                    Forward = layout[i].Y
                });
            }

            layout.Clear();
        }

        // 이번 이동에서 몸이 닿을 유닛을 kit.TryCarry에 넘긴다. 새로 끌고 가게 된 적이 있으면 true.
        private bool AddTouched(EmberKit kit)
        {
            if (!kit.IsCharging)
            {
                return false;
            }

            var added = false;
            foreach (var move in moves)
            {
                var length = move.Displacement.magnitude;
                if (!(length > 1e-6f))
                {
                    continue;
                }

                var controller = move.Controller;
                var controllerTransform = controller.transform;
                var radius = Radius(controller);
                var height = Mathf.Max(controller.height * Mathf.Abs(controllerTransform.lossyScale.y), radius * 2f);
                var center = controllerTransform.TransformPoint(controller.center);
                var half = Vector3.up * (height * 0.5f - radius);

                // 처음부터 맞닿아 있는 유닛도 거리 0으로 들어온다(닿은 것으로 본다).
                var count = Physics.CapsuleCastNonAlloc(center + half, center - half, radius, move.Displacement / length,
                    Hits, length + controller.skinWidth + ContactExtra, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore);
                for (var i = 0; i < count; i++)
                {
                    var hitCollider = Hits[i].collider;
                    Hits[i] = default;
                    if (hitCollider == null || hitCollider == controller || !hitCollider.enabled)
                    {
                        continue;
                    }

                    var link = hitCollider.GetComponentInParent<UnitLink>();
                    if (link != null && link.Unit != null && !ReferenceEquals(link.Unit, move.Unit)
                        && kit.TryCarry(link.Unit))
                    {
                        added = true;
                    }
                }
            }

            return added;
        }

        private static bool Contains(IReadOnlyList<Unit> units, Unit unit)
        {
            for (var i = 0; i < units.Count; i++)
            {
                if (ReferenceEquals(units[i], unit))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
