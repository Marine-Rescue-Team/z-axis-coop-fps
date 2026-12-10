using System;
using Game.Shared.Rooms;

namespace Game.Shared.GameServer
{
    /// <summary>
    /// 방 서버 → 메타 서버 상태 보고. 준비가 끝나면 Waiting으로 처음 보내고, 그 뒤 상태나 인원이 바뀔 때와
    /// 생존 신호로 주기적으로(메타 서버의 응답 없음 판정 시간보다 짧게) 보낸다.
    /// 판이 끝나 프로세스를 닫기 직전에는 Ended를 보낸다.
    /// </summary>
    [Serializable]
    public sealed class GameServerStatusReport
    {
        /// <summary>Waiting, InProgress, Ended 중 하나. Starting은 보내지 않는다.</summary>
        public RoomState State;

        /// <summary>지금 접속 인원. 0 이상, 방 최대 인원 이하.</summary>
        public int PlayerCount;
    }
}
