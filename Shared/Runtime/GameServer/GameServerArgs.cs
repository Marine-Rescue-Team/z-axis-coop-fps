namespace Game.Shared.GameServer
{
    /// <summary>
    /// 로비 서버가 방 서버 프로세스를 띄울 때 넘기는 실행 인자 이름과, 방 서버가 보고할 때 쓰는 헤더 이름.
    /// 방 서버는 시작할 때 이 인자를 읽어 포트를 열고, 준비되면 로비 서버에 상태를 보고한다.
    /// 예: <c>-port 7781 -room ABCDE -lobbyUrl http://127.0.0.1:5270 -lobbyKey 1f2e...</c>
    /// </summary>
    public static class GameServerArgs
    {
        /// <summary>방 서버가 열 UDP 포트.</summary>
        public const string Port = "-port";

        /// <summary>이 방 서버가 맡은 방 코드. 보고 경로에 쓴다.</summary>
        public const string Room = "-room";

        /// <summary>로비 서버 주소. 보고를 보낼 곳.</summary>
        public const string LobbyUrl = "-lobbyUrl";

        /// <summary>이 방 전용 보고 키. 보고할 때 <see cref="KeyHeader"/>에 담는다.</summary>
        public const string LobbyKey = "-lobbyKey";

        /// <summary>보고 요청의 키 헤더 이름.</summary>
        public const string KeyHeader = "X-GameServer-Key";
    }
}
