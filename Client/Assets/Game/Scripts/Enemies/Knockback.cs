using System.Collections.Generic;
using Game.Core;
using Game.Runtime;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>폭발로 밀려나는 수평 이동을 UnitMotorDriver에 나눠 넣는다.</summary>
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
        /// 연결된 살아 있는 유닛을 수평으로 민다. 지속 시간이 0이어도 다음 스텝에 유닛을 확인한 뒤 한 번에 넘긴다.
        /// 쓰러지거나 유닛이 바뀌면 남은 넉백을 버린다. 이동 드라이버가 아직 소비하지 않은 한 스텝분은 남을 수 있다.
        /// </summary>
        public static void Apply(Unit unit, Vector3 direction, float distance, float duration)
        {
            if (unit == null || unit.IsRemoved || unit.State != UnitLifeState.Alive
                || !(distance > 0f) || float.IsInfinity(distance) || !(duration >= 0f) || float.IsInfinity(duration))
            {
                return;
            }

            direction.y = 0f;
            var sqr = direction.sqrMagnitude;
            if (!(sqr > 0f) || float.IsInfinity(sqr))
            {
                return;
            }

            direction = direction.normalized;
            if (direction == Vector3.zero || !UnitLink.TryFind(unit, out var link)
                || !link.TryGetComponent<UnitMotorDriver>(out var motor))
            {
                return;
            }

            if (!link.TryGetComponent<Knockback>(out var knockback))
            {
                knockback = link.gameObject.AddComponent<Knockback>();
            }

            knockback.AddPush(unit, link, motor, direction * distance, duration);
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
    }
}
