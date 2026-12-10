namespace Game.Shared.Rooms
{
    /// <summary>방의 상태. 메타 서버와 방 서버가 같은 값을 쓴다. JSON에는 숫자로 나간다.</summary>
    public enum RoomState
    {
        /// <summary>메타 서버가 방 서버 프로세스를 띄웠고 아직 준비 보고를 받지 못했다.</summary>
        Starting = 0,

        /// <summary>방 서버가 접속을 받는다. 판은 시작 전이다.</summary>
        Waiting = 1,

        /// <summary>판이 진행 중이다. 새로 들어올 수 없다(판이 시작되면 코어가 플레이어 추가를 막는다).</summary>
        InProgress = 2,

        /// <summary>방이 끝났다. 곧 프로세스가 종료되고 코드가 회수된다.</summary>
        Ended = 3,
    }
}
