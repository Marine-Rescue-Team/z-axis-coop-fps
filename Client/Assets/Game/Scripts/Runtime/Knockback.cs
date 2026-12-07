using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 유닛을 정한 시간 동안 정한 수평 변위만큼 밀어낸다. 편(Team)과 상관없이 누구든 부를 수 있다(폭발 넉백, 돌진 밀어내기 등).
    /// 밀 유닛에 연결된 오브젝트(UnitLink)에 이 컴포넌트를 붙이고, 같은 오브젝트의 UnitMotorDriver에 매 스텝 나눠 넣는다.
    /// 시간은 Update(Time.deltaTime)로 흐르고, 넣은 이동이 같은 프레임에 반영되도록 UnitMotorDriver(기본 순서 0)보다 먼저 돈다.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-10)]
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
        /// 유닛이 없거나 살아 있지 않거나, 연결된 오브젝트(UnitLink)나 그 오브젝트의 UnitMotorDriver가 없거나,
        /// 수평 변위가 0이거나 유한하지 않거나, duration이 음수·NaN·무한대이면 밀지 않고 false.
        /// 지속 시간이 0이어도 다음 스텝에 유닛을 확인한 뒤 한 번에 넘긴다. 여러 번 부르면 각각의 밀어내기가 겹쳐 더해진다.
        /// 쓰러지거나 유닛이 바뀌면 남은 밀어내기를 버린다. 이동 드라이버가 아직 소비하지 않은 한 스텝분은 남을 수 있다.
        /// </summary>
        public static bool Apply(Unit unit, Vector3 displacement, float duration)
        {
            if (unit == null || unit.IsRemoved || unit.State != UnitLifeState.Alive
                || !(duration >= 0f) || float.IsInfinity(duration))
            {
                return false;
            }

            displacement.y = 0f;
            if (!IsFinite(displacement.x) || !IsFinite(displacement.z) || displacement == Vector3.zero)
            {
                return false;
            }

            if (!UnitLink.TryFind(unit, out var link) || !link.TryGetComponent<UnitMotorDriver>(out var motor))
            {
                return false;
            }

            if (!link.TryGetComponent<Knockback>(out var knockback))
            {
                knockback = link.gameObject.AddComponent<Knockback>();
            }

            knockback.AddPush(unit, link, motor, displacement, duration);
            return true;
        }

        private void AddPush(Unit target, UnitLink targetLink, UnitMotorDriver targetMotor, Vector3 displacement,
            float duration)
        {
            if (unit != target)
            {
                ClearPushes();
                unit = target;
                unit.Downed += OnLifeChanged;
                // 피해를 듣는 쪽이 즉시 부활시키면 Downed가 생략될 수 있다.
                unit.Revived += OnLifeChanged;
            }

            link = targetLink;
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

            if (link == null || link.Unit != unit || unit.IsRemoved || unit.State != UnitLifeState.Alive || motor == null)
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

        private void OnLifeChanged(Unit changed)
        {
            if (ReferenceEquals(unit, changed))
            {
                ClearPushes();
            }
        }

        private void ClearPushes()
        {
            if (unit != null)
            {
                unit.Downed -= OnLifeChanged;
                unit.Revived -= OnLifeChanged;
            }

            pushes.Clear();
            unit = null;
            link = null;
            motor = null;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
