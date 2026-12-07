using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 유닛을 정한 시간 동안 정한 수평 변위만큼 밀어낸다. 편(Team)과 상관없이 누구든 부를 수 있다(폭발 넉백, 돌진 밀어내기 등).
    /// 밀 유닛에 연결된 오브젝트(UnitLink)에 이 컴포넌트를 붙이고, 같은 오브젝트의 UnitMotorDriver에 매 스텝 나눠 넣는다.
    /// <para>
    /// 시간: Update(Time.deltaTime)로 흐른다. 실행 순서는 -5로, EmberKitDriver(-10)보다 늦고 UnitMotorDriver(0)보다 먼저 돈다.
    /// 대상에 이 컴포넌트가 이미 붙어 있으면, -5보다 먼저 도는 호출자가 Apply한 밀어내기는 같은 프레임의 Step에서 첫 조각이 들어간다.
    /// 이번 Apply에서 새로 붙었으면 Unity가 그 프레임에 새 컴포넌트의 Update를 부른다는 것을 보장하지 않아 첫 조각이 다음 프레임일 수 있다.
    /// 지속 시간이 0이면 다음 Step에 한 번에 넘긴다.
    /// </para>
    /// <para>
    /// 정리: 유닛이 쓰러지거나(Downed) 되살아나거나(Revived) 제거되거나(Removed), 오브젝트의 연결이 풀리면(UnitLink.Unbound)
    /// 그 즉시 남은 밀어내기와 구독을 버린다. 이 컴포넌트가 꺼지거나 파괴될 때, Step에서 모터가 꺼져 있거나 유닛이 바뀌었을 때도 같다.
    /// 이동 드라이버가 아직 소비하지 않은 한 스텝분은 남을 수 있다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-5)]
    public sealed class Knockback : MonoBehaviour
    {
        private struct Push
        {
            public Vector3 RemainingDisplacement;
            public float RemainingTime;
        }

        private readonly List<Push> pushes = new List<Push>();
        private Unit unit;
        private UnitLink link;
        private UnitMotorDriver motor;

        /// <summary>
        /// 살아 있는 유닛을 duration초 동안 displacement(m)만큼 민다. displacement의 Y는 버린다. 밀기 시작하면 true.
        /// 다음이면 밀지 않고(구독도 남기지 않고) false: 유닛이 없거나 살아 있지 않음, 연결된 오브젝트(UnitLink)가 없거나 꺼져 있음,
        /// 그 오브젝트의 UnitMotorDriver가 없거나 꺼져 있음, 이미 붙은 Knockback이 꺼져 있음,
        /// 수평 변위의 제곱 길이가 0이거나 유한하지 않음, duration이 음수·NaN·무한대.
        /// 여러 번 부르면 각각의 밀어내기가 겹쳐 더해진다.
        /// </summary>
        public static bool Apply(Unit unit, Vector3 displacement, float duration)
        {
            if (unit == null || unit.IsRemoved || unit.State != UnitLifeState.Alive
                || !(duration >= 0f) || float.IsInfinity(duration))
            {
                return false;
            }

            displacement.y = 0f;
            // NaN·무한대 성분과, 성분은 유한해도 제곱 길이가 넘치는 큰 값을 함께 거른다.
            var sqr = displacement.sqrMagnitude;
            if (!(sqr > 0f) || float.IsInfinity(sqr))
            {
                return false;
            }

            if (!UnitLink.TryFind(unit, out var link) || !link.gameObject.activeInHierarchy
                || !link.TryGetComponent<UnitMotorDriver>(out var motor) || !motor.enabled)
            {
                return false;
            }

            if (link.TryGetComponent<Knockback>(out var knockback))
            {
                if (!knockback.enabled)
                {
                    return false;
                }
            }
            else
            {
                knockback = link.gameObject.AddComponent<Knockback>();
            }

            knockback.AddPush(unit, link, motor, displacement, duration);
            return true;
        }

        private void AddPush(Unit target, UnitLink targetLink, UnitMotorDriver targetMotor, Vector3 displacement,
            float duration)
        {
            if (unit != target || link != targetLink)
            {
                ClearPushes();
                unit = target;
                link = targetLink;
                unit.Downed += OnUnitChanged;
                // 피해를 듣는 쪽이 즉시 부활시키면 Downed가 생략될 수 있다.
                unit.Revived += OnUnitChanged;
                unit.Removed += OnUnitChanged;
                // Unbind 뒤 같은 프레임에 같은 유닛을 다시 Bind해도 이전 밀어내기가 이어지지 않게 풀리는 즉시 버린다.
                link.Unbound += OnUnbound;
            }

            motor = targetMotor;
            pushes.Add(new Push { RemainingDisplacement = displacement, RemainingTime = duration });
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        private void OnDisable()
        {
            ClearPushes();
        }

        private void OnDestroy()
        {
            ClearPushes();
        }

        internal void Step(float deltaTime)
        {
            if (pushes.Count == 0)
            {
                return;
            }

            // 꺼진 모터에 쌓아 두면 켜질 때 한꺼번에 튀므로 버린다.
            if (link == null || link.Unit != unit || unit.IsRemoved || unit.State != UnitLifeState.Alive || motor == null
                || !motor.enabled)
            {
                ClearPushes();
                return;
            }

            if (!(deltaTime > 0f) || float.IsInfinity(deltaTime))
            {
                return;
            }

            for (var i = pushes.Count - 1; i >= 0; i--)
            {
                var push = pushes[i];
                if (deltaTime >= push.RemainingTime)
                {
                    motor.AddDisplacement(push.RemainingDisplacement);
                    pushes.RemoveAt(i);
                    continue;
                }

                var displacement = push.RemainingDisplacement * (deltaTime / push.RemainingTime);
                motor.AddDisplacement(displacement);
                push.RemainingDisplacement -= displacement;
                push.RemainingTime -= deltaTime;
                pushes[i] = push;
            }

            if (pushes.Count == 0)
            {
                ClearPushes();
            }
        }

        private void OnUnitChanged(Unit changed)
        {
            if (ReferenceEquals(unit, changed))
            {
                ClearPushes();
            }
        }

        private void OnUnbound(UnitLink unbound)
        {
            if (ReferenceEquals(link, unbound))
            {
                ClearPushes();
            }
        }

        /// <summary>남은 밀어내기와 모든 구독을 버린다. OnDisable·OnDestroy가 부른다(EditMode 테스트에서 직접 부를 수 있게 internal).</summary>
        internal void ClearPushes()
        {
            if (unit != null)
            {
                unit.Downed -= OnUnitChanged;
                unit.Revived -= OnUnitChanged;
                unit.Removed -= OnUnitChanged;
            }

            if (link != null)
            {
                link.Unbound -= OnUnbound;
            }

            pushes.Clear();
            unit = null;
            link = null;
            motor = null;
        }
    }
}
