using System;

namespace Game.Core
{
    /// <summary>
    /// 유닛 종류별 이동 수치. 이동 규칙은 모든 유닛이 같고 이 값만 다르다.
    /// 만든 뒤에는 바뀌지 않는다.
    /// </summary>
    public sealed class MotorSettings
    {
        /// <summary>UnitDefinition에 이동 수치를 주지 않았을 때 쓰는 값. 플레이어 캐릭터 엠버 기준이다.</summary>
        public static MotorSettings Default { get; } = new MotorSettings(maxSpeed: 5.5f, acceleration: 50f,
            friction: 40f, airControl: 0.3f, gravity: 20f, jumpSpeed: 7f, maxFallSpeed: 30f,
            crouchSpeedMultiplier: DefaultCrouchSpeedMultiplier);

        /// <summary>앉았을 때 최고 속도 배율의 기본값. 기획서에 수치가 없어 임시로 정한 값이다(#98).</summary>
        public const float DefaultCrouchSpeedMultiplier = 0.5f;

        /// <summary>지면 최고 수평 속도(m/s).</summary>
        public float MaxSpeed { get; }

        /// <summary>이동 의도가 있을 때 목표 수평 속도로 다가가는 율(m/s²).</summary>
        public float Acceleration { get; }

        /// <summary>이동 의도가 없을 때 수평 속도를 줄이는 율(m/s²).</summary>
        public float Friction { get; }

        /// <summary>공중에서 가속과 마찰에 곱하는 비율(0 이상 1 이하).</summary>
        public float AirControl { get; }

        /// <summary>중력 가속도(m/s²). 양수이고 아래로 작용한다.</summary>
        public float Gravity { get; }

        /// <summary>점프 순간의 위 방향 속도(m/s). 0이면 점프하지 않는다.</summary>
        public float JumpSpeed { get; }

        /// <summary>낙하 속도 상한(m/s). 0보다 크다.</summary>
        public float MaxFallSpeed { get; }

        /// <summary>앉아 있는 동안 최고 속도에 곱하는 비율(0 이상 1 이하). 상태 효과 배율과 곱해진다.</summary>
        public float CrouchSpeedMultiplier { get; }

        public MotorSettings(float maxSpeed, float acceleration, float friction, float airControl, float gravity,
            float jumpSpeed, float maxFallSpeed, float crouchSpeedMultiplier = DefaultCrouchSpeedMultiplier)
        {
            // 조건을 뒤집어 써서 NaN도 걸러낸다. 무한대는 따로 막는다.
            if (!(maxSpeed >= 0f) || float.IsInfinity(maxSpeed))
            {
                throw new ArgumentOutOfRangeException(nameof(maxSpeed));
            }

            if (!(acceleration >= 0f) || float.IsInfinity(acceleration))
            {
                throw new ArgumentOutOfRangeException(nameof(acceleration));
            }

            if (!(friction >= 0f) || float.IsInfinity(friction))
            {
                throw new ArgumentOutOfRangeException(nameof(friction));
            }

            if (!(airControl >= 0f && airControl <= 1f))
            {
                throw new ArgumentOutOfRangeException(nameof(airControl));
            }

            if (!(gravity >= 0f) || float.IsInfinity(gravity))
            {
                throw new ArgumentOutOfRangeException(nameof(gravity));
            }

            if (!(jumpSpeed >= 0f) || float.IsInfinity(jumpSpeed))
            {
                throw new ArgumentOutOfRangeException(nameof(jumpSpeed));
            }

            if (!(maxFallSpeed > 0f) || float.IsInfinity(maxFallSpeed))
            {
                throw new ArgumentOutOfRangeException(nameof(maxFallSpeed));
            }

            if (!(crouchSpeedMultiplier >= 0f && crouchSpeedMultiplier <= 1f))
            {
                throw new ArgumentOutOfRangeException(nameof(crouchSpeedMultiplier));
            }

            MaxSpeed = maxSpeed;
            Acceleration = acceleration;
            Friction = friction;
            AirControl = airControl;
            Gravity = gravity;
            JumpSpeed = jumpSpeed;
            MaxFallSpeed = maxFallSpeed;
            CrouchSpeedMultiplier = crouchSpeedMultiplier;
        }
    }
}
