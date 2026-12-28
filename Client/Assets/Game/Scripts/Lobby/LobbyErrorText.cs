using Game.Shared;

namespace Game.Lobby
{
    /// <summary>로비 서버 오류 코드를 사용자에게 보일 문구로 바꾼다. 화면은 서버의 Message가 아니라 이 문구를 쓴다.</summary>
    public static class LobbyErrorText
    {
        public static string Describe(string error)
        {
            switch (error)
            {
                case LobbyErrors.VersionMismatch: return "게임 버전이 서버와 다릅니다. 게임을 업데이트하세요.";
                case LobbyErrors.InvalidCode: return "방 코드 형식이 틀렸습니다. 다섯 글자를 확인하세요.";
                case LobbyErrors.RoomNotFound: return "그 코드의 방이 없습니다.";
                case LobbyErrors.RoomFull: return "방이 가득 찼습니다.";
                case LobbyErrors.RoomInProgress: return "이미 게임이 시작된 방입니다.";
                case LobbyErrors.RoomNotJoinable: return "지금은 들어갈 수 없는 방입니다. 잠시 후 다시 시도하세요.";
                case LobbyErrors.NoCapacity: return "서버에 빈자리가 없습니다. 잠시 후 다시 시도하세요.";
                case LobbyErrors.NoGameServer:
                case LobbyErrors.ServerStartFailed: return "방 서버를 열지 못했습니다. 잠시 후 다시 시도하세요.";
                case LobbyClientErrors.NetworkError: return "서버에 연결하지 못했습니다. 인터넷 연결을 확인하세요.";
                case LobbyClientErrors.InvalidResponse: return "서버 응답을 읽지 못했습니다. 로비 서버 주소를 확인하세요.";
                case LobbyClientErrors.InvalidAddress: return "로비 서버 주소 설정이 틀렸습니다.";
                case LobbyClientErrors.Unexpected: return "요청 중 오류가 났습니다. 잠시 후 다시 시도하세요.";
                case null: return string.Empty;
                default: return "알 수 없는 오류입니다: " + error;
            }
        }
    }
}
