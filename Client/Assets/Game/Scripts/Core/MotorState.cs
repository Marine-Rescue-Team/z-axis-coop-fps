using System.Numerics;

namespace Game.Core
{
    /// <summary>이동 상태. 위치는 들고 있지 않다. 위치와 충돌은 바깥 계층이 맡는다.</summary>
    public readonly struct MotorState
    {
        public Vector3 Velocity { get; }
        public bool IsGrounded { get; }

        public MotorState(Vector3 velocity, bool isGrounded)
        {
            Velocity = velocity;
            IsGrounded = isGrounded;
        }
    }
}
