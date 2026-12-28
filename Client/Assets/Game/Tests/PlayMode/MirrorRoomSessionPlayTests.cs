using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Game.Net;
using kcp2k;
using Mirror;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Game.PlayMode.Tests
{
    // 접속 화면이 보는 실제 연결(#201): 접속, 나가기, 끊김, 실패가 IRoomSession의 상태로 바르게 나온다.
    // 서버 쪽은 Mirror의 NetworkServer가 아니라 전송 계층만 띄우고 입장 답만 보낸다(한 프로세스에서 RoomNetworkManager는 서버와 클라를 겸하지 않는다).
    public class MirrorRoomSessionPlayTests
    {
        private const ushort Port = 17791;
        private const ushort ClosedPort = 17792;
        private const float TimeoutSeconds = 15f;

        private GameObject clientObject;
        private MirrorRoomSession session;
        private KcpTransport server;
        private RoomNotice refusal;
        private readonly HashSet<int> answered = new HashSet<int>();

        [SetUp]
        public void SetUp()
        {
            clientObject = CreateClient("Client");
            session = clientObject.GetComponent<MirrorRoomSession>();
            refusal = RoomNotice.None;
            answered.Clear();
            server = new GameObject("Server").AddComponent<KcpTransport>();
            server.port = Port;
            server.OnServerConnected = _ => { };
            server.OnServerConnectedWithAddress = (_, _) => { };
            server.OnServerDisconnected = _ => { };
            server.OnServerDataReceived = (id, _, _) => Answer(id);
            server.OnServerError = (_, _, _) => { };
            server.ServerStart();
        }

        [TearDown]
        public void TearDown()
        {
            // 방 안에서 나가기는 서버의 답을 기다리므로 여기서는 바로 끊는다.
            clientObject.GetComponent<RoomNetworkManager>().StopClient();
            server.ServerStop();
            Object.DestroyImmediate(clientObject);
            Object.DestroyImmediate(server.gameObject);
        }

        [UnityTest]
        public IEnumerator Connect_Leave_ConnectAgain()
        {
            session.Connect("127.0.0.1", Port);
            Assert.That(session.State, Is.EqualTo(RoomSessionState.Connecting));
            yield return WaitFor(RoomSessionState.InRoom);

            session.Leave();
            yield return WaitFor(RoomSessionState.Offline);
            Assert.That(session.LastEnd, Is.EqualTo(RoomSessionEnd.None), "내가 나간 것은 끊김이 아니다");

            // 접속 중에 취소하고 바로 다시 접속해도 앞 시도의 끊김이 섞이지 않는다.
            session.Connect("127.0.0.1", Port);
            session.Leave();
            session.Connect("127.0.0.1", Port);
            yield return WaitFor(RoomSessionState.InRoom);
        }

        [UnityTest]
        public IEnumerator ServerCloses_IsConnectionLost()
        {
            session.Connect("127.0.0.1", Port);
            yield return WaitFor(RoomSessionState.InRoom);

            server.ServerStop();
            yield return WaitFor(RoomSessionState.Offline);

            Assert.That(session.LastEnd, Is.EqualTo(RoomSessionEnd.ConnectionLost));
        }

        [UnityTest]
        public IEnumerator Refused_TellsWhy()
        {
            refusal = RoomNotice.RoomFull;
            session.Connect("127.0.0.1", Port);
            yield return WaitFor(RoomSessionState.Offline);

            Assert.That(session.LastEnd, Is.EqualTo(RoomSessionEnd.RoomFull));
        }

        [UnityTest]
        public IEnumerator NoServer_CouldNotConnect()
        {
            LogAssert.ignoreFailingMessages = true;
            session.Connect("127.0.0.1", ClosedPort);
            yield return WaitFor(RoomSessionState.Offline);

            Assert.That(session.LastEnd, Is.EqualTo(RoomSessionEnd.CouldNotConnect));
        }

        [UnityTest]
        public IEnumerator UnusableAddress_DoesNotStayConnecting()
        {
            LogAssert.ignoreFailingMessages = true;
            session.Connect("0.0.0.0", ClosedPort);
            yield return WaitFor(RoomSessionState.Offline);
            Assert.That(session.LastEnd, Is.EqualTo(RoomSessionEnd.CouldNotConnect));

            session.Connect("127.0.0.1", Port);
            yield return WaitFor(RoomSessionState.InRoom);
        }

        [UnityTest]
        public IEnumerator ReopenedScene_DuplicateIsNotFound()
        {
            // 접속 씬을 다시 연 것처럼 하나를 더 만든다. 같은 프레임에 찾아도 살아남을 쪽만 나온다.
            CreateClient("Duplicate");

            var found = Object.FindObjectsByType<MirrorRoomSession>(FindObjectsSortMode.None);
            Assert.That(found.Single(), Is.SameAs(session));
            yield return null;
            Assert.That(GameObject.Find("Duplicate"), Is.Null);
        }

        // 연결마다 처음 오는 것이 입장 요청이다. 거기에만 답하고 나머지는 읽지 않는다.
        private void Answer(int connectionId)
        {
            if (!answered.Add(connectionId))
            {
                return;
            }

            using var message = NetworkWriterPool.Get();
            using var batch = NetworkWriterPool.Get();
            NetworkMessages.Pack(new JoinResponseMessage { Refusal = refusal }, message);
            var batcher = new Batcher(server.GetBatchThreshold(Channels.Reliable));
            batcher.AddMessage(message.ToArraySegment(), Time.realtimeSinceStartupAsDouble);
            batcher.GetBatch(batch);
            server.ServerSend(connectionId, batch.ToArraySegment(), Channels.Reliable);
        }

        private static GameObject CreateClient(string name)
        {
            // Awake 전에 전송 계층을 이으려고 꺼 둔 채로 만든다.
            var go = new GameObject(name);
            go.SetActive(false);
            var transport = go.AddComponent<KcpTransport>();
            go.AddComponent<RoomNetworkManager>().transport = transport;
            go.AddComponent<MirrorRoomSession>();
            go.SetActive(true);
            return go;
        }

        private IEnumerator WaitFor(RoomSessionState state)
        {
            var deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (session.State != state && Time.realtimeSinceStartup < deadline)
            {
                if (server.ServerActive())
                {
                    server.ServerEarlyUpdate();
                    server.ServerLateUpdate();
                }

                yield return null;
            }

            Assert.That(session.State, Is.EqualTo(state));
        }
    }
}
