using System;
using System.Text;
using Game.Shared;
using Game.Shared.GameServer;
using Game.Shared.Rooms;
using UnityEngine;
using UnityEngine.Networking;

namespace Game.Server
{
    /// <summary>
    /// 방 서버가 로비 서버에 상태(방 상태, 인원)를 보고한다. Server/README.md "방 서버가 지킬 것"의 순서를 따른다.
    /// 값이 바뀌면 바로, 바뀌지 않아도 <see cref="HeartbeatSeconds"/>마다 보낸다(로비 서버는 15초 동안 보고가 없으면 방을 끝낸다).
    /// 메인 스레드에서 쓴다. 보고가 실패하면 다음 심장 박동(<see cref="HeartbeatSeconds"/>)에 다시 보낸다.
    /// </summary>
    public sealed class LobbyStatusReporter
    {
        public const float HeartbeatSeconds = 5f;

        private readonly string url;
        private readonly string key;
        private RoomState state = RoomState.Starting;
        private int playerCount;
        private float lastSentAt = float.NegativeInfinity;
        private bool sending;
        private bool dirty;

        public LobbyStatusReporter(RoomServerArgs args)
        {
            url = args.LobbyUrl + LobbyApiPaths.GameServerStatus(args.RoomCode);
            key = args.LobbyKey;
        }

        /// <summary>마지막으로 보고에 성공한 시각(Time.realtimeSinceStartup). 아직 없으면 음의 무한대.</summary>
        public float LastSuccessAt { get; private set; } = float.NegativeInfinity;

        /// <summary>보낼 값을 바꾼다. 바뀌었으면 다음 <see cref="Tick"/>에서 바로 보낸다.</summary>
        public void Set(RoomState newState, int newPlayerCount)
        {
            if (newState != state || newPlayerCount != playerCount)
            {
                state = newState;
                playerCount = newPlayerCount;
                dirty = true;
            }
        }

        /// <summary>매 프레임 부른다. 보낼 때가 되면 보낸다.</summary>
        public void Tick(float now)
        {
            if (sending || state == RoomState.Starting)
            {
                return;
            }

            if (dirty || now - lastSentAt >= HeartbeatSeconds)
            {
                Send(now);
            }
        }

        /// <summary>프로세스가 끝나기 전 마지막 보고. 기다리지 않는다.</summary>
        public void SendEnded()
        {
            state = RoomState.Ended;
            var request = CreateRequest();
            request.SendWebRequest().completed += _ => request.Dispose();
        }

        private async void Send(float now)
        {
            sending = true;
            dirty = false;
            lastSentAt = now;
            using var request = CreateRequest();
            try
            {
                await request.SendWebRequest();
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[RoomServer] 상태 보고 실패: {exception.Message}");
                return;
            }
            finally
            {
                sending = false;
            }

            if (request.result == UnityWebRequest.Result.Success)
            {
                LastSuccessAt = Time.realtimeSinceStartup;
                return;
            }

            // 403(키 틀림)·404(방 없음)는 로비 서버가 이미 이 방을 버린 것이다. 곧 프로세스가 종료된다.
            Debug.LogWarning($"[RoomServer] 상태 보고 실패({request.responseCode}): {request.error} {request.downloadHandler?.text}");
        }

        private UnityWebRequest CreateRequest()
        {
            var body = JsonUtility.ToJson(new GameServerStatusReport { State = state, PlayerCount = playerCount });
            var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)),
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = 10,
            };
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader(GameServerArgs.KeyHeader, key);
            return request;
        }
    }
}
