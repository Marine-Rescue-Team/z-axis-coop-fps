using Game.Shared.Rooms;
using LobbyServer.Rooms;

namespace LobbyServer.Matchmaking;

/// <summary>
/// 빠른 참가가 넣을 방을 고르는 규칙.
/// 후보: 공개 방이고, 대기 중이거나 준비 중이며, 보고 인원과 예약을 합쳐 자리가 남은 방.
/// 순서: 사람이 많은 방부터(방을 빨리 채워 판을 시작하게), 같으면 먼저 열린 방.
/// 준비 중인 방도 후보에 넣어, 동시에 들어온 사람들이 각자 새 방을 열지 않고 한 방에 모이게 한다.
/// </summary>
public static class QuickMatchPolicy
{
    /// <summary>넣을 방. 없으면 null. <see cref="RoomService"/>의 잠금 안에서 부른다.</summary>
    public static Room? Choose(IEnumerable<Room> rooms, DateTimeOffset now)
    {
        Room? best = null;
        var bestSeats = -1;
        foreach (var room in rooms)
        {
            if (!room.IsPublic || room.Released || room.State is not (RoomState.Waiting or RoomState.Starting))
            {
                continue;
            }

            var seats = room.OccupiedSeats(now);
            if (seats >= room.MaxPlayers)
            {
                continue;
            }

            if (best == null || seats > bestSeats || (seats == bestSeats && room.CreatedAt < best.CreatedAt))
            {
                best = room;
                bestSeats = seats;
            }
        }

        return best;
    }
}
