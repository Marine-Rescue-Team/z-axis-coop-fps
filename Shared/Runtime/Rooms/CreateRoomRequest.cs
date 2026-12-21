using System;

namespace Game.Shared.Rooms
{
    /// <summary>방 만들기 요청(POST /rooms). 싱글도 1인 방으로 같은 요청을 쓴다.</summary>
    [Serializable]
    public sealed class CreateRoomRequest
    {
        /// <summary>요청한 클라의 <see cref="Shared.ProtocolVersion.Current"/>.</summary>
        public int ProtocolVersion;
    }
}
