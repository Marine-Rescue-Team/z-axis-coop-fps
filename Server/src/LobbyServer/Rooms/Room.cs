using Game.Shared.Rooms;
using LobbyServer.GameServers;

namespace LobbyServer.Rooms;

/// <summary>
/// 로비 서버가 아는 방 하나. 변하는 값은 <see cref="RoomService"/>가 자기 잠금 안에서만 읽고 쓴다.
/// </summary>
public sealed class Room
{
    public Room(string code, int port, string key, int maxPlayers, DateTimeOffset createdAt)
    {
        Code = code;
        Port = port;
        Key = key;
        MaxPlayers = maxPlayers;
        CreatedAt = createdAt;
        LastReportAt = createdAt;
    }

    public string Code { get; }
    public int Port { get; }

    /// <summary>이 방 서버만 아는 보고 키.</summary>
    public string Key { get; }

    public int MaxPlayers { get; }

    public DateTimeOffset CreatedAt { get; }

    public RoomState State { get; internal set; } = RoomState.Starting;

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

}
