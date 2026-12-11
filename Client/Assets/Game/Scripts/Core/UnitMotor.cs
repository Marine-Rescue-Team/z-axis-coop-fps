using System;
using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 플레이어와 적이 함께 쓰는 이동 계산. 가속, 마찰, 중력, 점프 규칙은 하나이고 수치만 MotorSettings로 다르다.
    /// 현재 상태와 의도로 다음 상태만 계산한다. 위치 이동과 충돌은 바깥 계층이 결과 속도로 한다.
    /// </summary>
    public static class UnitMotor
    {
        /// <summary>
        /// 다음 상태를 계산한다(semi-implicit Euler: 속도를 먼저 갱신하고, 이번 스텝 이동량은 결과.Velocity * dt).
        /// speedMultiplier는 감속·가속 상태 효과용으로 최고 속도에만 곱한다. 음수는 0으로 보고,
        /// NaN이나 무한대는 잘못 들어온 값으로 보고 1(효과 없음)로 본다.
        /// 앉기: intent.Crouch이면 앉고, 아니면 일어선다. 단 이미 앉아 있고 머리 위가 막혀 있으면(ground.CanStand가 false)
        /// 앉은 채로 있는다. 땅과 공중 모두 같고, 점프도 앉은 채로 할 수 있다.
        /// 앉아 있는 동안은 최고 속도에 settings.CrouchSpeedMultiplier를 speedMultiplier와 함께 곱한다.
        /// dt가 0 이하이거나 NaN이면 상태를 그대로 돌려준다.
        /// gravityOverride(#159, 띄워진 동안): 유한한 0 이상의 값이면 공중에서 떨어질 때 settings.Gravity 대신 이 중력을 쓴다.
        /// 점프 순간의 반 스텝 중력과 낙하 속도 상한은 그대로다. null·음수·NaN·무한대면 settings.Gravity.
        /// </summary>
        public static MotorState Step(MotorState state, MoveIntent intent, MotorSettings settings,
            GroundInfo ground, float dt, float speedMultiplier = 1f, float? gravityOverride = null)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            // 조건을 뒤집어 써서 NaN도 걸러낸다.
            if (!(dt > 0f) || float.IsInfinity(dt))
            {
                return state;
            }

            if (!IsFinite(speedMultiplier))
            {
                speedMultiplier = 1f;
            }
            else if (speedMultiplier < 0f)
            {
                speedMultiplier = 0f;
            }

            // 숫자가 아닌 속도 성분은 0으로 본다. 한 번 망가져도 다음 스텝부터 회복한다.
            state = new MotorState(Sanitize(state.Velocity), state.IsGrounded, state.IsCrouched);

            var crouched = intent.Crouch || (state.IsCrouched && !ground.CanStand);
            if (crouched)
            {
                speedMultiplier *= settings.CrouchSpeedMultiplier;
            }

            // 땅에 닿아 있어도 위로 올라가는 중(방금 점프)이면 공중으로 본다. 연속 점프도 이걸로 막는다.
            var grounded = ground.IsGrounded && state.Velocity.Y <= 0f;

            var horizontal = StepHorizontal(new Vector2(state.Velocity.X, state.Velocity.Z), intent.Direction,
                settings, grounded, dt, speedMultiplier);

            float vy;
            bool resultGrounded;
            if (grounded && intent.Jump && settings.JumpSpeed > 0f)
            {
                // 점프 스텝에도 중력을 반 스텝만큼 적용한다. 그래야 최고 높이가 프레임 속도와 상관없이
                // JumpSpeed² / (2 * Gravity)로 같다.
                vy = settings.JumpSpeed - settings.Gravity * dt * 0.5f;
                resultGrounded = false;
            }
            else if (grounded)
            {
                vy = 0f;
                resultGrounded = true;
            }
            else
            {
                var gravity = gravityOverride.HasValue && gravityOverride.Value >= 0f
                    && !float.IsInfinity(gravityOverride.Value)
                    ? gravityOverride.Value
                    : settings.Gravity;
                vy = MathF.Max(state.Velocity.Y - gravity * dt, -settings.MaxFallSpeed);
                resultGrounded = false;
            }

            return new MotorState(new Vector3(horizontal.X, vy, horizontal.Y), resultGrounded, crouched);
        }

        private static Vector2 StepHorizontal(Vector2 current, Vector3 direction, MotorSettings settings,
            bool grounded, float dt, float speedMultiplier)
        {
            // 방향의 Y는 버리고, 숫자가 아닌 성분이 있으면 방향 없음으로 본다.
            var flat = new Vector2(direction.X, direction.Z);
            if (!IsFinite(flat.X) || !IsFinite(flat.Y))
            {
                flat = Vector2.Zero;
            }

            // 아주 큰 값에서 길이 계산이 넘치지 않도록 먼저 가장 큰 성분으로 나눈다.
            var largest = MathF.Max(MathF.Abs(flat.X), MathF.Abs(flat.Y));
            if (largest > 1f)
            {
                flat /= largest;
            }

            var length = flat.Length();
            if (length > 1f)
            {
                flat /= length;
            }

            var desired = flat * (settings.MaxSpeed * speedMultiplier);
            var rate = desired == Vector2.Zero ? settings.Friction : settings.Acceleration;
            if (!grounded)
            {
                rate *= settings.AirControl;
            }

            return MoveTowards(current, desired, rate * dt);
        }

        private static Vector2 MoveTowards(Vector2 current, Vector2 target, float maxDelta)
        {
            var delta = target - current;
            var distance = delta.Length();
            if (distance <= maxDelta || distance == 0f)
            {
                return target;
            }

            return current + delta / distance * maxDelta;
        }

        private static Vector3 Sanitize(Vector3 v)
        {
            return new Vector3(IsFinite(v.X) ? v.X : 0f, IsFinite(v.Y) ? v.Y : 0f, IsFinite(v.Z) ? v.Z : 0f);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
