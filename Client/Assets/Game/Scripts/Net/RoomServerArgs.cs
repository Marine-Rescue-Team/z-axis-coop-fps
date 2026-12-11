using System;
using Game.Lobby;
using Game.Shared.GameServer;
using Game.Shared.Rooms;

namespace Game.Net
{
    /// <summary>
    /// 로비 서버가 방 서버를 띄울 때 넘기는 실행 인자(<see cref="GameServerArgs"/>).
    /// 네 인자가 모두 맞으면 이 프로세스는 방 서버로 동작한다.
    /// </summary>
    public sealed class RoomServerArgs
    {
        private RoomServerArgs(ushort port, string roomCode, string lobbyUrl, string lobbyKey)
        {
            Port = port;
            RoomCode = roomCode;
            LobbyUrl = lobbyUrl;
            LobbyKey = lobbyKey;
        }

        /// <summary>Mirror가 받을 포트.</summary>
        public ushort Port { get; }

        public string RoomCode { get; }

        /// <summary>끝에 '/'가 없는 로비 서버 주소.</summary>
        public string LobbyUrl { get; }

        /// <summary>상태 보고에 붙이는 방별 키.</summary>
        public string LobbyKey { get; }

        /// <summary>
        /// 인자를 읽는다. 방 서버 인자가 하나도 없으면 false와 error null(일반 클라 실행).
        /// 일부만 있거나 값이 틀리면 false와 이유(error).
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

            if (port == null && room == null && url == null && key == null)
            {
                return false;
            }

            if (!ushort.TryParse(port, out var portNumber) || portNumber == 0)
            {
                error = $"{GameServerArgs.Port} 값이 틀렸다: {port}";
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
            return $"방 {RoomCode}, 포트 {Port}, 로비 {LobbyUrl}";
        }
    }
}
