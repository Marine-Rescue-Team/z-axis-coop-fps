namespace Game.Shared
{
    /// <summary>로비 서버 오류 코드(<see cref="ErrorResponse.Error"/>). 클라는 이 값으로 안내 문구를 고른다.</summary>
    public static class LobbyErrors
    {
        /// <summary>클라·방 서버와 로비 서버의 프로토콜 버전이 다르다. 게임을 업데이트해야 한다.</summary>
        public const string VersionMismatch = "version_mismatch";

        /// <summary>방 코드 형식이 틀렸다.</summary>
        public const string InvalidCode = "invalid_code";

        /// <summary>그런 방이 없다(끝나서 회수된 방 포함).</summary>
        public const string RoomNotFound = "room_not_found";

        /// <summary>방이 가득 찼다.</summary>
        public const string RoomFull = "room_full";

        /// <summary>판이 이미 시작해 들어갈 수 없다.</summary>
        public const string RoomInProgress = "room_in_progress";

        /// <summary>방이 아직 준비 중이거나 이미 끝나 들어갈 수 없다.</summary>
        public const string RoomNotJoinable = "room_not_joinable";

        /// <summary>남은 방 자리(포트)가 없다. 잠시 뒤 다시 시도한다.</summary>
        public const string NoCapacity = "no_capacity";

        /// <summary>로비 서버에 방 서버 실행 파일이 설정되지 않았다.</summary>
        public const string NoGameServer = "no_game_server";

        /// <summary>방 서버가 시간 안에 준비되지 않았거나 실행 중에 종료됐다.</summary>
        public const string ServerStartFailed = "server_start_failed";

        /// <summary>방 서버 보고의 키가 틀렸다.</summary>
        public const string Forbidden = "forbidden";

        /// <summary>보고 내용이 규칙에 맞지 않는다.</summary>
        public const string InvalidReport = "invalid_report";
    }
}
