using Game.Core;
using Game.MatchFlow;
using Game.Runtime;
using Mirror;
using UnityEngine;

namespace Game.Net
{
    /// <summary>
    /// 플레이어의 스킬을 맞춘다(#195). 스킬의 규칙과 예측은 EmberKitDriver에 있고, 여기서는 그 값을 옮기기만 한다.
    /// <para>
    /// 내 PC: 스킬 요청과 돌진 보고(Reported)를 서버로 보낸다. 서버: 받은 것을 처리하고(ReceiveReport), 스킬 상태(CaptureSkills)를 바뀔 때마다,
    /// 한 번뿐인 표시(Happened)를 일어날 때마다 모두에게 보낸다. 서버가 정한 넉백은 그 캐릭터를 옮기는 PC에만 보낸다.
    /// 모두 Reliable이라 보낸 순서대로 도착한다. 위치는 PlayerMoveSync가 따로 보낸다.
    /// </para>
    /// 접속이 끊긴 캐릭터는 보고가 더 오지 않고 서버가 마저 움직인다(RoomPlayer.KeepWithoutConnection). 상태와 표시는 그대로 보낸다.
    /// </summary>
    [RequireComponent(typeof(RoomPlayer))]
    public sealed class PlayerSkillSync : NetworkBehaviour
    {
        private EmberPlayer ember;
        private EmberKitDriver kitDriver;
        private UnitMotorDriver motor;

        // 서버: 마지막으로 보내기로 한 상태.
        private EmberKitSnapshot sent;

        private void Awake()
        {
            ember = GetComponent<EmberPlayer>();
            kitDriver = GetComponent<EmberKitDriver>();
            motor = GetComponent<UnitMotorDriver>();
        }

        public override void OnStartServer()
        {
            kitDriver.Happened += OnHappened;
            motor.KnockedBack += OnKnockedBack;
        }

        public override void OnStopServer()
        {
            kitDriver.Happened -= OnHappened;
            motor.KnockedBack -= OnKnockedBack;
        }

        public override void OnStartLocalPlayer()
        {
            kitDriver.Reported += OnReported;
        }

        public override void OnStopLocalPlayer()
        {
            kitDriver.Reported -= OnReported;
        }

        // RoomPlayer와 같다. 이번 프레임에 바뀐 것까지 담으려고 LateUpdate에서 본다.
        private void LateUpdate()
        {
            if (!isServer)
            {
                return;
            }

            var now = ember.CaptureSkills();
            if (!now.EqualsExceptTime(sent))
            {
                sent = now;
                SetDirty();
            }
        }

        // 남은 시간은 꺼낸 순간의 값이므로 보낼 때마다 새로 꺼낸다.
        public override void OnSerialize(NetworkWriter writer, bool initialState)
        {
            base.OnSerialize(writer, initialState);
            writer.WriteEmberKitSnapshot(ember.CaptureSkills());
        }

        public override void OnDeserialize(NetworkReader reader, bool initialState)
        {
            base.OnDeserialize(reader, initialState);
            ember.ApplySkills(reader.ReadEmberKitSnapshot());
        }

        // ---- 서버 ----

        [Command]
        private void CmdReport(SkillReport report, NetTarget target)
        {
            kitDriver.ReceiveReport(report, target.Find());

            // 부쉈으면 MapSync가 이미 알렸다. 그 뒤에 도착하므로, 아직 부서지지 않은 상자면 받아들이지 않은 것이다.
            if (report.Action == SkillAction.ChargeHitCrate)
            {
                TargetCrateSettled(target);
            }
        }

        private void OnHappened(SkillEvent skillEvent, Component target)
        {
            RpcHappened(skillEvent, NetTarget.Of(target));
        }

        private void OnKnockedBack(Vector3 displacement, float duration)
        {
            // 접속이 끊겨 옮길 PC가 없으면 보내지 않는다.
            if (connectionToClient != null)
            {
                TargetKnockBack(displacement, duration);
            }
        }

        // ---- 클라 ----

        private void OnReported(SkillReport report, Component target)
        {
            if (NetworkClient.ready)
            {
                CmdReport(report, NetTarget.Of(target));
            }
        }

        [ClientRpc]
        private void RpcHappened(SkillEvent skillEvent, NetTarget target)
        {
            kitDriver.ApplyEvent(skillEvent, target.Find());
        }

        [TargetRpc]
        private void TargetCrateSettled(NetTarget target)
        {
            if (target.Find() is DestructibleLink crate)
            {
                crate.SettlePrediction();
            }
        }

        [TargetRpc]
        private void TargetKnockBack(Vector3 displacement, float duration)
        {
            // 서버를 겸한 PC에서 다시 적용하면 KnockedBack이 또 올라 끝없이 되풀이된다.
            if (!isServer)
            {
                Knockback.ApplyReceived(ember.PlayerUnit, displacement, duration);
            }
        }
    }
}
