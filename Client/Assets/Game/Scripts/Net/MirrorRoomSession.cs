using System;
using System.Collections.Generic;
using Game.Core;
using Game.Shared.Rooms;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.Net
{
    /// <summary>
    /// <see cref="RoomNetworkManager"/>로 실제 방 서버에 접속하는 <see cref="IRoomSession"/>.
    /// 입장하면 Mirror가 게임 씬을 열고 거기서 시작을 기다린다. 명단은 서버가 만든 캐릭터(<see cref="RoomPlayer"/>)로,
    /// 방장과 판 상태는 <see cref="MatchSync"/>로 안다. 서버는 이름을 보내지 않으므로 방장을 앞에 두고 번호를 붙인다.
    /// 연결이 끝나면 Mirror가 접속 씬(offlineScene)을 다시 열고 이 오브젝트는 새것으로 바뀐다. 끝난 이유는 LastNotice로 이어받는다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RoomNetworkManager))]
    public sealed class MirrorRoomSession : MonoBehaviour, IRoomSession
    {
        private RoomNetworkManager network;
        private readonly List<uint> memberIds = new List<uint>();
        private readonly List<uint> latestIds = new List<uint>();
        private uint memberHost;
        private bool single;

        // 연결이 끝나 접속 씬을 다시 여는 중. 이 오브젝트는 곧 사라지므로 새 접속을 받지 않는다.
        private bool replaced;

        // 씬을 여는 도중에 연결이 끝났다. 이때는 Mirror가 접속 씬으로 돌아가지 않으므로 다 열린 뒤 여기서 돌아간다.
        private bool returnAfterLoad;

        public RoomSessionState State { get; private set; }

        public RoomSessionEnd LastEnd { get; private set; }

        public IReadOnlyList<RoomMember> Members { get; private set; }

        public int Capacity => single ? 1 : PlayerCountScaling.FullPlayerCount;

        public string RoomCode => network.TargetRoom?.Code ?? string.Empty;

        // 서버의 캐릭터 선택은 #367에서 만든다. 그때 이 값과 PickHero, Members의 Hero를 서버 값으로 채운다.
        public bool CanPickHero => false;

        public event Action Changed;

        private void Awake()
        {
            network = GetComponent<RoomNetworkManager>();
            network.ClientConnected += OnConnected;
            network.ClientDisconnected += OnDisconnected;
            LastEnd = Describe(RoomNetworkManager.LastNotice, true);
        }

        private void OnDestroy()
        {
            network.ClientConnected -= OnConnected;
            network.ClientDisconnected -= OnDisconnected;
        }

        private void Update()
        {
            if (returnAfterLoad)
            {
                ReturnWhenLoaded();
                return;
            }

            var sync = MatchSync.Current;
            if (sync == null || (State != RoomSessionState.InRoom && State != RoomSessionState.InMatch))
            {
                return;
            }

            if (sync.State != MatchState.Waiting)
            {
                if (State != RoomSessionState.InMatch)
                {
                    Set(RoomSessionState.InMatch, RoomSessionEnd.None);
                }

                return;
            }

            UpdateMembers(sync.HostNetId);
        }

        public void Connect(string host, ushort port, string roomCode = "", bool single = false)
        {
            if (State != RoomSessionState.Offline || replaced)
            {
                return;
            }

            this.single = single;
            Set(RoomSessionState.Connecting, RoomSessionEnd.None);
            try
            {
                network.ConnectTo(new RoomInfo { Code = roomCode, Host = host, Port = port });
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
            if (State == RoomSessionState.Connecting)
            {
                // 먼저 Offline으로 바꾼다. 취소하면서 생기는 ClientDisconnected를 끊김으로 알리지 않는다.
                Set(RoomSessionState.Offline, RoomSessionEnd.None);
            }

            // 방 안에서는 서버가 끊어 줄 때까지(최대 1초) 상태가 그대로다.
            network.Leave();
        }

        public void PickHero(RoomHero hero)
        {
        }

        public void RequestStart()
        {
            if (MatchSync.Current != null)
            {
                MatchSync.Current.RequestStart();
            }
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
            if (State == RoomSessionState.Offline)
            {
                return;
            }

            var wasInside = State != RoomSessionState.Connecting;
            if (wasInside && !string.IsNullOrEmpty(network.offlineScene))
            {
                returnAfterLoad = NetworkManager.loadingSceneAsync != null;
                replaced = returnAfterLoad || !Utils.IsSceneActive(network.offlineScene);
            }

            Set(RoomSessionState.Offline, Describe(RoomNetworkManager.LastNotice, wasInside));
        }

        private void ReturnWhenLoaded()
        {
            if (NetworkManager.loadingSceneAsync != null)
            {
                return;
            }

            // Mirror가 돌아갈 때처럼 DontDestroyOnLoad에서 꺼내, 접속 씬의 새 오브젝트로 바뀌게 한다.
            returnAfterLoad = false;
            SceneManager.MoveGameObjectToScene(gameObject, SceneManager.GetActiveScene());
            SceneManager.LoadScene(network.offlineScene);
        }

        private void UpdateMembers(uint host)
        {
            latestIds.Clear();
            foreach (var identity in NetworkClient.spawned.Values)
            {
                if (identity != null && identity.TryGetComponent<RoomPlayer>(out _))
                {
                    latestIds.Add(identity.netId);
                }
            }

            SortMembers(latestIds, host);
            if (Members != null && memberHost == host && SameIds())
            {
                return;
            }

            memberHost = host;
            memberIds.Clear();
            memberIds.AddRange(latestIds);
            var me = NetworkClient.localPlayer != null ? NetworkClient.localPlayer.netId : 0;
            Members = Describe(memberIds, host, me);
            Changed?.Invoke();
        }

        /// <summary>모든 PC에서 같은 순서가 되게 방장, 그다음은 들어온 순서로 둔다.</summary>
        internal static void SortMembers(List<uint> ids, uint host)
        {
            ids.Sort((a, b) => a == b ? 0 : a == host ? -1 : b == host ? 1 : a.CompareTo(b));
        }

        internal static RoomMember[] Describe(IReadOnlyList<uint> ids, uint host, uint me)
        {
            var members = new RoomMember[ids.Count];
            for (var i = 0; i < members.Length; i++)
            {
                members[i] = new RoomMember($"플레이어 {i + 1}", ids[i] == host, ids[i] == me);
            }

            return members;
        }

        private bool SameIds()
        {
            if (memberIds.Count != latestIds.Count)
            {
                return false;
            }

            for (var i = 0; i < memberIds.Count; i++)
            {
                if (memberIds[i] != latestIds[i])
                {
                    return false;
                }
            }

            return true;
        }

        private static RoomSessionEnd Describe(RoomNotice notice, bool wasInside)
        {
            switch (notice)
            {
                case RoomNotice.None: return RoomSessionEnd.None;
                case RoomNotice.VersionMismatch: return RoomSessionEnd.VersionMismatch;
                case RoomNotice.RoomFull: return RoomSessionEnd.RoomFull;
                case RoomNotice.AlreadyStarted: return RoomSessionEnd.AlreadyStarted;
                case RoomNotice.NotReady: return RoomSessionEnd.NotReady;
                case RoomNotice.HostLeft: return RoomSessionEnd.HostLeft;
                default: return wasInside ? RoomSessionEnd.ConnectionLost : RoomSessionEnd.CouldNotConnect;
            }
        }

        private void Set(RoomSessionState state, RoomSessionEnd end)
        {
            State = state;
            LastEnd = end;
            if (state != RoomSessionState.InRoom)
            {
                Members = null;
            }

            Changed?.Invoke();
        }
    }
}
