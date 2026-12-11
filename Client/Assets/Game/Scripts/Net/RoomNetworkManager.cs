using System;
using Game.Shared.Rooms;
using Mirror;
using UnityEngine;

namespace Game.Net
{
    /// <summary>
    /// 방 서버와 클라의 Mirror 연결을 맡는다.
    /// <para>
    /// 방 서버: 실행 인자(<see cref="RoomServerArgs"/>)가 있으면 그 포트로 서버를 열고, 로비 서버에 상태를 보고한다.
    /// 첫 보고는 서버가 열린 뒤 Waiting(0명). 접속·끊김마다 인원을 보고한다.
    /// </para>
    /// <para>
    /// 클라: <see cref="ConnectTo"/>로 로비 서버가 알려 준 방 서버(Host, Port)에 접속한다.
    /// 아직 플레이어 오브젝트는 만들지 않는다(autoCreatePlayer 끔). 판 흐름과 동기화는 #85 7절의 다음 작업이다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomNetworkManager : NetworkManager
    {
        private LobbyStatusReporter reporter;

        /// <summary>클라가 방 서버에 접속했다.</summary>
        public event Action ClientConnected;

        /// <summary>클라 연결이 끊겼다(접속 실패 포함).</summary>
        public event Action ClientDisconnected;

        /// <summary>이 프로세스가 방 서버로 동작 중이면 그 인자.</summary>
        public RoomServerArgs ServerArgs { get; private set; }

        /// <summary>클라가 마지막으로 접속을 시도한 방.</summary>
        public RoomInfo TargetRoom { get; private set; }

        public override void Awake()
        {
            autoCreatePlayer = false;
            base.Awake();
        }

        public override void Start()
        {
            base.Start();
            if (!RoomServerArgs.TryParse(Environment.GetCommandLineArgs(), out var args, out var error))
            {
                if (error != null)
                {
                    Debug.LogError("[RoomServer] 실행 인자가 틀려 종료한다: " + error);
                    Application.Quit(2);
                }

                return;
            }

            ServerArgs = args;
            SetPort(args.Port);
            Debug.Log("[RoomServer] 시작: " + args);
            reporter = new LobbyStatusReporter(args);
            StartServer();
        }

        public override void Update()
        {
            base.Update();
            reporter?.Tick(Time.realtimeSinceStartup);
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
            reporter?.Set(RoomState.Waiting, 0);
        }

        public override void OnServerConnect(NetworkConnectionToClient conn)
        {
            base.OnServerConnect(conn);
            Debug.Log($"[RoomServer] 접속: {conn.connectionId}, 인원 {NetworkServer.connections.Count}");
            ReportPlayerCount();
        }

        public override void OnServerDisconnect(NetworkConnectionToClient conn)
        {
            base.OnServerDisconnect(conn);
            // Mirror는 이 호출 전에 끊긴 연결을 connections에서 뺀다.
            Debug.Log($"[RoomServer] 끊김: {conn.connectionId}, 인원 {NetworkServer.connections.Count}");
            ReportPlayerCount();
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

        public override void OnApplicationQuit()
        {
            reporter?.SendEnded();
            base.OnApplicationQuit();
        }

        private void ReportPlayerCount()
        {
            reporter?.Set(RoomState.Waiting, NetworkServer.connections.Count);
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
