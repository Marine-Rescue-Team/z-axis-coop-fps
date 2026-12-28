using Game.Shared;
using Game.Shared.GameServer;
using LobbyServer.Rooms;
using Microsoft.AspNetCore.Mvc;

namespace LobbyServer.Endpoints;

/// <summary>방 서버가 부르는 경로. 방마다 다른 보고 키(헤더)로 자기 방만 보고할 수 있다.</summary>
public static class GameServerEndpoints
{
    public static IEndpointRouteBuilder MapGameServerEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(LobbyApiPaths.GameServerStatus("{code}"),
            (string code, [FromHeader(Name = GameServerArgs.KeyHeader)] string? key, GameServerStatusReport? report,
                RoomService rooms) => rooms.ReportStatus(code, key, report).ToHttpResult());

        return app;
    }
}
