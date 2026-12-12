using System;
using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 유닛을 띄워서 밀어낸다(#159). 편(Team)과 상관없이 누구든 부를 수 있다(돌진 끝 밀림, 나중의 넉백·방사형 밀어내기).
    /// 조절 값은 LaunchArc(수평 거리, 정점 높이, 걸리는 시간)이고 처음 속도와 중력은 거기서 계산한다.
    /// 평지에서 Duration 뒤 Distance만큼 가서 땅에 닿고, 그 사이 Height까지 뜬다.
    /// <para>
    /// 나눠 맡는다. 수평: 공용 Knockback이 Duration 동안 Distance를 나눠 민다(막힘 살핌·알림, 앞에서부터 밀기, 정리 모두 Knockback 그대로).
    /// 세로: 대상의 UnitMotorDriver.Launch가 위쪽 속도를 주고 Duration 동안 유닛의 중력 대신 포물선의 중력으로 떨어뜨린다.
    /// Duration이 지나도 공중이면(낭떠러지 등) 유닛의 원래 중력으로 계속 떨어져 착지한다.
    /// 그래서 벽·상자에 막히면 수평 이동만 멈추고 그 자리에 떨어진다.
    /// 세로 움직임은 수평 밀어내기의 첫 조각과 같은 프레임에 시작한다(Knockback의 시작 알림). 수평 이동이 없으면 바로 시작한다.
    /// </para>
    /// <para>
    /// 뜬 동안 행동 불가: 부른 순간 대상을 붙잡고(Unit.Hold, IsHeld) 착지하면 푼다. 붙잡힌 유닛은 두뇌가 움직이지도 공격하지도 않는다.
    /// 붙잡힘은 효과라서 쓰러지거나 빠지면 그 즉시 풀리고, 기절·끌려감(다른 Hold)과 따로 센다.
    /// 착지 말고도 대상의 움직임을 버릴 때(UnitMotorDriver.ResetMotion: 풀 반환, 다시 연결, 부활), 컨트롤러나 이동이 꺼질 때,
    /// 다시 띄울 때(새 띄움이 새로 붙잡는다), 세로 움직임을 시작하기 전에 수평 밀어내기가 버려질 때 풀린다.
    /// </para>
    /// <para>
    /// 뜨지 않는 포물선(높이나 시간이 0, LaunchArc.HasLift가 false)은 Knockback.Apply와 똑같은 수평 밀림이다(붙잡지 않는다).
    /// </para>
    /// </summary>
    public static class Launch
    {
        // 방사형에서 중심과 이보다 가까운 유닛은 방향을 정할 수 없어 제자리에서 위로만 띄운다, m.
        private const float RadialMinDistance = 1e-3f;

        /// <summary>
        /// 살아 있는 유닛을 direction 쪽(Y는 버린다, 길이는 상관없다)으로 arc만큼 띄워 민다. 띄우거나 밀기 시작했으면 true.
        /// blocked가 null이 아니면 날아가는 동안 벽·상자에 막히는지 살피고, 막히면 수평 이동을 멈추고 한 번 부른다(Knockback의 막힘 알림).
        /// 다음이면 아무 일도 하지 않고 false: 유닛이 없거나 살아 있지 않음, 연결된 오브젝트(UnitLink)가 없거나 꺼져 있음,
        /// 그 오브젝트의 UnitMotorDriver가 없거나 꺼져 있음, 수평으로 갈 거리(방향이 0이거나 숫자가 아니면 0)도 없고 뜨지도 않음,
        /// 수평으로 밀 수 없음(Knockback.Apply가 false).
        /// 방향이 0인데 뜨는 포물선이면 제자리에서 위로만 띄운다.
        /// </summary>
        public static bool Apply(Unit unit, Vector3 direction, LaunchArc arc, Action<Collider> blocked = null)
        {
            return Apply(unit, direction, arc, WithCollider(blocked), false, default);
        }

        /// <summary>
        /// Apply와 같되 수평 이동을 앞에서부터 밀기(Knockback.ApplyFrontFirst)로 넣는다. 같은 forward로 함께 띄운 줄 선 유닛들이
        /// 이동 순서와 상관없이 서로 막지 않고 같은 거리를 간다(돌진 끝 밀림).
        /// </summary>
        public static bool ApplyFrontFirst(Unit unit, Vector3 direction, LaunchArc arc, Vector3 forward,
            Action<Collider> blocked)
        {
            return Apply(unit, direction, arc, WithCollider(blocked), true, forward);
        }

        /// <summary>
        /// ApplyFrontFirst와 같되 막힘 알림이 캐스트의 hit(막은 콜라이더, 닿은 지점, 면 법선)을 받는다(#170: 벽에 부딪힌 자리 표시).
        /// </summary>
        public static bool ApplyFrontFirstWithHit(Unit unit, Vector3 direction, LaunchArc arc, Vector3 forward,
            Action<RaycastHit> blocked)
        {
            return Apply(unit, direction, arc, blocked, true, forward);
        }

        private static Action<RaycastHit> WithCollider(Action<Collider> blocked)
        {
            return blocked != null ? hit => blocked(hit.collider) : (Action<RaycastHit>)null;
        }

        /// <summary>
        /// 한 지점 기준 방사형: units 가운데 center에서 radius(m) 안에 있는 살아 있는 유닛을 중심에서 바깥쪽(수평)으로 띄운다.
        /// 세기는 중심에서 centerArc 그대로, 반경 끝에서 centerArc의 거리와 높이 × edgeScale로 거리에 따라 선형으로 줄어든다
        /// (LaunchArc.RadialScale, 시간은 그대로). 거리는 Unit.Position으로 3차원으로 재고, 미는 방향은 수평이다.
        /// 중심 바로 위아래의 유닛은 제자리에서 위로만 뜬다. 누구를 넣을지(편 등)는 부르는 쪽이 units로 정한다. 띄운 유닛 수를 돌려준다.
        /// </summary>
        public static int ApplyRadial(IEnumerable<Unit> units, Vector3 center, float radius, LaunchArc centerArc,
            float edgeScale = 0f)
        {
            if (units == null)
            {
                return 0;
            }

            var count = 0;
            foreach (var unit in units)
            {
                if (unit == null)
                {
                    continue;
                }

                var offset = unit.Position.ToUnity() - center;
                var scale = LaunchArc.RadialScale(offset.magnitude, radius, edgeScale);
                if (!(scale > 0f))
                {
                    continue;
                }

                offset.y = 0f;
                var direction = offset.sqrMagnitude > RadialMinDistance * RadialMinDistance ? offset : Vector3.zero;
                if (Apply(unit, direction, centerArc.Scaled(scale)))
                {
                    count++;
                }
            }

            return count;
        }

        private static bool Apply(Unit unit, Vector3 direction, LaunchArc arc, Action<RaycastHit> blocked, bool frontFirst,
            Vector3 forward)
        {
            if (unit == null || unit.IsRemoved || unit.State != UnitLifeState.Alive
                || !UnitLink.TryFind(unit, out var link) || !link.gameObject.activeInHierarchy
                || !link.TryGetComponent<UnitMotorDriver>(out var motor) || !motor.enabled)
            {
                return false;
            }

            direction.y = 0f;
            var sqr = direction.sqrMagnitude;
            var displacement = sqr > 1e-12f && !float.IsInfinity(sqr)
                ? direction * (arc.Distance / Mathf.Sqrt(sqr))
                : Vector3.zero;

            if (!arc.HasLift)
            {
                return displacement != Vector3.zero && Push(unit, displacement, arc.Duration, forward, blocked,
                    frontFirst, null);
            }

            // 새로 붙잡은 뒤에 띄운다. 이미 띄워져 있었으면 모터가 이전 띄움을 끝내며 이전 붙잡힘을 푼다.
            var hold = unit.Hold();
            if (displacement == Vector3.zero)
            {
                return Lift(motor, arc, hold);
            }

            // 세로 움직임은 수평 밀어내기의 첫 조각과 함께 시작한다. 그 전에 밀어내기가 버려지면 붙잡힘만 푼다.
            if (Push(unit, displacement, arc.Duration, forward, blocked, frontFirst, begun =>
                {
                    if (begun)
                    {
                        Lift(motor, arc, hold);
                    }
                    else
                    {
                        hold.End();
                    }
                }))
            {
                return true;
            }

            hold.End();
            return false;
        }

        private static bool Push(Unit unit, Vector3 displacement, float duration, Vector3 forward,
            Action<RaycastHit> blocked, bool frontFirst, Action<bool> begin)
        {
            return frontFirst
                ? Knockback.ApplyFrontFirstWithHit(unit, displacement, duration, forward, blocked, begin)
                : Knockback.ApplyWithHit(unit, displacement, duration, blocked, begin);
        }

        // 모터를 띄운다. 띄우지 못하면(그사이 모터나 컨트롤러가 꺼짐) 붙잡힘을 푼다.
        private static bool Lift(UnitMotorDriver motor, LaunchArc arc, UnitEffect hold)
        {
            if (motor != null && motor.enabled && hold.IsActive
                && motor.Launch(arc.UpSpeed, arc.Gravity, arc.Duration, hold.End))
            {
                return true;
            }

            hold.End();
            return false;
        }
    }
}
