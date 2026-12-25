using Game.Core;
using Game.MatchFlow;
using Game.Runtime;
using Mirror;
using UnityEngine;

namespace Game.Net
{
    /// <summary>
    /// 접속한 플레이어의 캐릭터(NetEmberPlayer 프리팹). 엠버 프리팹에 네트워크만 더한 것이며, 네트워크 없는 씬은 원래 프리팹을 쓴다.
    /// 클라: 내 캐릭터를 정하고(PlayerLocality), 판이 진행 중일 때만 이동·무기·스킬 입력을 켠다.
    /// 서버: 접속 중에는 위치를 그 PC가 정하고(MovedRemotely), 끊기면 서버가 움직인다.
    /// 플레이어 상태(체력, 쓰러짐, 게이지)는 서버가 보내고 클라의 EmberPlayer가 받아 복제 유닛을 만든다(#194). 이 유닛이 없으면 내 캐릭터도 움직이지 않는다.
    /// 위치와 자세는 PlayerMoveSync(#190)가 맞춘다. 사격·스킬 전송은 #193, #195에서 더한다.
    /// </summary>
    [RequireComponent(typeof(EmberPlayer), typeof(PlayerLocality))]
    public sealed class RoomPlayer : NetworkBehaviour
    {
        private PlayerLocality locality;
        private PlayerMoveInput moveInput;
        private PlayerSkillInput skillInput;
        private PlayerWeapon weapon;
        private UnitMotorDriver motor;

        // 서버: 마지막으로 보내기로 한 상태.
        private PlayerSnapshot sent;

        /// <summary>판에 이어지는 캐릭터. 유닛은 재시작마다 바뀌므로 Ember.PlayerUnit으로 그때그때 읽는다.</summary>
        public EmberPlayer Ember { get; private set; }

        private void Awake()
        {
            Ember = GetComponent<EmberPlayer>();
            locality = GetComponent<PlayerLocality>();
            moveInput = GetComponent<PlayerMoveInput>();
            skillInput = GetComponent<PlayerSkillInput>();
            weapon = GetComponent<PlayerWeapon>();
            motor = GetComponent<UnitMotorDriver>();
        }

        public override void OnStartServer()
        {
            motor.MovedRemotely = true;
        }

        public override void OnStartClient()
        {
            // 남의 캐릭터는 이 PC에서 중력이나 충돌로 움직이지 않는다. 위치는 받은 값으로 옮긴다(#190).
            if (!isServer && !isLocalPlayer)
            {
                motor.enabled = false;
            }
        }

        public override void OnStartLocalPlayer()
        {
            motor.enabled = true;
            locality.IsLocalPlayer = true;
            ApplyInput();
        }

        public override void OnStopLocalPlayer()
        {
            locality.IsLocalPlayer = false;
        }

        /// <summary>서버: 접속이 끊겼다. 캐릭터는 판에 남고, 아무 키도 누르지 않는 플레이어처럼 서버가 움직인다(#297).</summary>
        [Server]
        public void KeepWithoutConnection()
        {
            weapon.ResetReports();
            motor.MovedRemotely = false;
        }

        private void Update()
        {
            if (isLocalPlayer)
            {
                ApplyInput();
            }
        }

        // 판이 이번 프레임에 바꾼 것(재시작, 부활)까지 담으려고 LateUpdate에서 본다. Mirror는 그 뒤에 보낸다.
        private void LateUpdate()
        {
            if (!isServer)
            {
                return;
            }

            var now = Ember.CaptureSnapshot();
            if (!now.EqualsExceptTime(sent))
            {
                sent = now;
                SetDirty();
            }
        }

        // 남은 무적 시간은 꺼낸 순간의 값이므로 보낼 때마다 새로 꺼낸다. 나중에 들어온 사람도 그때의 값을 받는다.
        public override void OnSerialize(NetworkWriter writer, bool initialState)
        {
            base.OnSerialize(writer, initialState);
            writer.WritePlayerSnapshot(Ember.CaptureSnapshot());
        }

        public override void OnDeserialize(NetworkReader reader, bool initialState)
        {
            base.OnDeserialize(reader, initialState);
            Ember.ApplySnapshot(reader.ReadPlayerSnapshot());
        }

        // 대기 중과 끝난 뒤에는 입력을 끈다. 복제 유닛에 붙은 EmberPlayer는 늘 진행 중으로 보므로(RefreshReplica) 매 프레임 맞춘다.
        private void ApplyInput()
        {
            var playing = MatchSync.Current != null && MatchSync.Current.State == MatchState.InProgress;
            SetEnabled(moveInput, playing);
            SetEnabled(skillInput, playing);
            SetEnabled(weapon, playing);
        }

        private static void SetEnabled(Behaviour target, bool value)
        {
            if (target != null && target.enabled != value)
            {
                target.enabled = value;
            }
        }
    }
}
