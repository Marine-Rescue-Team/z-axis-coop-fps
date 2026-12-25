using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Game.Shared;
using Game.Shared.GameServer;
using Game.Shared.Rooms;
using LobbyServer.GameServers;
using LobbyServer.Tests.Support;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LobbyServer.Tests.Endpoints;

/// <summary>
/// HTTP로 방 만들기 → 방 서버 준비 보고 → 코드로 찾기를 끝까지 확인한다.
/// 가짜 방 서버는 띄워지면 실제 방 서버처럼 보고 경로에 키를 담아 Waiting을 보낸다.
/// </summary>
public sealed class RoomEndpointsTests : IDisposable
{
    // 서버와 같은 규칙: 공유 형식의 public 필드를 이름 그대로.
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true, PropertyNamingPolicy = null };

    private readonly FakeGameServerLauncher launcher = new();
    private readonly WebApplicationFactory<Program> factory;

    public RoomEndpointsTests()
    {
        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("GameServer:PublicHost", "203.0.113.10");
            builder.ConfigureServices(services => services.Replace(ServiceDescriptor.Singleton<IGameServerLauncher>(launcher)));
        });
    }

    public void Dispose()
    {
        factory.Dispose();
    }

    [Fact]
    public async Task CreateThenFind_ReturnsJoinableRoom()
    {
        using var client = factory.CreateClient();
        launcher.OnLaunched = launch => _ = Task.Run(() => SendStatusAsync(client, launch, RoomState.Waiting, 0));

        var created = await client.PostAsJsonAsync(LobbyApiPaths.Rooms,
            new CreateRoomRequest { ProtocolVersion = ProtocolVersion.Current }, Json);

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var raw = await created.Content.ReadAsStringAsync();
        Assert.Contains("\"Code\":", raw);
        var room = JsonSerializer.Deserialize<RoomInfo>(raw, Json)!;
        Assert.Equal("203.0.113.10", room.Host);
        Assert.Equal(7781, room.Port);
        Assert.Equal(RoomState.Waiting, room.State);

        var found = await client.GetAsync(
            $"{LobbyApiPaths.Room(room.Code.ToLowerInvariant())}?{LobbyApiPaths.ProtocolVersionQuery}={ProtocolVersion.Current}");

        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        Assert.Equal(room.Code, (await found.Content.ReadFromJsonAsync<RoomInfo>(Json))!.Code);
    }

    [Fact]
    public async Task Find_UnknownRoom_ReturnsErrorBody()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{LobbyApiPaths.Room("22222")}?{LobbyApiPaths.ProtocolVersionQuery}={ProtocolVersion.Current}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>(Json);
        Assert.Equal(LobbyErrors.RoomNotFound, error!.Error);
    }

    [Fact]
    public async Task Create_WithoutBody_IsVersionMismatch()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsync(LobbyApiPaths.Rooms, JsonContent.Create(new { }));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(LobbyErrors.VersionMismatch, (await response.Content.ReadFromJsonAsync<ErrorResponse>(Json))!.Error);
    }

    [Fact]
    public async Task StatusReport_WithWrongKey_IsForbidden()
    {
        using var client = factory.CreateClient();
        launcher.OnLaunched = launch => _ = Task.Run(() => SendStatusAsync(client, launch, RoomState.Waiting, 0));
        var created = await client.PostAsJsonAsync(LobbyApiPaths.Rooms,
            new CreateRoomRequest { ProtocolVersion = ProtocolVersion.Current }, Json);
        var room = (await created.Content.ReadFromJsonAsync<RoomInfo>(Json))!;

        using var request = new HttpRequestMessage(HttpMethod.Post, LobbyApiPaths.GameServerStatus(room.Code))
        {
            Content = JsonContent.Create(new GameServerStatusReport { State = RoomState.InProgress, PlayerCount = 1 },
                options: Json),
        };
        request.Headers.Add(GameServerArgs.KeyHeader, "wrong");
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task HostStop_KillsRunningRoomServers()
    {
        using var client = factory.CreateClient();
        launcher.OnLaunched = launch => _ = Task.Run(() => SendStatusAsync(client, launch, RoomState.Waiting, 0));
        var created = await client.PostAsJsonAsync(LobbyApiPaths.Rooms,
            new CreateRoomRequest { ProtocolVersion = ProtocolVersion.Current }, Json);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var process = Assert.Single(launcher.Launched).Process;
        Assert.False(process.Killed);

        // 로비 서버가 꺼질 때(Ctrl+C 등) 띄운 방 서버가 남지 않아야 한다.
        await factory.Services.GetRequiredService<Microsoft.Extensions.Hosting.IHost>().StopAsync();

        Assert.True(process.Killed);
    }

    private static async Task SendStatusAsync(HttpClient client, GameServerLaunch launch, RoomState state, int playerCount)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, LobbyApiPaths.GameServerStatus(launch.RoomCode))
        {
            Content = JsonContent.Create(new GameServerStatusReport { State = state, PlayerCount = playerCount },
                options: Json),
        };
        request.Headers.Add(GameServerArgs.KeyHeader, launch.Key);
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
    }
}
