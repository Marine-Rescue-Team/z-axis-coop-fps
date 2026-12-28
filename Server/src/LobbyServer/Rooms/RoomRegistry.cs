namespace LobbyServer.Rooms;

/// <summary>
/// 지금 열린 방의 표(메모리). 로비 서버를 다시 켜면 비워진다.
/// 스레드 안전하지 않다. <see cref="RoomService"/>가 자기 잠금 안에서만 쓴다.
/// </summary>
public sealed class RoomRegistry
{
    /// <summary>코드가 겹칠 때 다시 뽑는 횟수 상한. 31^5 가지 중 방은 수십 개라 사실상 닿지 않는다.</summary>
    private const int MaxCodeAttempts = 32;

    private readonly Dictionary<string, Room> rooms = new(StringComparer.Ordinal);
    private readonly RoomCodeGenerator codes;

    public RoomRegistry(RoomCodeGenerator codes)
    {
        this.codes = codes;
    }

    public int Count => rooms.Count;

    /// <summary>겹치지 않는 코드를 골라 방을 만들고 표에 넣는다.</summary>
    public Room Add(Func<string, Room> create)
    {
        for (var attempt = 0; attempt < MaxCodeAttempts; attempt++)
        {
            var code = codes.Next();
            if (rooms.ContainsKey(code))
            {
                continue;
            }

            var room = create(code);
            rooms.Add(code, room);
            return room;
        }

        throw new InvalidOperationException("겹치지 않는 방 코드를 만들지 못했다.");
    }

    public bool TryGet(string code, out Room room)
    {
        return rooms.TryGetValue(code, out room!);
    }

    /// <summary>표에 있는 그 방이면 뺀다. 같은 코드의 다른 방이면 빼지 않는다.</summary>
    public bool Remove(Room room)
    {
        return rooms.TryGetValue(room.Code, out var current) && ReferenceEquals(current, room) && rooms.Remove(room.Code);
    }

    /// <summary>지금 방들을 복사해 돌려준다.</summary>
    public List<Room> Snapshot()
    {
        return [.. rooms.Values];
    }
}
