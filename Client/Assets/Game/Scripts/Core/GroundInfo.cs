namespace Game.Core
{
    /// <summary>충돌을 푸는 바깥 계층(Unity)이 알려 주는 지면과 머리 위 정보.</summary>
    public readonly struct GroundInfo
    {
        public bool IsGrounded { get; }

        /// <summary>
        /// 앉은 몸을 서 있는 높이로 펼 공간이 머리 위에 있는지. 앉아 있지 않을 때는 보지 않는다.
        /// 기본(true)은 막힌 것이 없다는 뜻이다.
        /// </summary>
        public bool CanStand => !standBlocked;

        // 기본값(default)이 "막히지 않음"이 되도록 뒤집어 들고 있는다.
        private readonly bool standBlocked;

        public GroundInfo(bool isGrounded, bool canStand = true)
        {
            IsGrounded = isGrounded;
            standBlocked = !canStand;
        }
    }
}
