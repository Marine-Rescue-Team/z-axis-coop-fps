using System;

namespace Game.Shared.Rooms
{
    /// <summary>방 만들기와 코드로 찾기의 응답. 클라는 Host와 Port로 방 서버에 Mirror 접속한다.</summary>
    [Serializable]
    public sealed class RoomInfo
    {
        /// <summary>방 코드(<see cref="RoomCode"/> 형식).</summary>
        public string Code;

        /// <summary>방 서버 주소. 외부 공개 주소이거나 개발 중에는 127.0.0.1.</summary>
        public string Host;

        /// <summary>방 서버 포트(UDP).</summary>
        public int Port;

        public RoomState State;

        /// <summary>방 서버가 마지막으로 보고한 접속 인원.</summary>
        public int PlayerCount;

        public int MaxPlayers;
    }
}
