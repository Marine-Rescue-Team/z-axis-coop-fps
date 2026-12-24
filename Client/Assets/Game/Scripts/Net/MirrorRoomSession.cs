using System;
using System.Collections.Generic;
using Game.Shared.Rooms;
using Mirror;
using UnityEngine;

namespace Game.Net
{
    /// <summary>
    /// <see cref="RoomNetworkManager"/>로 실제 방 서버에 접속하는 <see cref="IRoomSession"/>.
    /// 지금은 접속, 취소, 나가기, 끊김까지 된다. 명단과 방장, 시작 요청은 서버의 판 흐름(#189)이 정한 형식으로 이 클래스에 잇는다.
    /// 그 전까지 <see cref="Members"/>는 null이고 화면은 "접속됨"만 보여 준다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RoomNetworkManager))]
    public sealed class MirrorRoomSession : MonoBehaviour, IRoomSession
    {
        private RoomNetworkManager network;

        public RoomSessionState State { get; private set; }

        public RoomSessionEnd LastEnd { get; private set; }

        public IReadOnlyList<RoomMember> Members => null;

        public int Capacity => network.maxConnections;

        public event Action Changed;

        private void Awake()
        {
            network = GetComponent<RoomNetworkManager>();
            network.ClientConnected += OnConnected;
            network.ClientDisconnected += OnDisconnected;
        }

        private void OnDestroy()
        {
            network.ClientConnected -= OnConnected;
            network.ClientDisconnected -= OnDisconnected;
        }

        public void Connect(string host, ushort port)
        {
            if (State != RoomSessionState.Offline)
            {
                return;
            }

            Set(RoomSessionState.Connecting, RoomSessionEnd.None);
            try
            {
                network.ConnectTo(new RoomInfo { Code = string.Empty, Host = host, Port = port });
            }
            catch (Exception e)
            {
                // 전송 계층은 쓸 수 없는 주소(예: 0.0.0.0)에서 끊김을 알리지 않고 예외를 낸다.
                Debug.LogWarning($"[Room] 접속을 시작하지 못했다: {e.Message}");
                network.StopClient();
            }

            // 접속을 시작하지 못했는데 끊김 알림도 없었으면 "접속 중"에 머물지 않게 여기서 끝낸다.
            if (State == RoomSessionState.Connecting && !NetworkClient.active)
            {
                Set(RoomSessionState.Offline, RoomSessionEnd.CouldNotConnect);
            }
        }

        public void Leave()
        {
            if (State == RoomSessionState.Offline)
            {
                return;
            }

            // 먼저 Offline으로 바꾼다. StopClient가 부르는 ClientDisconnected를 끊김으로 알리지 않는다.
            Set(RoomSessionState.Offline, RoomSessionEnd.None);
            network.StopClient();
        }

        public void RequestStart()
        {
            // 서버가 받을 요청이 아직 없다(#189). 명단이 null이라 화면은 시작 버튼을 보이지 않는다.
            Debug.LogWarning("[Room] 시작 요청은 서버의 판 흐름(#189)이 들어온 뒤에 보낼 수 있다.");
        }

        private void OnConnected()
        {
            if (State == RoomSessionState.Connecting)
            {
                Set(RoomSessionState.InRoom, RoomSessionEnd.None);
            }
        }

        private void OnDisconnected()
        {
            if (State != RoomSessionState.Offline)
            {
                Set(RoomSessionState.Offline, State == RoomSessionState.InRoom
                    ? RoomSessionEnd.ConnectionLost
                    : RoomSessionEnd.CouldNotConnect);
            }
        }

        private void Set(RoomSessionState state, RoomSessionEnd end)
        {
            State = state;
            LastEnd = end;
            Changed?.Invoke();
        }
    }
}
