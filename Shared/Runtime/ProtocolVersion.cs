namespace Game.Shared
{
    /// <summary>
    /// 클라, 방 서버, 메타 서버가 서로 맞는 버전인지 확인하는 번호.
    /// 요청·응답 형식이나 방 서버와 주고받는 메시지가 바뀌어 이전 빌드와 통하지 않게 되면 1 올린다.
    /// </summary>
    public static class ProtocolVersion
    {
        public const int Current = 1;

        /// <summary>상대가 보낸 버전이 지금 버전과 통하는지. 지금은 같은 번호만 통한다.</summary>
        public static bool IsCompatible(int other)
        {
            return other == Current;
        }
    }
}
