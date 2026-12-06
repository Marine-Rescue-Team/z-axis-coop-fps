namespace Game.Core
{
    /// <summary>충돌을 푸는 바깥 계층(Unity)이 알려 주는 지면 정보.</summary>
    public readonly struct GroundInfo
    {
        public bool IsGrounded { get; }

        public GroundInfo(bool isGrounded)
        {
            IsGrounded = isGrounded;
        }
    }
}
