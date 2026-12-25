using System;
using System.Collections;
using Game.Shared;
using Mirror;
using UnityEngine;

namespace Game.Net
{
    /// <summary>
    /// 씬을 열기 전에 입장을 확인한다. 클라가 프로토콜 버전을 보내면 서버가 <see cref="Admit"/>으로 정하고, 거절하면 이유를 알린 뒤 끊는다.
    /// RoomNetworkManager가 실행 중에 붙이므로 씬에 두지 않는다.
    /// </summary>
    public sealed class RoomAuthenticator : NetworkAuthenticator
    {
        // 입장 요청을 보내지 않는 연결이 자리를 붙잡지 못하게 하는 시간, 초.
        private const float RequestTimeout = 10f;

        // 거절 이유가 도착할 시간을 준 뒤 서버가 끊는다. 보통은 클라가 먼저 끊는다.
        private const float RefusalDelay = 1f;

        /// <summary>서버: 입장을 정한다. 인자는 연결과 클라의 프로토콜 버전. None이면 입장. 비어 있으면 NotReady로 거절한다.</summary>
        public Func<NetworkConnectionToClient, int, RoomNotice> Admit { get; set; }

        /// <summary>클라: 입장이 거절됐다.</summary>
        public event Action<RoomNotice> Refused;

        public override void OnStartServer()
        {
            NetworkServer.RegisterHandler<JoinRequestMessage>(OnJoinRequest, false);
        }

        public override void OnStopServer()
        {
            NetworkServer.UnregisterHandler<JoinRequestMessage>();
        }

        public override void OnServerAuthenticate(NetworkConnectionToClient conn)
        {
            StartCoroutine(DisconnectLater(conn, RequestTimeout));
        }

        public override void OnStartClient()
        {
            NetworkClient.RegisterHandler<JoinResponseMessage>(OnJoinResponse, false);
        }

        public override void OnStopClient()
        {
            NetworkClient.UnregisterHandler<JoinResponseMessage>();
        }

        public override void OnClientAuthenticate()
        {
            NetworkClient.Send(new JoinRequestMessage { ProtocolVersion = ProtocolVersion.Current });
        }

        private void OnJoinRequest(NetworkConnectionToClient conn, JoinRequestMessage message)
        {
            if (conn.isAuthenticated)
            {
                return;
            }

            var refusal = Admit?.Invoke(conn, message.ProtocolVersion) ?? RoomNotice.NotReady;
            conn.Send(new JoinResponseMessage { Refusal = refusal });
            if (refusal == RoomNotice.None)
            {
                ServerAccept(conn);
                return;
            }

            Debug.Log($"[RoomServer] 입장 거절: {conn.connectionId}, {refusal}");
            StartCoroutine(DisconnectLater(conn, RefusalDelay));
        }

        private void OnJoinResponse(JoinResponseMessage message)
        {
            if (message.Refusal == RoomNotice.None)
            {
                ClientAccept();
                return;
            }

            Refused?.Invoke(message.Refusal);
            ClientReject();
        }

        private static IEnumerator DisconnectLater(NetworkConnectionToClient conn, float delay)
        {
            yield return new WaitForSecondsRealtime(delay);
            if (!conn.isAuthenticated && NetworkServer.connections.TryGetValue(conn.connectionId, out var current) && current == conn)
            {
                conn.Disconnect();
            }
        }
    }
}
