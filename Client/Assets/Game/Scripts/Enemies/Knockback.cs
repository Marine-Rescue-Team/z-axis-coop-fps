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

        /// <summary>연결된 유닛을 수평으로 민다. 시간이 0이면 다음 이동에 한 번에 더한다.</summary>
        public static void Apply(Unit unit, Vector3 direction, float distance, float duration)
        {
            if (!(distance > 0f) || float.IsInfinity(distance) || !(duration >= 0f) || float.IsInfinity(duration))
            {
                return;
            }

            direction.y = 0f;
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
                pushes.Clear();
                unit = target;
            }

            link = targetLink;
            motor = targetMotor;

            if (duration == 0f)
            {
                motor.AddDisplacement(displacement);
                return;
            }

            pushes.Add(new Push { RemainingDisplacement = displacement, RemainingTime = duration });
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        private void OnDisable()
        {
            pushes.Clear();
            unit = null;
        }

        internal void Step(float deltaTime)
        {
            if (pushes.Count == 0)
            {
                return;
            }

            if (link == null || link.Unit != unit || unit.IsRemoved || motor == null)
            {
                pushes.Clear();
                unit = null;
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
        }
    }
}
