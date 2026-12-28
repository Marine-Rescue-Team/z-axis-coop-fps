using System;
using Game.Lobby;
using Game.Net;
using Game.Shared.Rooms;
using Mirror;
using UnityEngine;

namespace Game.Dev.Lobby
{
    /// <summary>
    /// 로비 서버와 방 서버 연결을 확인하는 개발용 임시 화면. 실제 로비 화면이 생기면 지운다.
    /// <list type="bullet">
    /// <item>로비 서버: 주소를 입력해 바꾸고, 방 만들기·방 코드 입장·빠른 참가로 받은 방 서버에 Mirror로 접속한다.</item>
    /// <item>방 서버 직접 접속: 로비 없이 주소와 포트를 입력해 접속한다(Server/scripts/start-room-server.bat).</item>
    /// </list>
    /// 방 서버로 실행된 프로세스에서는 그리지 않는다.
    /// 실행 인자 <c>-connect 주소:포트</c>를 주면 켜자마자 한 번 직접 접속한다(여러 명 접속을 빌드로 확인할 때).
    /// </summary>
    [RequireComponent(typeof(RoomFinder))]
    public sealed class LobbyDevPanel : MonoBehaviour
    {
        private const string DefaultDirectHost = "127.0.0.1";
        private const string DefaultDirectPort = "7777";

        private const string ConnectArg = "-connect";

        // 방에서 나와 이 씬이 다시 열렸을 때 또 접속하지 않게 한다.
        private static bool connectArgUsed;

        private RoomFinder lobby;
        private RoomNetworkManager network;
        private string lobbyUrlInput;
        private string lobbyUrlError;
        private string codeInput = string.Empty;
        private string directHostInput = DefaultDirectHost;
        private string directPortInput = DefaultDirectPort;
        private string directError;

        private void Awake()
        {
            lobby = GetComponent<RoomFinder>();
            network = FindAnyObjectByType<RoomNetworkManager>();
        }

        private void Start()
        {
            // RoomFinder.Awake가 실행 인자(-lobbyUrl)까지 반영한 뒤의 주소로 채운다.
            lobbyUrlInput = lobby.ServerUrl;
            ConnectFromArgs(Environment.GetCommandLineArgs());
        }

        private void ConnectFromArgs(string[] args)
        {
            var index = Array.IndexOf(args, ConnectArg);
            if (connectArgUsed || index < 0 || index + 1 >= args.Length)
            {
                return;
            }

            connectArgUsed = true;
            var address = args[index + 1];
            var split = address.LastIndexOf(':');
            directError = TryParseDirect(split < 0 ? address : address.Substring(0, split),
                split < 0 ? DefaultDirectPort : address.Substring(split + 1), out var room);
            if (directError == null)
            {
                network.ConnectTo(room);
            }
            else
            {
                Debug.LogError($"[Room] {ConnectArg} {address}: {directError}");
            }
        }

#if !UNITY_SERVER || UNITY_EDITOR
        // 서버 빌드는 IMGUI 모듈이 빠져 OnGUI가 불리지 않고 경고만 남는다.
        private void OnGUI()
        {
            if (NetworkServer.active)
            {
                return;
            }

            GUILayout.BeginArea(new Rect(16, 16, 420, 600), GUI.skin.box);
            DrawLobby();
            GUILayout.Space(12);
            DrawDirect();
            GUILayout.Space(12);
            DrawConnection();
            GUILayout.EndArea();
        }

        private void DrawLobby()
        {
            GUILayout.Label("로비 서버");
            GUILayout.BeginHorizontal();
            GUILayout.Label("주소", GUILayout.Width(40));
            lobbyUrlInput = GUILayout.TextField(lobbyUrlInput ?? string.Empty, 128);
            if (GUILayout.Button("적용", GUILayout.Width(60)))
            {
                lobbyUrlError = lobby.UseServerUrl(lobbyUrlInput) ? null : "http:// 또는 https:// 로 시작하는 주소를 넣는다.";
                if (lobbyUrlError == null)
                {
                    lobbyUrlInput = lobby.ServerUrl;
                }
            }

            GUILayout.EndHorizontal();
            if (lobbyUrlError != null)
            {
                GUILayout.Label(lobbyUrlError);
            }

            GUILayout.Label("지금 쓰는 주소: " + lobby.ServerUrl);

            GUI.enabled = !lobby.IsBusy;
            if (GUILayout.Button("방 만들기"))
            {
                lobby.CreateRoom();
            }

            GUILayout.BeginHorizontal();
            codeInput = GUILayout.TextField(codeInput, 8, GUILayout.Width(120));
            if (GUILayout.Button("코드로 입장"))
            {
                lobby.JoinByCode(codeInput);
            }

            GUILayout.EndHorizontal();
            if (GUILayout.Button("빠른 참가"))
            {
                lobby.QuickMatch();
            }

            GUI.enabled = lobby.IsBusy;
            if (GUILayout.Button("취소"))
            {
                lobby.Cancel();
            }

            GUI.enabled = true;
            GUILayout.Label(Describe());
        }

        private void DrawDirect()
        {
            GUILayout.Label("방 서버 직접 접속 (로비 없이)");
            GUILayout.BeginHorizontal();
            GUILayout.Label("주소", GUILayout.Width(40));
            directHostInput = GUILayout.TextField(directHostInput, 64);
            GUILayout.Label("포트", GUILayout.Width(40));
            directPortInput = GUILayout.TextField(directPortInput, 5, GUILayout.Width(60));
            if (GUILayout.Button("접속", GUILayout.Width(60)))
            {
                directError = TryParseDirect(directHostInput, directPortInput, out var room);
                if (directError == null)
                {
                    network.ConnectTo(room);
                }
            }

            GUILayout.EndHorizontal();
            if (directError != null)
            {
                GUILayout.Label(directError);
            }
        }

        private void DrawConnection()
        {
            GUILayout.Label("방 서버 접속: " + DescribeConnection());
            if (!NetworkClient.active && RoomNetworkManager.LastNotice != RoomNotice.None)
            {
                GUILayout.Label("이유: " + DescribeNotice(RoomNetworkManager.LastNotice));
            }

            if (NetworkClient.active && GUILayout.Button("방에서 나가기"))
            {
                network.Leave();
            }
        }
#endif

        /// <summary>직접 접속 입력을 읽는다. 맞으면 null과 접속할 방, 틀리면 화면에 보일 이유.</summary>
        private string TryParseDirect(string host, string port, out RoomInfo room)
        {
            room = null;
            if (network == null)
            {
                return "장면에 RoomNetworkManager가 없다.";
            }

            host = host?.Trim();
            if (string.IsNullOrEmpty(host))
            {
                return "방 서버 주소(IP 또는 호스트 이름)를 넣는다.";
            }

            if (!ushort.TryParse(port?.Trim(), out var portNumber) || portNumber == 0)
            {
                return "포트는 1~65535 사이의 숫자다.";
            }

            room = new RoomInfo { Code = string.Empty, Host = host, Port = portNumber };
            return null;
        }

        private string Describe()
        {
            switch (lobby.Current)
            {
                case RoomFinder.Status.Busy:
                    return "요청 중… (방 서버가 뜰 때까지 기다릴 수 있음)";
                case RoomFinder.Status.Found:
                    var room = lobby.Room;
                    return $"방 코드: {room.Code}\n방 서버: {room.Host}:{room.Port}\n"
                           + $"상태: {room.State}, 인원 {room.PlayerCount}/{room.MaxPlayers}";
                case RoomFinder.Status.Failed:
                    return $"실패: {lobby.ErrorText}\n({lobby.Error})";
                default:
                    return "대기";
            }
        }

        private static string DescribeNotice(RoomNotice notice)
        {
            switch (notice)
            {
                case RoomNotice.VersionMismatch: return "서버와 버전이 다르다.";
                case RoomNotice.RoomFull: return "방이 가득 찼다.";
                case RoomNotice.AlreadyStarted: return "판이 이미 시작했다.";
                case RoomNotice.NotReady: return "방 서버가 아직 준비되지 않았다.";
                case RoomNotice.HostLeft: return "방장이 나가 방이 끝났다.";
                default: return "연결이 끊겼거나 접속하지 못했다.";
            }
        }

        private string DescribeConnection()
        {
            if (network == null)
            {
                return "RoomNetworkManager 없음";
            }

            var target = network.TargetRoom;
            var where = target == null ? network.networkAddress : $"{target.Host}:{target.Port}";
            var how = string.IsNullOrEmpty(target?.Code) ? "직접 접속" : $"방 {target.Code}";
            if (NetworkClient.isConnected)
            {
                return $"연결됨 ({where}, {how})";
            }

            return NetworkClient.active ? $"연결 중… ({where})" : "연결 안 됨";
        }
    }
}
