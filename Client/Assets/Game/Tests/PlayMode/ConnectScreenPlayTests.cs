using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Game.Connect;
using Game.Net;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Game.PlayMode.Tests
{
    /// <summary>접속 화면(#201)을 실제 입력 경로로 누른다(#331). 서버 대신 요청을 세는 가짜 접속을 쓴다.</summary>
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
            // 결과 화면의 [메인으로]를 누른 채 접속 화면이 떴고, 그 자리에 [접속]이 있다.
            Open();
            yield return null;
            var position = ButtonCenter();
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
            Assert.That(session.Requests, Is.Empty, "뜨기 전부터 누르고 있던 버튼은 접속을 누르지 않는다");

            yield return Click(position);
            Assert.That(session.Requests, Has.Count.EqualTo(1), "새로 누른 클릭은 접속한다");
        }

        [UnityTest]
        public IEnumerator ComingBack_KeepsTheLastAddress()
        {
            Open();
            yield return null;
            // 앞선 실행이 남긴 값과 섞이지 않게 매번 다른 값을 넣는다.
            var host = "192.168.0." + UnityEngine.Random.Range(1, 255);
            var port = UnityEngine.Random.Range(8000, 9000).ToString();
            Field("Host").text = host;
            Field("Port").text = port;
            yield return Click(ButtonCenter());
            CloseScreen();
            yield return null;

            Open();
            yield return null;
            Assert.That(Field("Host").text, Is.EqualTo(host));
            Assert.That(Field("Port").text, Is.EqualTo(port));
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
        private static Vector2 ButtonCenter()
        {
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)GameObject.Find("ConnectButton").transform;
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

        private sealed class FakeSession : MonoBehaviour, IRoomSession
        {
            public readonly List<string> Requests = new List<string>();

            public RoomSessionState State => RoomSessionState.Offline;
            public RoomSessionEnd LastEnd => RoomSessionEnd.None;
            public IReadOnlyList<RoomMember> Members => null;
            public int Capacity => 3;

            public event Action Changed
            {
                add { }
                remove { }
            }

            public void Connect(string host, ushort port) => Requests.Add(host + ":" + port);

            public void Leave()
            {
            }

            public void RequestStart()
            {
            }
        }
    }
}
