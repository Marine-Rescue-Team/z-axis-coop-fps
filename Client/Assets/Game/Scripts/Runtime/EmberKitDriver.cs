using System;
using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 엠버의 스킬(EmberKit)을 이동(UnitMotorDriver)에 잇는 얇은 연결부. 규칙은 EmberKit에 있다.
    /// 시간: 이 컴포넌트의 Update가 kit.Tick을 부르는 유일한 곳이다. 다른 곳에서 kit.Tick이나 Hero.Abilities.Tick을 부르지 않는다.
    /// 매 프레임 motor.SpeedMultiplier를 kit.EffectiveMoveSpeedMultiplier로 맞추고, 돌진 이동(kit.ChargeStep)과 밀려나는 이동을 AddDisplacement로 넣는다.
    /// motor.SpeedMultiplier를 매 프레임 덮어쓴다. 다른 효과가 같은 값을 쓰려면 이 컴포넌트를 거쳐야 한다.
    /// 입력은 읽지 않는다(바깥이 UseSkill1/UseSkill2/UseUltimate를 부른다).
    /// 오브젝트 위치를 Unit.Position에 옮기는 일은 하지 않는다(판정은 Unit.Position으로 하므로 바깥이 맞춰야 한다).
    /// 이번 프레임에 넣은 이동이 같은 프레임에 반영되도록 UnitMotorDriver(기본 순서 0)보다 먼저 돈다.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class EmberKitDriver : MonoBehaviour
    {
        private struct Push
        {
            public UnitMotorDriver Motor;
            public Vector3 Displacement;
            public float Remaining;
        }

        public EmberKit Kit { get; private set; }

        private readonly List<Push> pushes = new List<Push>();
        private UnitMotorDriver motor;
        private Func<Unit, UnitMotorDriver> findMotor;

        /// <param name="kit">엠버 스킬.</param>
        /// <param name="emberMotor">엠버의 이동.</param>
        /// <param name="motorOf">밀려날 유닛의 이동을 찾는다. 못 찾으면 null을 돌려주고, 그 유닛은 밀지 않는다.</param>
        public void Bind(EmberKit kit, UnitMotorDriver emberMotor, Func<Unit, UnitMotorDriver> motorOf)
        {
            Unbind();
            Kit = kit ?? throw new ArgumentNullException(nameof(kit));
            motor = emberMotor ? emberMotor : throw new ArgumentNullException(nameof(emberMotor));
            findMotor = motorOf ?? throw new ArgumentNullException(nameof(motorOf));
            Kit.ChargePushed += OnChargePushed;
        }

        /// <summary>뿔 들이받기. 방향의 Y는 버린다. 쓰면 true.</summary>
        public bool UseSkill1(Vector3 direction)
        {
            return Kit != null && Kit.TryCharge(direction.ToNumerics());
        }

        /// <summary>방울 호령. 쓰면 true.</summary>
        public bool UseSkill2()
        {
            return Kit != null && Kit.Hero.Abilities.TryUse(AbilitySlot.Skill2);
        }

        /// <summary>붉은 코 폭주. 게이지가 가득일 때만 쓰인다. 쓰면 true.</summary>
        public bool UseUltimate()
        {
            return Kit != null && Kit.Hero.Abilities.TryUse(AbilitySlot.Ultimate);
        }

        private void Update()
        {
            if (Kit == null)
            {
                return;
            }

            var dt = Time.deltaTime;
            Kit.Tick(dt);

            if (motor)
            {
                motor.SpeedMultiplier = Kit.EffectiveMoveSpeedMultiplier;
                motor.AddDisplacement(Kit.ChargeStep.ToUnity());
            }

            StepPushes(dt);
        }

        private void StepPushes(float dt)
        {
            var duration = Kit.Definition.PushDuration;
            for (var i = pushes.Count - 1; i >= 0; i--)
            {
                var push = pushes[i];
                if (!push.Motor)
                {
                    pushes.RemoveAt(i);
                    continue;
                }

                // 남은 시간만큼만 민다. 그래서 프레임 길이와 상관없이 합이 정확히 Displacement가 된다.
                var step = Mathf.Min(dt, push.Remaining);
                push.Motor.AddDisplacement(push.Displacement * (step / duration));
                push.Remaining -= step;
                if (push.Remaining <= 0f)
                {
                    pushes.RemoveAt(i);
                }
                else
                {
                    pushes[i] = push;
                }
            }
        }

        private void OnChargePushed(Unit target, System.Numerics.Vector3 displacement)
        {
            var targetMotor = findMotor(target);
            if (!targetMotor)
            {
                return;
            }

            var duration = Kit.Definition.PushDuration;
            if (duration <= 0f)
            {
                targetMotor.AddDisplacement(displacement.ToUnity());
                return;
            }

            pushes.Add(new Push { Motor = targetMotor, Displacement = displacement.ToUnity(), Remaining = duration });
        }

        /// <summary>연결을 푼다. Kit이 null이 되고 진행 중인 밀어내기도 버린다. 연결돼 있지 않으면 아무 일도 하지 않는다.</summary>
        public void Unbind()
        {
            if (Kit != null)
            {
                Kit.ChargePushed -= OnChargePushed;
            }

            Kit = null;
            motor = null;
            findMotor = null;
            pushes.Clear();
        }

        private void OnDestroy()
        {
            Unbind();
        }
    }
}
