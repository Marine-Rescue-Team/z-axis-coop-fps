using System;
using System.Collections;
using System.Collections.Generic;
using Game.Core;
using Game.MatchFlow;
using Game.Net;
using Game.Shared.Rooms;
using Mirror;
using UnityEngine;

namespace Game.Server
{
    /// <summary>
    /// 방 하나의 판 흐름을 서버에서 맡는다(#189). 게임 씬이 열리면 대기 중인 판을 열고, 들어온 사람마다 캐릭터를 만들어 판에 넣고,
    /// 방장의 요청으로 시작하고 재시작한다. 판의 규칙은 MatchRunner와 코어가, 방의 규칙은 <see cref="RoomRoster"/>가 정한다.
    /// 시작 전에 나간 사람은 판에서 빼고, 시작한 뒤에 끊긴 사람의 캐릭터는 판에 남긴다(#297).
    /// </summary>
    [RequireComponent(typeof(RoomNetworkManager))]
    public sealed class RoomMatchServer : MonoBehaviour
    {
        // 방이 끝났다는 알림이 도착할 시간, 초.
        private const float CloseDelay = 1f;

        // 입장한 뒤 게임 씬을 다 열기까지 기다리는 시간, 초. 여는 중인 사람이 있으면 시작할 수 없으므로 끝없이 기다리지 않는다.
        private const double LoadTimeout = 60;

        private readonly RoomRoster roster = new RoomRoster();
        private readonly Dictionary<int, RoomPlayer> players = new Dictionary<int, RoomPlayer>();
        private readonly HashSet<int> leaving = new HashSet<int>();

        // 입장했지만 아직 씬을 여는 중인 연결과 입장한 시각.
        private readonly Dictionary<int, double> loading = new Dictionary<int, double>();
        private RoomNetworkManager network;
        private MatchRunner runner;
        private MatchSync sync;
        private bool closing;

        /// <summary>방이 끝났고 남은 연결도 모두 끊었다.</summary>
        public event Action Closed;

        /// <summary>로비 서버에 보고할 방 상태. 방을 열기 전에는 Starting.</summary>
        public RoomState State
        {
            get
            {
                if (closing)
                {
                    return RoomState.Ended;
                }

                if (runner == null)
                {
                    return RoomState.Starting;
                }

                return runner.Current != null ? RoomState.InProgress : RoomState.Waiting;
            }
        }

        private bool Started => runner != null && runner.Current != null;

        private void Awake()
        {
            network = GetComponent<RoomNetworkManager>();
            network.Admission.Admit = Admit;
            network.ServerStarted += OnServerStarted;
            network.ServerSceneOpened += OnSceneOpened;
            network.ServerPlayerReady += OnPlayerReady;
            network.ServerPlayerLeaving += OnPlayerLeaving;
        }

        private void OnDestroy()
        {
            network.Admission.Admit = null;
            network.ServerStarted -= OnServerStarted;
            network.ServerSceneOpened -= OnSceneOpened;
            network.ServerPlayerReady -= OnPlayerReady;
            network.ServerPlayerLeaving -= OnPlayerLeaving;
        }

        private void LateUpdate()
        {
            if (runner == null || sync == null || closing)
            {
                return;
            }

            if (roster.IsHostGraceOver(Time.realtimeSinceStartupAsDouble))
            {
                Close(RoomNotice.HostLeft);
                return;
            }

            DropStuckLoaders();
            Publish();
        }

        private void DropStuckLoaders()
        {
            foreach (var pair in loading)
            {
                if (Time.realtimeSinceStartupAsDouble - pair.Value < LoadTimeout)
                {
                    continue;
                }

                Debug.LogWarning($"[RoomServer] {pair.Key}: {LoadTimeout:0}초 안에 씬을 열지 못해 끊는다.");
                loading.Remove(pair.Key);
                if (NetworkServer.connections.TryGetValue(pair.Key, out var conn))
                {
                    conn.Disconnect();
                }

                // 목록이 바뀌었으므로 나머지는 다음 프레임에 본다.
                return;
            }
        }

        /// <summary>끝난 방을 버리고 새 방을 연다. 게임 씬을 다시 열어 모두 처음 상태로 되돌린다.</summary>
        public void Reopen()
        {
            network.ServerChangeScene(network.onlineScene);
        }

        private void OnServerStarted()
        {
            NetworkServer.RegisterHandler<StartMatchMessage>(OnStartRequested);
            NetworkServer.RegisterHandler<RestartMatchMessage>(OnRestartRequested);
            NetworkServer.RegisterHandler<LeaveRoomMessage>(OnLeaveRequested);
        }

        private void OnSceneOpened()
        {
            roster.Clear();
            players.Clear();
            leaving.Clear();
            loading.Clear();
            closing = false;
            runner = FindAnyObjectByType<MatchRunner>();
            if (runner == null)
            {
                Debug.LogError("[RoomServer] 게임 씬에 MatchRunner가 없어 방을 열 수 없다.");
                return;
            }

            runner.OpenMatch();
            sync = Instantiate(network.MatchSyncPrefab);
            Publish();
            NetworkServer.Spawn(sync.gameObject);
            Debug.Log("[RoomServer] 방을 열었다. 대기 중.");
        }

        private RoomNotice Admit(NetworkConnectionToClient conn, int protocolVersion)
        {
            var waiting = !closing && runner != null && runner.Waiting != null;
            var refusal = roster.Admit(conn.connectionId, protocolVersion, waiting, !closing && Started);
            if (refusal == RoomNotice.None)
            {
                loading[conn.connectionId] = Time.realtimeSinceStartupAsDouble;
            }

            return refusal;
        }

        private void OnPlayerReady(NetworkConnectionToClient conn)
        {
            loading.Remove(conn.connectionId);
            if (closing || runner == null || players.ContainsKey(conn.connectionId))
            {
                return;
            }

            if (runner.Waiting == null)
            {
                Debug.LogWarning($"[RoomServer] {conn.connectionId}: 대기 중인 판이 없어 넣지 못했다.");
                conn.Disconnect();
                return;
            }

            // 판에 먼저 이어야 출발 자리로 옮겨진 채로 클라에 만들어진다.
            var player = Instantiate(network.playerPrefab).GetComponent<RoomPlayer>();
            player.name = $"RoomPlayer {conn.connectionId}";
            player.Ember.AssignPlayer(runner.AddPlayer());
            players.Add(conn.connectionId, player);
            NetworkServer.AddPlayerForConnection(conn, player.gameObject);
            Debug.Log($"[RoomServer] 판에 넣음: {conn.connectionId}{(roster.IsHost(conn.connectionId) ? " (방장)" : string.Empty)}");
        }

        private void OnPlayerLeaving(NetworkConnectionToClient conn)
        {
            var id = conn.connectionId;
            loading.Remove(id);
            var intentional = leaving.Remove(id);
            var started = Started;
            if (players.TryGetValue(id, out var player))
            {
                players.Remove(id);
                if (started)
                {
                    // 소유권만 뗀다. 이어지는 Mirror의 정리는 이 연결이 가진 오브젝트를 파괴하므로 그 전에 해야 한다.
                    NetworkServer.RemovePlayerForConnection(conn, RemovePlayerOptions.KeepActive);
                    player.KeepWithoutConnection();
                }
                else
                {
                    // 유닛을 먼저 뺀다. 오브젝트는 이어서 Mirror가 파괴한다.
                    runner.RemovePlayer(player.Ember.PlayerUnit);
                }
            }

            if (roster.Leave(id, started, intentional, Time.realtimeSinceStartupAsDouble) && !closing)
            {
                Close(RoomNotice.HostLeft);
            }
        }

        private void OnStartRequested(NetworkConnectionToClient conn, StartMatchMessage message)
        {
            if (closing || runner == null || runner.Waiting == null || !roster.IsHost(conn.connectionId))
            {
                return;
            }

            // 들어왔지만 아직 씬을 여는 중인 사람이 있으면 그 사람이 판에서 빠진다.
            if (players.Count < roster.Count)
            {
                Debug.Log("[RoomServer] 아직 들어오는 중인 사람이 있어 시작하지 않는다.");
                return;
            }

            runner.StartMatch();
            Debug.Log($"[RoomServer] 판 시작: {runner.StartingPlayerCount}명");
        }

        private void OnRestartRequested(NetworkConnectionToClient conn, RestartMatchMessage message)
        {
            if (!closing && runner != null && roster.IsHost(conn.connectionId) && runner.CanRestart)
            {
                runner.RequestRestart();
                Debug.Log("[RoomServer] 판 재시작");
            }
        }

        private void OnLeaveRequested(NetworkConnectionToClient conn, LeaveRoomMessage message)
        {
            leaving.Add(conn.connectionId);
            conn.Disconnect();
        }

        private void Publish()
        {
            var match = runner.Current ?? runner.Waiting;
            uint host = 0;
            foreach (var pair in players)
            {
                if (roster.IsHost(pair.Key))
                {
                    host = pair.Value.netId;
                }
            }

            sync.Set(match.State, match.EndReason, roster.Count, host);
        }

        private void Close(RoomNotice reason)
        {
            closing = true;
            Debug.Log($"[RoomServer] 방 종료: {reason}");
            StartCoroutine(CloseAfterNotice(reason));
        }

        private IEnumerator CloseAfterNotice(RoomNotice reason)
        {
            NetworkServer.SendToAll(new RoomClosedMessage { Reason = reason });
            yield return new WaitForSecondsRealtime(CloseDelay);
            foreach (var conn in new List<NetworkConnectionToClient>(NetworkServer.connections.Values))
            {
                conn.Disconnect();
            }

            // 끊김 처리가 끝난 다음에 알린다.
            yield return null;
            Closed?.Invoke();
        }
    }
}
