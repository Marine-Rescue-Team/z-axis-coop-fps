using System;
using System.Collections.Generic;
using Game.Core;
using Game.Runtime;
using UnityEngine;

namespace Game.MatchFlow.Dev
{
    /// <summary>
    /// 한 PC 안에서 복제인 내 엠버(client)와 그 진짜 엠버(server)를 네트워크처럼 잇는 개발·시험용 통로(#193).
    /// 네트워크가 할 일을 그대로 한다: 사격과 재장전 보고를 서버로, 처리 결과와 상태를 클라로 늦춰서 전한다.
    /// 순서는 바뀌지 않지만(Reliable 채널) 지터 때문에 몰려서 도착할 수 있다.
    /// </summary>
    public sealed class NetworkLoopback : IDisposable
    {
        private readonly EmberPlayer client;
        private readonly EmberPlayer server;
        private readonly PlayerWeapon clientWeapon;
        private readonly PlayerWeapon serverWeapon;
        private readonly float delay;
        private readonly float jitter;
        private readonly System.Random random = new System.Random(193);
        private readonly Channel toServer = new Channel();
        private readonly Channel toClient = new Channel();
        private float now;
        private PlayerSnapshot sent;

        /// <summary>클라 쪽 대상을 서버 쪽 대상으로 바꾼다(네트워크의 netId). 비우면 같은 오브젝트를 쓴다.</summary>
        public Func<Component, Component> ToServerTarget { get; set; }

        /// <summary>한쪽으로 가는 데 delay초에 0~jitter초를 더한 시간이 걸린다. 서버의 지금 탄 상태를 맨 먼저 보낸다(접속과 같다).</summary>
        public NetworkLoopback(EmberPlayer client, EmberPlayer server, float delay, float jitter)
        {
            this.client = client;
            this.server = server;
            this.delay = delay;
            this.jitter = jitter;
            clientWeapon = client.GetComponent<PlayerWeapon>();
            serverWeapon = server.GetComponent<PlayerWeapon>();
            SendSnapshot();
            var state = serverWeapon.CaptureState();
            SendToClient(() => clientWeapon.ApplyState(state));
            clientWeapon.Reported += OnReported;
            serverWeapon.Judged += OnJudged;
        }

        /// <summary>서버에서 클라로 보낸다.</summary>
        public void SendToClient(Action deliver)
        {
            toClient.Send(ArrivalTime(), deliver);
        }

        /// <summary>시간을 흘려 도착한 것을 전하고, 바뀐 플레이어 상태를 보낸다. 매 프레임 한 번 부른다.</summary>
        public void Tick(float deltaTime)
        {
            now += deltaTime;
            if (!server.CaptureSnapshot().EqualsExceptTime(sent))
            {
                SendSnapshot();
            }

            toServer.Deliver(now);
            toClient.Deliver(now);
        }

        /// <summary>접속을 끊는다. 가는 중이던 것은 사라지고, 서버 쪽은 쌓인 보고를 버린다.</summary>
        public void Dispose()
        {
            clientWeapon.Reported -= OnReported;
            serverWeapon.Judged -= OnJudged;
            toServer.Clear();
            toClient.Clear();
            serverWeapon.ResetReports();
        }

        private float ArrivalTime()
        {
            return now + delay + (float)random.NextDouble() * jitter;
        }

        private void SendSnapshot()
        {
            var snapshot = server.CaptureSnapshot();
            sent = snapshot;
            SendToClient(() => client.ApplySnapshot(snapshot));
        }

        private void OnReported(WeaponReport report, Component target)
        {
            var serverTarget = target != null && ToServerTarget != null ? ToServerTarget(target) : target;
            toServer.Send(ArrivalTime(), () => serverWeapon.ReceiveReport(report, serverTarget));
        }

        private void OnJudged(WeaponVerdict verdict)
        {
            SendToClient(() => clientWeapon.ApplyVerdict(verdict));
        }

        // 보낸 순서대로 전한다. 앞의 것이 늦으면 뒤의 것도 기다렸다가 함께 도착한다.
        private sealed class Channel
        {
            private readonly Queue<(float Due, Action Deliver)> messages = new Queue<(float, Action)>();

            public void Send(float due, Action deliver)
            {
                messages.Enqueue((due, deliver));
            }

            public void Deliver(float now)
            {
                while (messages.Count > 0 && messages.Peek().Due <= now)
                {
                    messages.Dequeue().Deliver();
                }
            }

            public void Clear()
            {
                messages.Clear();
            }
        }
    }
}
