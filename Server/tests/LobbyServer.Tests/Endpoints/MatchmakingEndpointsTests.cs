using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Game.Shared;
using Game.Shared.GameServer;
using Game.Shared.Matchmaking;
using Game.Shared.Rooms;
using LobbyServer.GameServers;
using LobbyServer.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LobbyServer.Tests.Endpoints;

public sealed class MatchmakingEndpointsTests : IDisposable
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true, PropertyNamingPolicy = null };

    private readonly FakeGameServerLauncher launcher = new();
    private readonly WebApplicationFactory<Program> factory;

    public MatchmakingEndpointsTests()
    {
        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.Replace(ServiceDescriptor.Singleton<IGameServerLauncher>(launcher))));
    }

    public void Dispose()
    {
        factory.Dispose();
    }

    [Fact]
    public async Task QuickMatch_TwoPlayersLandInSameRoom()
    {
        using var client = factory.CreateClient();
        launcher.OnLaunched = launch => _ = Task.Run(async () =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, LobbyApiPaths.GameServerStatus(launch.RoomCode))
            {
                Content = JsonContent.Create(new GameServerStatusReport { State = RoomState.Waiting, PlayerCount = 0 },
                    options: Json),
            };
            request.Headers.Add(GameServerArgs.KeyHeader, launch.Key);
            (await client.SendAsync(request)).EnsureSuccessStatusCode();
        });

        var first = await QuickMatchAsync(client);
        var second = await QuickMatchAsync(client);

        Assert.Equal(first.Code, second.Code);
        Assert.Single(launcher.Launched);
    }

    [Fact]
    public async Task QuickMatch_WithoutBody_IsVersionMismatch()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsync(LobbyApiPaths.QuickMatch, JsonContent.Create(new { }));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(LobbyErrors.VersionMismatch, (await response.Content.ReadFromJsonAsync<ErrorResponse>(Json))!.Error);
    }

    private static async Task<RoomInfo> QuickMatchAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync(LobbyApiPaths.QuickMatch,
            new QuickMatchRequest { ProtocolVersion = ProtocolVersion.Current }, Json);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RoomInfo>(Json))!;
    }
}
