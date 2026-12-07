using System;
using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 엠버의 스킬(EmberKit)을 이동(UnitMotorDriver)에 잇는 얇은 연결부. 규칙은 EmberKit에 있다.
    /// 시간: 이 컴포넌트의 Update가 kit.Tick을 부르는 유일한 곳이다. 다른 곳에서 kit.Tick이나 Hero.Abilities.Tick을 부르지 않는다.
    /// 매 프레임 motor.SpeedMultiplier를 kit.EffectiveMoveSpeedMultiplier로, motor.JumpBlocked를 !kit.CanJump(돌진 중 점프 불가)로 맞추고,
    /// 돌진 이동(kit.ChargeStep)은 AddSelfPropelledDisplacement(땅을 따라간다)로, 밀려나는 이동은 AddDisplacement로 넣는다.
    /// 돌진 이동을 넣기 전에 ChargeSweep으로 앞을 살펴, 닿을 파괴 가능한 물체를 부수고(돌진이 끝나고 엠버는 닿은 자리까지만 간다)
    /// 정면으로 막아선 벽이 있으면 돌진을 끝낸다(쓰러진 적은 UnitLink가 늘 판정에서 빼 두어 그대로 지나간다).
    /// 엠버에 CharacterController가 없으면 살피지 않는다.
    /// motor.SpeedMultiplier와 motor.JumpBlocked를 매 프레임 덮어쓴다. 다른 효과가 같은 값을 쓰려면 이 컴포넌트를 거쳐야 한다.
    /// 입력은 읽지 않는다(바깥이 UseSkill1/UseSkill2/UseUltimate를 부른다).
    /// 오브젝트 위치를 Unit.Position에 옮기는 일은 하지 않는다(판정은 Unit.Position으로 하므로 바깥이 맞춰야 한다).
    /// 이번 프레임에 넣은 이동이 같은 프레임에 반영되도록 UnitMotorDriver(기본 순서 0)보다 먼저 돈다.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class EmberKitDriver : MonoBehaviour
    {
        private struct Push
        {
            public Unit Target;
            public UnitMotorDriver Motor;
            public Vector3 Displacement;
            public float Remaining;
        }

        public EmberKit Kit { get; private set; }

        /// <summary>
        /// Bind나 Unbind로 Kit이 바뀐 직후(Bind는 한 번만 올린다). 이미 연결이 없는데 Unbind하면 올리지 않는다.
        /// 표시(EmberKitFeedback)가 이걸 듣고 새 Kit에 붙는다.
        /// </summary>
        public event Action<EmberKitDriver> KitChanged;

        private readonly List<Push> pushes = new List<Push>();
        private readonly ChargeSweep sweep = new ChargeSweep();
        private UnitMotorDriver motor;
        private CharacterController controller;
        private Func<Unit, UnitMotorDriver> findMotor;

        /// <param name="kit">엠버 스킬.</param>
        /// <param name="emberMotor">엠버의 이동.</param>
        /// <param name="motorOf">밀려날 유닛의 이동을 찾는다. 못 찾으면 null을 돌려주고, 그 유닛은 밀지 않는다.</param>
        public void Bind(EmberKit kit, UnitMotorDriver emberMotor, Func<Unit, UnitMotorDriver> motorOf)
        {
            // 이전 연결은 알리지 않고 풀고, 새 연결을 마친 뒤 한 번만 알린다.
            Release();
            Kit = kit ?? throw new ArgumentNullException(nameof(kit));
            motor = emberMotor ? emberMotor : throw new ArgumentNullException(nameof(emberMotor));
            controller = motor.GetComponent<CharacterController>();
            findMotor = motorOf ?? throw new ArgumentNullException(nameof(motorOf));
            Kit.ChargePushed += OnChargePushed;
            KitChanged?.Invoke(this);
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
            Step(Time.deltaTime);
        }

        /// <summary>한 프레임 진행한다. Update가 부른다. 테스트에서 직접 부를 수 있게 internal로 둔다.</summary>
        internal void Step(float dt)
        {
            if (Kit == null)
            {
                return;
            }

            Kit.Tick(dt);

            if (motor)
            {
                // 옮기기 전에 살펴야 같은 프레임의 이동(UnitMotorDriver.Update)이 부서진 물체에 막히지 않는다.
                // 부수면 돌진이 여기서 끝나므로, 속도 배율과 점프는 살핀 뒤의 상태로 맞춘다.
                sweep.BeforeMove(Kit, controller);
                motor.SpeedMultiplier = Kit.EffectiveMoveSpeedMultiplier;
                motor.JumpBlocked = !Kit.CanJump;
                // 돌진은 스스로 하는 이동이라 계단·내리막을 따라 땅에 붙어 내려간다(#109). 밀려나는 이동(아래)은 붙이지 않는다.
                motor.AddSelfPropelledDisplacement(Kit.ChargeStep.ToUnity());
            }

            StepPushes(dt);
        }

        private void StepPushes(float dt)
        {
            var duration = Kit.Definition.PushDuration;
            for (var i = pushes.Count - 1; i >= 0; i--)
            {
                var push = pushes[i];
                // 밀리던 유닛이 쓰러지거나 빠지면 남은 밀어내기를 버린다(살아 있는 유닛만 민다는 규칙과 같다).
                // 그러지 않으면 밀리는 도중 쓰러졌다가 밀어내기가 끝나기 전에 되살아날 때 남은 만큼 마저 밀린다.
                if (!push.Motor || push.Target.State != UnitLifeState.Alive || push.Target.IsRemoved)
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

            pushes.Add(new Push
            {
                Target = target, Motor = targetMotor, Displacement = displacement.ToUnity(), Remaining = duration,
            });
        }

        /// <summary>연결을 푼다. Kit이 null이 되고 진행 중인 밀어내기도 버린다. 연결돼 있지 않으면 아무 일도 하지 않는다.</summary>
        public void Unbind()
        {
            if (Release())
            {
                KitChanged?.Invoke(this);
            }
        }

        // 연결을 풀기만 하고 알리지 않는다. 연결돼 있었으면 true.
        private bool Release()
        {
            var hadKit = Kit != null;
            if (hadKit)
            {
                Kit.ChargePushed -= OnChargePushed;
            }

            if (motor)
            {
                motor.JumpBlocked = false;
            }

            Kit = null;
            motor = null;
            controller = null;
            findMotor = null;
            pushes.Clear();
            return hadKit;
        }

        private void OnDestroy()
        {
            Unbind();
        }
    }
}
