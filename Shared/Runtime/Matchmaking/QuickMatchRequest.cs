using System;

namespace Game.Shared.Matchmaking
{
    /// <summary>
    /// 빠른 참가 요청(POST /matchmaking/quick). 응답은 <see cref="Rooms.RoomInfo"/>다.
    /// 자리가 남은 공개 방에 넣고, 없으면 새 공개 방을 연다. 방 만들기(/rooms)로 연 친구용 방에는 넣지 않는다.
    /// </summary>
    [Serializable]
    public sealed class QuickMatchRequest
    {
        /// <summary>요청한 클라의 <see cref="Shared.ProtocolVersion.Current"/>.</summary>
        public int ProtocolVersion;
    }
}
