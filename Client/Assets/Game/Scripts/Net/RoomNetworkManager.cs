using System;
using Game.Shared.Rooms;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.Net
{
    /// <summary>
    /// 방 서버와 클라의 Mirror 연결을 맡는다. 서버와 클라 양쪽에서 같은 컴포넌트를 쓴다.
    /// <para>
    /// 서버: <see cref="StartRoomServer"/>로 포트를 열고, 접속·씬 열림·끊김을 이벤트로 알린다. 판 흐름은 Game.Server의 RoomMatchServer가 듣고 맡는다.
    /// 실행 인자 읽기와 로비 서버 보고는 Game.Server의 RoomServerHost가 한다.
    /// </para>
    /// <para>
    /// 클라: <see cref="ConnectTo"/>로 로비 서버가 알려 준 방 서버(Host, Port)에 접속한다.
    /// 입장이 받아들여지면(<see cref="RoomAuthenticator"/>) 서버와 같은 게임 씬(onlineScene)을 연다.
    /// 플레이어 오브젝트는 Mirror가 자동으로 만들지 않고 Game.Server의 RoomMatchServer가 판에 넣으면서 만든다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomNetworkManager : NetworkManager
    {
        /// <summary>서버가 열렸다.</summary>
        public event Action ServerStarted;

        /// <summary>클라가 방 서버에 접속했다.</summary>
        public event Action ClientConnected;

        /// <summary>클라 연결이 끊겼다(접속 실패 포함).</summary>
        public event Action ClientDisconnected;

        /// <summary>클라가 마지막으로 접속을 시도한 방.</summary>
        public RoomInfo TargetRoom { get; private set; }

        /// <summary>서버: 게임 씬을 다 열었다. 방을 여는 때다.</summary>
        public event Action ServerSceneOpened;

        /// <summary>서버: 입장한 클라가 게임 씬을 다 열어 오브젝트를 받을 수 있다.</summary>
        public event Action<NetworkConnectionToClient> ServerPlayerReady;

        /// <summary>서버: 클라의 연결이 끊겼다. 그 연결의 오브젝트를 Mirror가 파괴하기 전이다.</summary>
        public event Action<NetworkConnectionToClient> ServerPlayerLeaving;

        // 정원은 입장 확인에서 이유를 알리고 거절한다. Mirror의 제한은 이유 없이 끊으므로 넉넉히 둔다.
        private const int ConnectionLimit = 16;

        // 나가겠다고 알린 뒤 서버가 끊어 주기를 기다리는 시간, 초.
        private const float LeaveTimeout = 1f;

        [Tooltip("판 상태를 보내는 오브젝트의 프리팹(Prefabs/Net/MatchSync). spawnPrefabs에도 있어야 한다.")]
        [SerializeField] private MatchSync matchSyncPrefab;

        private bool leaving;

        // 네트워크가 연 씬이 아직 다 열리지 않았는지. 여는 도중에 연결이 끊겨도 씬은 마저 열리므로 그때도 혼자 하는 판이 시작되지 않게 한다.
        private bool openingScene;

        /// <summary>클라: 마지막 접속이 실패했거나 끝난 이유. 스스로 나갔으면 None. 접속 화면 씬을 다시 열어도 남도록 static이다.</summary>
        public static RoomNotice LastNotice { get; private set; }

        public MatchSync MatchSyncPrefab => matchSyncPrefab;

        /// <summary>입장 확인. 서버는 Admit을 채운다.</summary>
        public RoomAuthenticator Admission { get; private set; }

        /// <summary>서버에 입장한 인원. 입장 확인이 끝나지 않은 연결은 세지 않는다.</summary>
        public int ServerPlayerCount
        {
            get
            {
                var count = 0;
                if (NetworkServer.active)
                {
                    foreach (var conn in NetworkServer.connections.Values)
                    {
                        if (conn.isAuthenticated)
                        {
                            count++;
                        }
                    }
                }

                return count;
            }
        }

        public override void Awake()
        {
            autoCreatePlayer = false;
            maxConnections = ConnectionLimit;
            Admission = gameObject.AddComponent<RoomAuthenticator>();
            Admission.Refused += notice => LastNotice = notice;
            authenticator = Admission;
            SceneManager.sceneLoaded += PrepareScene;
            base.Awake();
            if (singleton != this)
            {
                // 접속을 유지한 채 이 씬을 다시 열면 새로 생긴 쪽을 Mirror가 프레임 끝에 파괴한다.
                // 그 전에 다른 코드가 이것을 찾아 쓰지 않도록 바로 끈다.
                gameObject.SetActive(false);
            }
        }

        public override void OnDestroy()
        {
            SceneManager.sceneLoaded -= PrepareScene;
            base.OnDestroy();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetNotice()
        {
            LastNotice = RoomNotice.None;
        }

        private void PrepareScene(Scene scene, LoadSceneMode mode)
        {
            if (openingScene || NetworkServer.active || NetworkClient.active)
            {
                openingScene = false;
                MatchSceneSetup.Prepare(scene);
            }
        }

        public override void OnServerChangeScene(string newSceneName)
        {
            base.OnServerChangeScene(newSceneName);
            openingScene = true;
        }

        public override void OnClientChangeScene(string newSceneName, SceneOperation sceneOperation, bool customHandling)
        {
            base.OnClientChangeScene(newSceneName, sceneOperation, customHandling);
            openingScene = true;
        }

        /// <summary>
        /// 클라가 플레이어를 만들어 달라는 Mirror의 기본 요청은 받지 않는다. 캐릭터는 판에 넣으면서 RoomMatchServer만 만든다.
        /// 받으면 판에 이어지지 않은 캐릭터가 생긴다.
        /// </summary>
        public override void OnServerAddPlayer(NetworkConnectionToClient conn)
        {
            Debug.LogWarning($"[RoomServer] {conn.connectionId}: 플레이어 생성 요청을 무시한다.");
        }

        /// <summary>이 프로세스를 방 서버로 연다. 클라로 접속 중이면 열지 않는다.</summary>
        public void StartRoomServer(ushort port)
        {
            if (NetworkClient.active)
            {
                Debug.LogWarning("[Room] 클라로 접속 중이라 서버를 열지 않는다.");
                return;
            }

            SetPort(port);
            StartServer();
        }

        /// <summary>로비 서버가 알려 준 방 서버에 접속한다. 이미 연결 중이면 끊고 다시 접속한다.</summary>
        public void ConnectTo(RoomInfo room)
        {
            if (room == null)
            {
                throw new ArgumentNullException(nameof(room));
            }

            if (NetworkServer.active)
            {
                Debug.LogWarning("[Room] 방 서버로 동작 중이라 다른 방에 접속하지 않는다.");
                return;
            }

            if (NetworkClient.active)
            {
                StopClient();
            }

            LastNotice = RoomNotice.None;
            leaving = false;
            TargetRoom = room;
            networkAddress = room.Host;
            SetPort((ushort)room.Port);
            Debug.Log($"[Room] 방 {room.Code} 접속 시도: {room.Host}:{room.Port}");
            StartClient();
        }

        /// <summary>
        /// 클라: 방에서 스스로 나간다. 서버에 알리고 서버가 끊기를 기다린다. 알리지 않고 끊으면 방장이 나간 것과 끊긴 것을 서버가 구분하지 못한다.
        /// </summary>
        public void Leave()
        {
            if (leaving || !NetworkClient.active)
            {
                return;
            }

            leaving = true;
            if (!NetworkClient.isConnected || !NetworkClient.connection.isAuthenticated)
            {
                StopClient();
                return;
            }

            NetworkClient.Send(new LeaveRoomMessage());
            Invoke(nameof(StopLeavingClient), LeaveTimeout);
        }

        private void StopLeavingClient()
        {
            if (leaving && NetworkClient.active)
            {
                StopClient();
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ServerStarted?.Invoke();
        }

        public override void OnServerConnect(NetworkConnectionToClient conn)
        {
            base.OnServerConnect(conn);
            Debug.Log($"[RoomServer] 접속: {conn.connectionId}, 인원 {ServerPlayerCount}");
        }

        public override void OnServerSceneChanged(string sceneName)
        {
            base.OnServerSceneChanged(sceneName);
            ServerSceneOpened?.Invoke();
        }

        public override void OnServerReady(NetworkConnectionToClient conn)
        {
            base.OnServerReady(conn);
            ServerPlayerReady?.Invoke(conn);
        }

        public override void OnServerDisconnect(NetworkConnectionToClient conn)
        {
            ServerPlayerLeaving?.Invoke(conn);
            base.OnServerDisconnect(conn);
            // Mirror는 이 호출 전에 끊긴 연결을 connections에서 뺀다.
            Debug.Log($"[RoomServer] 끊김: {conn.connectionId}, 인원 {ServerPlayerCount}");
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            NetworkClient.RegisterHandler<RoomClosedMessage>(OnRoomClosed);
        }

        private void OnRoomClosed(RoomClosedMessage message)
        {
            if (!leaving)
            {
                LastNotice = message.Reason;
            }

            StopClient();
        }

        public override void OnClientConnect()
        {
            base.OnClientConnect();
            Debug.Log($"[Room] 방 {TargetRoom?.Code} 접속 완료");
            ClientConnected?.Invoke();
        }

        public override void OnClientDisconnect()
        {
            base.OnClientDisconnect();
            CancelInvoke(nameof(StopLeavingClient));
            if (!leaving && LastNotice == RoomNotice.None)
            {
                LastNotice = RoomNotice.ConnectionLost;
            }

            leaving = false;
            Debug.Log($"[Room] 방 {TargetRoom?.Code} 연결 끊김");
            ClientDisconnected?.Invoke();
        }

        private void SetPort(ushort port)
        {
            if (transport is PortTransport portTransport)
            {
                portTransport.Port = port;
            }
            else
            {
                Debug.LogError($"[Room] {transport?.GetType().Name}는 포트를 바꿀 수 없는 전송 계층이다.");
            }
        }
    }
}
