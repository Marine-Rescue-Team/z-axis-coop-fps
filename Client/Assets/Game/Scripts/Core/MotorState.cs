using System.Numerics;

namespace Game.Core
{
    /// <summary>이동 상태. 위치는 들고 있지 않다. 위치와 충돌은 바깥 계층이 맡는다.</summary>
    public readonly struct MotorState
    {
        public Vector3 Velocity { get; }
        public bool IsGrounded { get; }

        /// <summary>앉아 있는지. 몸 판정과 눈높이를 낮추는 일은 바깥 계층이 이 값을 보고 한다.</summary>
        public bool IsCrouched { get; }

        public MotorState(Vector3 velocity, bool isGrounded, bool isCrouched = false)
        {
            Velocity = velocity;
            IsGrounded = isGrounded;
            IsCrouched = isCrouched;
        }
    }
}
