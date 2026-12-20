using Game.Shared;
using Game.Shared.Rooms;

namespace LobbyServer.Rooms;

/// <summary>방 요청의 결과. 성공이면 Room, 실패면 Error와 HTTP 상태 코드.</summary>
public readonly record struct RoomResult(RoomInfo? Room, ErrorResponse? Error, int StatusCode)
{
    public bool IsSuccess => Error == null;

    public static RoomResult Ok(RoomInfo room)
    {
        return new RoomResult(room, null, StatusCodes.Status200OK);
    }

    public static RoomResult NoContent()
    {
        return new RoomResult(null, null, StatusCodes.Status204NoContent);
    }

    public static RoomResult Fail(int statusCode, string error, string message)
    {
        return new RoomResult(null, new ErrorResponse { Error = error, Message = message }, statusCode);
    }
}
