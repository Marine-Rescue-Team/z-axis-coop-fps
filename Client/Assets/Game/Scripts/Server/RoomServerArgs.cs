using System;
using Game.Lobby;
using Game.Shared.GameServer;
using Game.Shared.Rooms;

namespace Game.Server
{
    /// <summary>
    /// 방 서버의 실행 인자(<see cref="GameServerArgs"/>). 두 가지로 동작한다.
    /// <list type="bullet">
    /// <item>로비 서버가 띄운 방 서버: <c>-port -room -lobbyUrl -lobbyKey</c> 네 인자가 모두 있고, 로비 서버에 상태를 보고한다.</item>
    /// <item>단독 방 서버: <c>-port</c>만 있고, 로비 보고 없이 그 포트로 서버만 연다(IP 직접 접속 시험).</item>
    /// </list>
    /// </summary>
    public sealed class RoomServerArgs
    {
        /// <summary>서버 빌드를 인자 없이 실행했을 때 보여 줄 사용법.</summary>
        public const string Usage =
            "방 서버는 실행 인자가 필요하다.\n" +
            "  로비 서버가 띄울 때: -port <포트> -room <방 코드> -lobbyUrl <로비 주소> -lobbyKey <키>\n" +
            "  단독으로 띄울 때:   -port <포트>   (로비 보고 없이 서버만 연다. Server/scripts/start-room-server.bat)\n" +
            "  로비 서버와 함께 띄우려면 Server/scripts/start-local.bat 를 쓴다.";

        private RoomServerArgs(ushort port, string roomCode, string lobbyUrl, string lobbyKey)
        {
            Port = port;
            RoomCode = roomCode;
            LobbyUrl = lobbyUrl;
            LobbyKey = lobbyKey;
        }

        /// <summary>Mirror가 받을 포트.</summary>
        public ushort Port { get; }

        /// <summary>방 코드. 단독 방 서버면 null.</summary>
        public string RoomCode { get; }

        /// <summary>끝에 '/'가 없는 로비 서버 주소. 단독 방 서버면 null.</summary>
        public string LobbyUrl { get; }

        /// <summary>상태 보고에 붙이는 방별 키. 단독 방 서버면 null.</summary>
        public string LobbyKey { get; }

        /// <summary>로비 서버 없이 <c>-port</c>만으로 띄운 방 서버다. 상태를 보고하지 않는다.</summary>
        public bool IsStandalone => RoomCode == null;

        /// <summary>
        /// 인자를 읽는다. 방 서버 인자가 하나도 없으면 false와 error null(일반 클라 실행).
        /// <c>-port</c>만 있으면 단독 방 서버. 로비 인자가 하나라도 있으면 네 인자가 모두 맞아야 한다.
        /// 값이 틀리거나 로비 인자가 일부만 있으면 false와 이유(error).
        /// </summary>
        public static bool TryParse(string[] args, out RoomServerArgs result, out string error)
        {
            result = null;
            error = null;
            string port = null, room = null, url = null, key = null;
            if (args != null)
            {
                for (var i = 0; i < args.Length - 1; i++)
                {
                    switch (args[i])
                    {
                        case GameServerArgs.Port: port = args[++i]; break;
                        case GameServerArgs.Room: room = args[++i]; break;
                        case GameServerArgs.LobbyUrl: url = args[++i]; break;
                        case GameServerArgs.LobbyKey: key = args[++i]; break;
                    }
                }
            }

            var hasLobbyArgs = room != null || url != null || key != null;
            if (port == null && !hasLobbyArgs)
            {
                return false;
            }

            if (!ushort.TryParse(port, out var portNumber) || portNumber == 0)
            {
                error = $"{GameServerArgs.Port} 값이 틀렸다: {port}";
            }
            else if (!hasLobbyArgs)
            {
                result = new RoomServerArgs(portNumber, null, null, null);
                return true;
            }
            else if (!Shared.Rooms.RoomCode.TryNormalize(room, out var code))
            {
                error = $"{GameServerArgs.Room} 값이 틀렸다: {room}";
            }
            else if (!LobbyServerAddress.TryNormalize(url, out var lobbyUrl))
            {
                error = $"{GameServerArgs.LobbyUrl} 값이 틀렸다: {url}";
            }
            else if (string.IsNullOrEmpty(key))
            {
                error = $"{GameServerArgs.LobbyKey} 값이 없다.";
            }
            else
            {
                result = new RoomServerArgs(portNumber, code, lobbyUrl, key);
                return true;
            }

            return false;
        }

        public override string ToString()
        {
            // 키는 로그에 남기지 않는다.
            return IsStandalone
                ? $"단독, 포트 {Port} (로비 보고 없음)"
                : $"방 {RoomCode}, 포트 {Port}, 로비 {LobbyUrl}";
        }
    }
}
