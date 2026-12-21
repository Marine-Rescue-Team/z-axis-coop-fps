using Game.Shared;
using Game.Shared.Rooms;
using LobbyServer.Rooms;

namespace LobbyServer.Endpoints;

/// <summary>클라가 부르는 방 경로: 방 만들기, 코드로 찾기.</summary>
public static class RoomEndpoints
{
    public static IEndpointRouteBuilder MapRoomEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(LobbyApiPaths.Rooms, async (CreateRoomRequest? request, RoomService rooms, CancellationToken cancellationToken) =>
            (await rooms.CreateAsync(request?.ProtocolVersion ?? 0, cancellationToken)).ToHttpResult());

        app.MapGet(LobbyApiPaths.Rooms + "/{code}", (string code, int? protocolVersion, RoomService rooms) =>
            rooms.Find(code, protocolVersion).ToHttpResult());

        return app;
    }

    internal static IResult ToHttpResult(this RoomResult result)
    {
        if (result.Error != null)
        {
            return Results.Json(result.Error, statusCode: result.StatusCode);
        }

        return result.Room != null ? Results.Json(result.Room, statusCode: result.StatusCode) : Results.StatusCode(result.StatusCode);
    }
}
