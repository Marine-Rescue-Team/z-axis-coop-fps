using Game.Shared.Rooms;
using LobbyServer.GameServers;

namespace LobbyServer.Rooms;

/// <summary>
/// 로비 서버가 아는 방 하나. 변하는 값은 <see cref="RoomService"/>가 자기 잠금 안에서만 읽고 쓴다.
/// </summary>
public sealed class Room
{
    // 빠른 참가로 배정했지만 아직 방 서버 인원 보고에 잡히지 않은 자리. 값은 만료 시각이고 오래된 것부터 들어 있다.
    private readonly List<DateTimeOffset> reservations = [];

    public Room(string code, int port, string key, int maxPlayers, bool isPublic, DateTimeOffset createdAt)
    {
        Code = code;
        Port = port;
        Key = key;
        MaxPlayers = maxPlayers;
        IsPublic = isPublic;
        CreatedAt = createdAt;
        LastReportAt = createdAt;
    }

    public string Code { get; }
    public int Port { get; }

    /// <summary>이 방 서버만 아는 보고 키.</summary>
    public string Key { get; }

    public int MaxPlayers { get; }

    /// <summary>빠른 참가로 모르는 사람을 넣을 수 있는 방인지. 방 만들기로 연 친구용 방은 false.</summary>
    public bool IsPublic { get; }

    public DateTimeOffset CreatedAt { get; }

    public RoomState State { get; internal set; } = RoomState.Starting;

    /// <summary>방 서버가 마지막으로 보고한 인원.</summary>
    public int PlayerCount { get; internal set; }

    /// <summary>마지막 보고 시각. 준비 전에는 만든 시각.</summary>
    public DateTimeOffset LastReportAt { get; internal set; }

    /// <summary>인원이 0명이 된 시각. 1명 이상이거나 아직 보고가 없으면 null.</summary>
    public DateTimeOffset? EmptySince { get; internal set; }

    internal IGameServerProcess? Process { get; set; }

    /// <summary>포트를 돌려줬는지. 프로세스 종료와 실행 실패가 겹쳐도 한 번만 돌려주기 위해 둔다.</summary>
    internal bool Released { get; set; }

    /// <summary>준비되면 true, 준비 전에 끝나면 false로 완료된다.</summary>
    internal TaskCompletionSource<bool> Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// 만료되지 않은 예약 수. 만료된 예약은 여기서 지운다.
    /// 준비 중에는 만료시키지 않는다. 예약한 사람은 준비를 기다리는 중이고, 준비되면 <see cref="RestartReservations"/>로 다시 센다.
    /// </summary>
    internal int ActiveReservations(DateTimeOffset now)
    {
        if (State != RoomState.Starting)
        {
            reservations.RemoveAll(expiresAt => expiresAt <= now);
        }

        return reservations.Count;
    }

    /// <summary>모든 예약의 만료 시각을 expiresAt으로 다시 정한다. 방이 준비된 순간에 부른다.</summary>
    internal void RestartReservations(DateTimeOffset expiresAt)
    {
        for (var i = 0; i < reservations.Count; i++)
        {
            reservations[i] = expiresAt;
        }
    }

    /// <summary>보고된 인원과 예약을 합친 인원. 빠른 참가와 가득 참 판정은 이 값을 쓴다.</summary>
    internal int OccupiedSeats(DateTimeOffset now)
    {
        return PlayerCount + ActiveReservations(now);
    }

    internal void Reserve(DateTimeOffset expiresAt)
    {
        reservations.Add(expiresAt);
    }

    /// <summary>보고에서 인원이 늘어난 만큼 오래된 예약부터 지운다(예약한 사람이 들어온 것으로 본다).</summary>
    internal void ConsumeReservations(int joined)
    {
        reservations.RemoveRange(0, Math.Min(joined, reservations.Count));
    }
}
