using Game.Core;
using Game.MatchFlow;
using Game.Runtime;
using Mirror;
using UnityEngine;

namespace Game.Net
{
    /// <summary>
    /// 플레이어의 사격과 재장전을 맞춘다(#193). 무엇을 어떻게 처리하는지는 PlayerWeapon이 정하고, 여기서는 전하기만 한다.
    /// 쏜 PC의 보고(Reported)를 서버의 같은 캐릭터에, 서버의 결과(Judged)를 모든 PC에 빠짐없이 순서대로 보낸다(Reliable).
    /// 진짜 유닛은 받은 결과를 무시하므로 서버를 겸한 PC에서도 두 번 적용되지 않는다.
    /// <para>
    /// 접속하거나 재시작으로 유닛이 바뀌면 유닛 번호와 탄·재장전 상태를 RoomPlayer의 상태와 한 메시지로 보낸다. 받는 쪽은 컴포넌트 순서로 풀므로
    /// 프리팹에서 RoomPlayer보다 뒤에 있어야 새 복제 유닛에 적용된다. 상태는 보내는 순간에 꺼내므로, 먼저 도착한 결과는 이미 들어 있고 나중 결과는 뒤에 온다.
    /// </para>
    /// 보고에는 쏜 PC가 아는 유닛 번호를 붙인다. 재시작 전에 떠난 보고가 늦게 와서 새 유닛의 탄을 쓰거나 피해를 주지 않게 서버가 버린다.
    /// </summary>
    [RequireComponent(typeof(RoomPlayer))]
    public sealed class PlayerWeaponSync : NetworkBehaviour
    {
        private EmberPlayer ember;
        private PlayerWeapon weapon;

        // 클라: 지금 복제 유닛의 번호(PlayerSnapshot.UnitSerial).
        private int unitSerial;

        private void Awake()
        {
            ember = GetComponent<EmberPlayer>();
            weapon = GetComponent<PlayerWeapon>();
        }

        public override void OnStartServer()
        {
            weapon.Judged += OnJudged;
            weapon.AttackChanged += OnAttackChanged;
        }

        public override void OnStopServer()
        {
            weapon.Judged -= OnJudged;
            weapon.AttackChanged -= OnAttackChanged;
        }

        public override void OnStartLocalPlayer()
        {
            weapon.Reported += OnReported;
        }

        public override void OnStopLocalPlayer()
        {
            weapon.Reported -= OnReported;
        }

        public override void OnSerialize(NetworkWriter writer, bool initialState)
        {
            base.OnSerialize(writer, initialState);
            writer.WriteInt(ember.CaptureSnapshot().UnitSerial);
            writer.WriteWeaponState(weapon.CaptureState());
        }

        public override void OnDeserialize(NetworkReader reader, bool initialState)
        {
            base.OnDeserialize(reader, initialState);
            unitSerial = reader.ReadInt();
            weapon.ApplyState(reader.ReadWeaponState());
        }

        private void OnReported(WeaponReport report, Component target)
        {
            CmdReport(unitSerial, report, NetTarget.Of(target));
        }

        [Command]
        private void CmdReport(int reportedUnit, WeaponReport report, NetTarget target)
        {
            if (reportedUnit == ember.CaptureSnapshot().UnitSerial)
            {
                weapon.ReceiveReport(report, target.Find());
            }
        }

        private void OnJudged(WeaponVerdict verdict)
        {
            RpcJudged(verdict);
        }

        [ClientRpc]
        private void RpcJudged(WeaponVerdict verdict)
        {
            weapon.ApplyVerdict(verdict);
        }

        // 새 유닛의 무기로 바뀌었다. RoomPlayer도 같은 프레임의 LateUpdate에서 새 유닛을 보내기로 하므로 함께 나간다.
        private void OnAttackChanged(PlayerWeapon changed)
        {
            SetDirty();
        }
    }
}
