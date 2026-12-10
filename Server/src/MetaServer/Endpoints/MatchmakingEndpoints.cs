using Game.Shared;
using Game.Shared.Matchmaking;
using MetaServer.Rooms;

namespace MetaServer.Endpoints;

/// <summary>클라가 부르는 매칭 경로: 빠른 참가.</summary>
public static class MatchmakingEndpoints
{
    public static IEndpointRouteBuilder MapMatchmakingEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(MetaApiPaths.QuickMatch, async (QuickMatchRequest? request, RoomService rooms, CancellationToken cancellationToken) =>
            (await rooms.QuickMatchAsync(request?.ProtocolVersion ?? 0, cancellationToken)).ToHttpResult());

        return app;
    }
}
