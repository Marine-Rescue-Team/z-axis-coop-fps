using System;
using Game.Shared.Rooms;
using Mirror;
using UnityEngine;

namespace Game.Net
{
    /// <summary>
    /// 방 서버와 클라의 Mirror 연결을 맡는다. 서버와 클라 양쪽에서 같은 컴포넌트를 쓴다.
    /// <para>
    /// 서버: <see cref="StartRoomServer"/>로 포트를 열고, 인원이 바뀌면 <see cref="ServerPlayerCountChanged"/>를 알린다.
    /// 실행 인자 읽기와 로비 서버 보고는 Game.Server의 RoomServerHost가 한다.
    /// </para>
    /// <para>
    /// 클라: <see cref="ConnectTo"/>로 로비 서버가 알려 준 방 서버(Host, Port)에 접속한다.
    /// 아직 플레이어 오브젝트는 만들지 않는다(autoCreatePlayer 끔). 판 흐름은 #189에서 한다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomNetworkManager : NetworkManager
    {
        /// <summary>서버가 열렸다.</summary>
        public event Action ServerStarted;

        /// <summary>서버의 접속 인원이 바뀌었다. 인자는 지금 인원.</summary>
        public event Action<int> ServerPlayerCountChanged;

        /// <summary>클라가 방 서버에 접속했다.</summary>
        public event Action ClientConnected;

        /// <summary>클라 연결이 끊겼다(접속 실패 포함).</summary>
        public event Action ClientDisconnected;

        /// <summary>클라가 마지막으로 접속을 시도한 방.</summary>
        public RoomInfo TargetRoom { get; private set; }

        /// <summary>서버에 접속한 인원.</summary>
        public int ServerPlayerCount => NetworkServer.active ? NetworkServer.connections.Count : 0;

        public override void Awake()
        {
            autoCreatePlayer = false;
            base.Awake();
            if (singleton != this)
            {
                // 접속을 유지한 채 이 씬을 다시 열면 새로 생긴 쪽을 Mirror가 프레임 끝에 파괴한다.
                // 그 전에 다른 코드가 이것을 찾아 쓰지 않도록 바로 끈다.
                gameObject.SetActive(false);
            }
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

            TargetRoom = room;
            networkAddress = room.Host;
            SetPort((ushort)room.Port);
            Debug.Log($"[Room] 방 {room.Code} 접속 시도: {room.Host}:{room.Port}");
            StartClient();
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
            ServerPlayerCountChanged?.Invoke(ServerPlayerCount);
        }

        public override void OnServerDisconnect(NetworkConnectionToClient conn)
        {
            base.OnServerDisconnect(conn);
            // Mirror는 이 호출 전에 끊긴 연결을 connections에서 뺀다.
            Debug.Log($"[RoomServer] 끊김: {conn.connectionId}, 인원 {ServerPlayerCount}");
            ServerPlayerCountChanged?.Invoke(ServerPlayerCount);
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
