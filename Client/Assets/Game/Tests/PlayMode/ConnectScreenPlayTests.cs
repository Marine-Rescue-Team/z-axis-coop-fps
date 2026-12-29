using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Game.Connect;
using Game.Lobby;
using Game.Net;
using Game.Shared.Rooms;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Game.PlayMode.Tests
{
    /// <summary>홈 화면과 접속 화면(#201, #363)을 실제 입력 경로로 누른다(#331). 서버 대신 요청을 세는 가짜 접속을 쓴다.</summary>
    public class ConnectScreenPlayTests : PlayTestFixture
    {
        private Mouse mouse;

        public override void Setup()
        {
            base.Setup();
            mouse = InputSystem.AddDevice<Mouse>();
        }

        [UnityTest]
        public IEnumerator ButtonHeldWhenTheScreenOpens_DoesNotConnect_NextClickDoes()
        {
            // 결과 화면의 [메인으로]를 누른 채 홈 화면이 떴고, 그 자리에 [싱글]이 있다.
            Open();
            yield return null;
            var position = Center("SingleButton");
            CloseScreen();
            yield return null;
            Queue(position, true);
            yield return null;
            var session = Open();
            yield return null;

            // 누르고 있는 동안 다른 포인터가 움직여도 마찬가지다.
            var pen = InputSystem.AddDevice<Pen>();
            InputSystem.QueueStateEvent(pen, new PenState { position = position });
            yield return WaitFrames(10);
            Queue(position, false);
            yield return WaitFrames(5);
            Assert.That(session.Requests, Is.Empty, "뜨기 전부터 누르고 있던 버튼은 싱글을 누르지 않는다");

            yield return Click(position);
            Assert.That(session.Requests, Has.Count.EqualTo(1), "새로 누른 클릭은 받는다");
        }

        [UnityTest]
        public IEnumerator ComingBack_KeepsTheLastAddress()
        {
            var session = Open();
            yield return null;
            yield return Click(Center("AddressButton"));
            // 앞선 실행이 남긴 값과 섞이지 않게 매번 다른 값을 넣는다.
            var host = "192.168.0." + UnityEngine.Random.Range(1, 255);
            var port = UnityEngine.Random.Range(8000, 9000).ToString();
            Field("Host").text = host;
            Field("Port").text = port;
            yield return Click(Center("ConnectButton"));
            Assert.That(session.Requests, Is.EqualTo(new[] { host + ":" + port + " '' multi" }));
            CloseScreen();
            yield return null;

            Open();
            yield return null;
            yield return Click(Center("AddressButton"));
            Assert.That(Field("Host").text, Is.EqualTo(host));
            Assert.That(Field("Port").text, Is.EqualTo(port));
        }

        [UnityTest]
        public IEnumerator Single_MakesRoom_AndJoinsItAlone()
        {
            var session = Open();
            yield return null;
            yield return Click(Center("SingleButton"));
            session.Answer("ABCDE");

            Assert.That(session.Requests, Is.EqualTo(new[] { "create", "10.0.0.1:7001 'ABCDE' single" }));
        }

        [UnityTest]
        public IEnumerator Multi_FailsOnce_ThenJoinsByCode()
        {
            var session = Open();
            yield return null;
            yield return Click(Center("MultiButton"));
            Field("Code").text = "abcde";
            yield return Click(Center("JoinButton"));
            Assert.That(GameObject.Find("JoinButton"), Is.Null, "답을 기다리는 동안 다시 누를 수 없다");

            session.Fail("그 코드의 방이 없습니다.");
            yield return null;
            Assert.That(GameObject.Find("Status").GetComponent<Text>().text, Is.EqualTo("그 코드의 방이 없습니다."));
            yield return Click(Center("JoinButton"));
            session.Answer("ABCDE");

            Assert.That(session.Requests, Is.EqualTo(new[] { "join abcde", "join abcde", "10.0.0.1:7001 'ABCDE' multi" }));
        }

        [UnityTest]
        public IEnumerator Cancel_WhileFinding_ReturnsToThePage()
        {
            var session = Open();
            yield return null;
            yield return Click(Center("MultiButton"));
            yield return Click(Center("CreateButton"));
            yield return Click(Center("LeaveButton"));

            Assert.That(session.IsBusy, Is.False);
            Assert.That(GameObject.Find("CreateButton"), Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator Single_Cancelled_ThenJoiningByCode_IsMulti()
        {
            var session = Open();
            yield return null;
            yield return Click(Center("SingleButton"));
            yield return Click(Center("LeaveButton"));
            yield return Click(Center("MultiButton"));
            Field("Code").text = "ABCDE";
            yield return Click(Center("JoinButton"));
            session.Answer("ABCDE");

            Assert.That(session.Requests, Is.EqualTo(new[] { "create", "join ABCDE", "10.0.0.1:7001 'ABCDE' multi" }));
        }

        [UnityTest]
        public IEnumerator LosingTheRoom_ShowsWhy()
        {
            var session = Open();
            yield return null;
            session.Enter(new RoomMember("가", true, true));
            session.End(RoomSessionEnd.ConnectionLost);
            yield return null;

            Assert.That(GameObject.Find("Status").GetComponent<Text>().text,
                Is.EqualTo("서버와 연결이 끊겼습니다."));
            Assert.That(GameObject.Find("SingleButton"), Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator InRoom_PicksFreeHero_NotTheTakenOne()
        {
            var session = Open();
            yield return null;
            session.Enter(new RoomMember("가", true, true), new RoomMember("나", false, false, RoomHero.Twig));
            yield return null;
            yield return Click(Center("TwigButton"));
            yield return Click(Center("BobbinButton"));

            Assert.That(session.Requests, Is.EqualTo(new[] { "pick Bobbin" }));
        }

        private static FakeSession Open()
        {
            var screen = new GameObject("Connect");
            var session = screen.AddComponent<FakeSession>();
            screen.AddComponent<ConnectScreen>();
            return session;
        }

        private static void CloseScreen()
        {
            UnityEngine.Object.Destroy(GameObject.Find("Connect"));
        }

        private static InputField Field(string name)
        {
            return UnityEngine.Object.FindObjectsByType<InputField>(FindObjectsSortMode.None).Single(field => field.name == name);
        }

        // 화면을 덮는 캔버스라 월드 좌표가 곧 화면 좌표다.
        private static Vector2 Center(string button)
        {
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)GameObject.Find(button).transform;
            return rect.TransformPoint(rect.rect.center);
        }

        private IEnumerator Click(Vector2 position)
        {
            Queue(position, false);
            yield return null;
            Queue(position, true);
            yield return null;
            Queue(position, false);
            yield return WaitFrames(2);
        }

        private void Queue(Vector2 position, bool down)
        {
            InputSystem.QueueStateEvent(mouse, new MouseState { position = position }.WithButton(MouseButton.Left, down));
        }

        private sealed class FakeSession : MonoBehaviour, IRoomSession, IRoomFinder
        {
            public readonly List<string> Requests = new List<string>();

            public RoomSessionState State { get; private set; }
            public RoomSessionEnd LastEnd { get; private set; }
            public IReadOnlyList<RoomMember> Members { get; private set; }
            public int Capacity => 3;

            public string RoomCode => "ABCDE";
            public bool CanPickHero => true;
            public bool IsBusy { get; private set; }

            public event Action Changed;
            public event Action<RoomInfo> RoomFound;
            public event Action<string> RequestFailed;

            public void Enter(params RoomMember[] members)
            {
                State = RoomSessionState.InRoom;
                Members = members;
                Changed?.Invoke();
            }

            public void End(RoomSessionEnd reason)
            {
                State = RoomSessionState.Offline;
                LastEnd = reason;
                Changed?.Invoke();
            }

            public void Answer(string code)
            {
                IsBusy = false;
                RoomFound?.Invoke(new RoomInfo { Code = code, Host = "10.0.0.1", Port = 7001 });
            }

            public void Fail(string message)
            {
                IsBusy = false;
                RequestFailed?.Invoke(message);
            }

            public void CreateRoom() => Ask("create");

            public void JoinByCode(string code) => Ask("join " + code);

            public void Cancel() => IsBusy = false;

            public void Connect(string host, ushort port, string roomCode = "", bool single = false) =>
                Requests.Add($"{host}:{port} '{roomCode}' {(single ? "single" : "multi")}");

            public void PickHero(RoomHero hero) => Requests.Add("pick " + hero);

            private void Ask(string request)
            {
                IsBusy = true;
                Requests.Add(request);
            }

            public void Leave()
            {
            }

            public void RequestStart()
            {
            }
        }
    }
}
