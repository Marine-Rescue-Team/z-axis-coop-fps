using Mirror;

namespace Game.Net
{
    /// <summary>클라 → 서버: 접속하자마자 보내는 입장 요청. 서버가 받아들여야 씬을 연다.</summary>
    public struct JoinRequestMessage : NetworkMessage
    {
        public int ProtocolVersion;
    }

    /// <summary>서버 → 클라: 입장 요청의 답. None이면 입장.</summary>
    public struct JoinResponseMessage : NetworkMessage
    {
        public RoomNotice Refusal;
    }

    /// <summary>클라 → 서버: 판 시작 요청. 방장이 보낸 것만 받아들인다.</summary>
    public struct StartMatchMessage : NetworkMessage
    {
    }

    /// <summary>클라 → 서버: 패배한 판의 재시작 요청. 방장이 보낸 것만 받아들인다.</summary>
    public struct RestartMatchMessage : NetworkMessage
    {
    }

    /// <summary>클라 → 서버: 스스로 나간다. 서버가 연결을 끊는다. 방장이면 방이 끝난다(그냥 끊긴 것과 구분한다).</summary>
    public struct LeaveRoomMessage : NetworkMessage
    {
    }

    /// <summary>서버 → 모두: 방이 끝났다. 받은 클라는 연결을 끊는다.</summary>
    public struct RoomClosedMessage : NetworkMessage
    {
        public RoomNotice Reason;
    }
}
