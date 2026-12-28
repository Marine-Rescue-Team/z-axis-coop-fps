using System;
using System.Collections.Generic;
using Game.Core;
using Game.Runtime;
using UnityEngine;

namespace Game.MatchFlow.Dev
{
    /// <summary>
    /// 한 PC 안에서 복제인 내 엠버(client)와 그 진짜 엠버(server)를 네트워크처럼 잇는 개발·시험용 통로(#193, #195).
    /// 네트워크가 할 일을 그대로 한다: 사격, 재장전, 스킬 요청, 돌진 보고를 서버로, 처리 결과와 상태, 넉백을 클라로 늦춰서 전한다.
    /// SyncPosition을 켜면 내 엠버의 위치도 같은 통로로 서버에 보낸다.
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
        private readonly EmberKitDriver clientKit;
        private readonly EmberKitDriver serverKit;
        private readonly UnitMotorDriver serverMotor;
        private readonly List<Unit> enemies = new List<Unit>();
        private PlayerSnapshot sent;
        private EmberKitSnapshot sentSkills;

        // 서버가 엠버를 놓은(출발, 재시작, 부활) 횟수와 그 유닛. 놓기 전에 떠난 위치가 뒤늦게 와서 되돌리지 않게 한다.
        private int placement;
        private Unit placedUnit;

        /// <summary>클라 쪽 대상을 서버 쪽 대상으로 바꾼다(네트워크의 netId). 비우면 같은 오브젝트를 쓴다.</summary>
        public Func<Component, Component> ToServerTarget { get; set; }

        /// <summary>
        /// 내 엠버의 위치와 방향을 서버의 엠버에 보낼지(위치 동기화 대신). 이동은 내 PC가 정하지만, 새 유닛의 출발 자리와 부활 자리는 서버가 정한다.
        /// </summary>
        public bool SyncPosition { get; set; }

        /// <summary>서버의 스킬 표시(EmberKitDriver.Happened)의 대상을 클라 쪽 대상으로 바꾼다. 비우면 같은 오브젝트를 쓴다.</summary>
        public Func<Component, Component> ToClientTarget { get; set; }

        /// <summary>한쪽으로 가는 데 delay초에 0~jitter초를 더한 시간이 걸린다. 서버의 지금 탄 상태를 맨 먼저 보낸다(접속과 같다).</summary>
        public NetworkLoopback(EmberPlayer client, EmberPlayer server, float delay, float jitter)
        {
            this.client = client;
            this.server = server;
            this.delay = delay;
            this.jitter = jitter;
            clientWeapon = client.GetComponent<PlayerWeapon>();
            serverWeapon = server.GetComponent<PlayerWeapon>();
            clientKit = client.GetComponent<EmberKitDriver>();
            serverKit = server.GetComponent<EmberKitDriver>();
            serverMotor = server.GetComponent<UnitMotorDriver>();
            serverMotor.MovedRemotely = true;
            SendSnapshot();
            SendSkills();
            var state = serverWeapon.CaptureState();
            SendToClient(() => clientWeapon.ApplyState(state));
            clientWeapon.Reported += OnReported;
            serverWeapon.Judged += OnJudged;
            clientKit.Reported += OnSkillReported;
            serverKit.Happened += OnSkillHappened;
            serverMotor.KnockedBack += OnKnockedBack;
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

            if (!server.CaptureSkills().EqualsExceptTime(sentSkills))
            {
                SendSkills();
            }

            if (SyncPosition)
            {
                SendPosition();
            }

            PassServerEnemies();
            toServer.Deliver(now);
            toClient.Deliver(now);
        }

        /// <summary>접속을 끊는다. 가는 중이던 것은 사라지고, 서버 쪽은 쌓인 보고를 버리고 그 엠버를 직접 움직인다.</summary>
        public void Dispose()
        {
            clientWeapon.Reported -= OnReported;
            serverWeapon.Judged -= OnJudged;
            clientKit.Reported -= OnSkillReported;
            serverKit.Happened -= OnSkillHappened;
            serverMotor.KnockedBack -= OnKnockedBack;
            toServer.Clear();
            toClient.Clear();
            serverWeapon.ResetReports();
            serverMotor.MovedRemotely = false;
        }

        // 여기서는 서버의 적이 내 엠버와 한 씬에 있다. 서버 엠버에 늦게 끌려오는 적이 이미 앞에 가 있는 내 엠버의 몸에 걸리지 않게 둘의 충돌만 끈다.
        // 사격과 적의 공격 판정은 그대로다. 밀리지 않는 적(보스)에는 막힌다. 적이 새로 나오고 컨트롤러가 꺼졌다 켜지므로 매번 맞춘다.
        private void PassServerEnemies()
        {
            if (server.Match == null)
            {
                return;
            }

            var body = client.GetComponent<CharacterController>();
            server.Match.Registry.GetUnits(Team.Enemy, UnitLifeState.Alive, enemies);
            foreach (var unit in enemies)
            {
                if (!unit.Definition.ImmuneToPush && UnitLink.TryFind(unit, out var link)
                    && link.TryGetComponent<CharacterController>(out var enemy))
                {
                    Physics.IgnoreCollision(body, enemy);
                }
            }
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

        private void SendSkills()
        {
            var skills = server.CaptureSkills();
            sentSkills = skills;
            SendToClient(() => client.ApplySkills(skills));
        }

        private void SendPosition()
        {
            var mine = client.PlayerUnit;
            var real = server.PlayerUnit;
            if (!ReferenceEquals(real, placedUnit) || mine == null || mine.State == UnitLifeState.Downed)
            {
                placedUnit = real;
                placement++;
                if (real != null && real.State == UnitLifeState.Alive)
                {
                    // 켜진 CharacterController는 직접 옮긴 자리를 되돌릴 수 있어 잠깐 끈다.
                    var body = client.GetComponent<CharacterController>();
                    var bodyEnabled = body.enabled;
                    body.enabled = false;
                    client.transform.position = server.transform.position;
                    body.enabled = bodyEnabled;
                }

                return;
            }

            var sentPlacement = placement;
            var position = client.transform.position;
            var rotation = client.transform.rotation;
            toServer.Send(ArrivalTime(), () =>
            {
                if (sentPlacement == placement && server.PlayerUnit != null && server.PlayerUnit.State == UnitLifeState.Alive)
                {
                    server.transform.SetPositionAndRotation(position, rotation);
                }
            });
        }

        private void OnSkillReported(SkillReport report, Component target)
        {
            var serverTarget = target != null && ToServerTarget != null ? ToServerTarget(target) : target;
            toServer.Send(ArrivalTime(), () =>
            {
                serverKit.ReceiveReport(report, serverTarget);
                // 두 쪽이 상자 하나를 함께 쓰면 되돌릴 것이 없다.
                if (target is DestructibleLink crate && !ReferenceEquals(crate, serverTarget))
                {
                    SendToClient(crate.SettlePrediction);
                }
            });
        }

        private void OnSkillHappened(SkillEvent skillEvent, Component target)
        {
            var clientTarget = target != null && ToClientTarget != null ? ToClientTarget(target) : target;
            SendToClient(() => clientKit.ApplyEvent(skillEvent, clientTarget));
        }

        private void OnKnockedBack(Vector3 displacement, float duration)
        {
            SendToClient(() => Knockback.ApplyReceived(client.PlayerUnit, displacement, duration));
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
