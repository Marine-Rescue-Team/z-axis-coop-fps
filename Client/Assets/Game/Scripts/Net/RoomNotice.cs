namespace Game.Net
{
    /// <summary>방에 들어가지 못했거나 방에서 나오게 된 이유. 서버가 클라에 보내고, 클라 화면이 읽는다(RoomNetworkManager.LastNotice).</summary>
    public enum RoomNotice : byte
    {
        None = 0,

        /// <summary>클라와 서버의 프로토콜 버전이 다르다.</summary>
        VersionMismatch = 1,

        /// <summary>정원이 찼다.</summary>
        RoomFull = 2,

        /// <summary>판이 이미 시작했다. 시작한 뒤에는 새로 들어올 수 없다(기획서).</summary>
        AlreadyStarted = 3,

        /// <summary>서버가 아직 방을 열지 못했다.</summary>
        NotReady = 4,

        /// <summary>방장이 나가 방이 끝났다.</summary>
        HostLeft = 5,

        /// <summary>서버와의 연결이 끊겼거나 접속하지 못했다.</summary>
        ConnectionLost = 6,
    }
}
