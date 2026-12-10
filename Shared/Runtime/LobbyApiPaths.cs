namespace Game.Shared
{
    /// <summary>로비 서버 HTTP 경로. 클라·방 서버가 요청을 만들 때와 로비 서버가 경로를 등록할 때 같은 값을 쓴다.</summary>
    public static class LobbyApiPaths
    {
        /// <summary>POST: 방 만들기(<see cref="Rooms.CreateRoomRequest"/> → <see cref="Rooms.RoomInfo"/>).</summary>
        public const string Rooms = "/rooms";

        /// <summary>POST: 빠른 참가(<see cref="Matchmaking.QuickMatchRequest"/> → <see cref="Rooms.RoomInfo"/>).</summary>
        public const string QuickMatch = "/matchmaking/quick";

        /// <summary>GET: 코드로 방 찾기. 쿼리 protocolVersion 필수.</summary>
        public static string Room(string code)
        {
            return Rooms + "/" + code;
        }

        /// <summary>쿼리 이름: 코드로 방 찾기에서 클라의 프로토콜 버전.</summary>
        public const string ProtocolVersionQuery = "protocolVersion";

        /// <summary>POST: 방 서버의 상태 보고(<see cref="GameServer.GameServerStatusReport"/>). 헤더 <see cref="GameServer.GameServerArgs.KeyHeader"/> 필수.</summary>
        public static string GameServerStatus(string code)
        {
            return "/gameserver/rooms/" + code + "/status";
        }
    }
}
