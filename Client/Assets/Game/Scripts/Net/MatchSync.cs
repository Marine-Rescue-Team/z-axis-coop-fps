using Game.Core;
using Game.Runtime;
using Mirror;

namespace Game.Net
{
    /// <summary>
    /// 서버의 판 상태(진행, 종료 이유, 인원, 방장)를 모든 클라에 보낸다. 서버(RoomMatchServer)가 방을 열 때 하나 만든다.
    /// 클라에서는 HUD와 결과 화면이 읽는 자리(MatchViews.Match, MatchViews.Requests)를 채운다. 클라의 MatchRunner는 판을 만들지 않는다.
    /// </summary>
    public sealed class MatchSync : NetworkBehaviour, IMatchStateView, IMatchRequests
    {
        [SyncVar] private MatchState state;
        [SyncVar] private MatchEndReason endReason;
        [SyncVar] private int playerCount;
        [SyncVar] private uint hostNetId;

        /// <summary>클라가 지금 들어가 있는 방의 판 상태. 없으면 null.</summary>
        public static MatchSync Current { get; private set; }

        public MatchState State => state;

        public MatchEndReason EndReason => endReason;

        public bool IsEnded => state == MatchState.Won || state == MatchState.Lost;

        /// <summary>지금 접속해 있는 인원. 끊긴 사람은 세지 않는다.</summary>
        public int PlayerCount => playerCount;

        /// <summary>방장 캐릭터의 netId. 방장이 없으면(끊김 포함) 0.</summary>
        public uint HostNetId => hostNetId;

        /// <summary>클라: 내가 방장인지. 시작과 재시작은 방장만 할 수 있다.</summary>
        public bool IsLocalHost => hostNetId != 0 && NetworkClient.localPlayer != null && NetworkClient.localPlayer.netId == hostNetId;

        /// <summary>클라: 지금 시작을 요청할 수 있는지.</summary>
        public bool CanStart => IsLocalHost && state == MatchState.Waiting;

        public bool CanRestart => IsLocalHost && state == MatchState.Lost;

        public bool CanLeaveToMain => NetworkClient.active;

        /// <summary>서버: 보낼 값을 바꾼다. 바뀐 값만 전송된다.</summary>
        [Server]
        public void Set(MatchState newState, MatchEndReason newEndReason, int newPlayerCount, uint newHostNetId)
        {
            state = newState;
            endReason = newEndReason;
            playerCount = newPlayerCount;
            hostNetId = newHostNetId;
        }

        /// <summary>클라: 시작을 요청한다. CanStart가 false면 아무 일도 하지 않는다. 권한은 서버가 다시 확인한다.</summary>
        public void RequestStart()
        {
            if (CanStart)
            {
                NetworkClient.Send(new StartMatchMessage());
            }
        }

        public void RequestRestart()
        {
            if (CanRestart)
            {
                NetworkClient.Send(new RestartMatchMessage());
            }
        }

        public void RequestLeaveToMain()
        {
            if (NetworkManager.singleton is RoomNetworkManager network)
            {
                network.Leave();
            }
        }

        public override void OnStartClient()
        {
            Current = this;
            MatchViews.Match = this;
            MatchViews.Requests = this;
        }

        public override void OnStopClient()
        {
            Clear();
        }

        private void OnDestroy()
        {
            Clear();
        }

        private void Clear()
        {
            if (ReferenceEquals(Current, this))
            {
                Current = null;
            }

            if (ReferenceEquals(MatchViews.Match, this))
            {
                MatchViews.Match = null;
            }

            if (ReferenceEquals(MatchViews.Requests, this))
            {
                MatchViews.Requests = null;
            }
        }
    }
}
