using Game.Shared;
using Game.Shared.GameServer;
using Game.Shared.Rooms;
using LobbyServer.GameServers;
using LobbyServer.Rooms;
using LobbyServer.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace LobbyServer.Tests.Rooms;

public sealed class RoomServiceTests
{
    private const int PortStart = 7781;

    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero));
    private readonly FakeGameServerLauncher launcher = new();
    private readonly GameServerOptions options = new()
    {
        PublicHost = "203.0.113.10",
        LobbyUrl = "http://127.0.0.1:5270",
        PortRangeStart = PortStart,
        PortRangeEnd = PortStart + 1,
        MaxPlayersPerRoom = 3,
        StartTimeoutSeconds = 30,
        HeartbeatTimeoutSeconds = 15,
        EmptyRoomTimeoutSeconds = 120,
    };

    private PortPool? ports;
    private RoomService? service;

    private PortPool Ports => ports ??= new PortPool(options.PortRangeStart, options.PortRangeEnd);

    private RoomService Service => service ??= new RoomService(new RoomRegistry(new RoomCodeGenerator()), Ports, launcher,
        Options.Create(options), time, NullLogger<RoomService>.Instance);

    [Fact]
    public async Task Create_ReturnsRoomAfterFirstWaitingReport()
    {
        var pending = Service.CreateAsync(ProtocolVersion.Current, CancellationToken.None);
        Assert.False(pending.IsCompleted);

        var (launch, _) = Assert.Single(launcher.Launched);
        Assert.True(RoomCode.IsValid(launch.RoomCode));
        Assert.Equal(PortStart, launch.Port);
        Assert.Equal(options.LobbyUrl, launch.LobbyUrl);
        Assert.Equal(64, launch.Key.Length);

        Assert.True(Report(launch, RoomState.Waiting, 0).IsSuccess);
        var result = await pending;

        Assert.True(result.IsSuccess);
        var room = result.Room!;
        Assert.Equal(launch.RoomCode, room.Code);
        Assert.Equal("203.0.113.10", room.Host);
        Assert.Equal(PortStart, room.Port);
        Assert.Equal(RoomState.Waiting, room.State);
        Assert.Equal(3, room.MaxPlayers);
    }

    [Fact]
    public async Task Create_RejectsOtherProtocolVersion()
    {
        var result = await Service.CreateAsync(ProtocolVersion.Current + 1, CancellationToken.None);

        AssertError(result, 409, LobbyErrors.VersionMismatch);
        Assert.Empty(launcher.Launched);
    }

    [Fact]
    public async Task Create_FailsWhenGameServerIsNotConfigured()
    {
        launcher.IsConfigured = false;

        var result = await Service.CreateAsync(ProtocolVersion.Current, CancellationToken.None);

        AssertError(result, 503, LobbyErrors.NoGameServer);
        Assert.Equal(Ports.Capacity, Ports.AvailableCount);
    }

    [Fact]
    public async Task Create_FailsWhenNoPortIsLeft()
    {
        await CreateReadyRoomAsync();
        await CreateReadyRoomAsync();

        var result = await Service.CreateAsync(ProtocolVersion.Current, CancellationToken.None);

        AssertError(result, 503, LobbyErrors.NoCapacity);
    }

    [Fact]
    public async Task Create_FailsAndReleasesPortWhenLaunchThrows()
    {
        launcher.FailLaunch = true;

        var result = await Service.CreateAsync(ProtocolVersion.Current, CancellationToken.None);

        AssertError(result, 503, LobbyErrors.ServerStartFailed);
        Assert.Equal(0, Service.RoomCount);
        Assert.Equal(Ports.Capacity, Ports.AvailableCount);
    }

    [Fact]
    public async Task Create_TimesOutKillsServerAndReleasesPort()
    {
        var pending = Service.CreateAsync(ProtocolVersion.Current, CancellationToken.None);
        var (_, process) = Assert.Single(launcher.Launched);

        time.Advance(options.StartTimeout + TimeSpan.FromSeconds(1));
        var result = await pending;

        AssertError(result, 503, LobbyErrors.ServerStartFailed);
        Assert.True(process.Killed);
        await process.Exited;
        Assert.Equal(0, Service.RoomCount);
        Assert.Equal(Ports.Capacity, Ports.AvailableCount);
    }

    [Fact]
    public async Task Create_FailsWhenServerExitsBeforeReady()
    {
        var pending = Service.CreateAsync(ProtocolVersion.Current, CancellationToken.None);
        var (_, process) = Assert.Single(launcher.Launched);

        process.Exit();
        var result = await pending;

        AssertError(result, 503, LobbyErrors.ServerStartFailed);
        Assert.Equal(0, Service.RoomCount);
        Assert.Equal(Ports.Capacity, Ports.AvailableCount);
    }

    [Fact]
    public async Task Find_ReturnsWaitingRoomAndAcceptsLowercaseCode()
    {
        var launch = await CreateReadyRoomAsync();

        var result = Service.Find(" " + launch.RoomCode.ToLowerInvariant() + " ", ProtocolVersion.Current);

        Assert.True(result.IsSuccess);
        Assert.Equal(launch.RoomCode, result.Room!.Code);
    }

    [Fact]
    public async Task Find_RejectsByStateCountCodeAndVersion()
    {
        var launch = await CreateReadyRoomAsync();

        AssertError(Service.Find(launch.RoomCode, null), 409, LobbyErrors.VersionMismatch);
        AssertError(Service.Find("ABC0E", ProtocolVersion.Current), 400, LobbyErrors.InvalidCode);
        AssertError(Service.Find(OtherCode(launch.RoomCode), ProtocolVersion.Current), 404, LobbyErrors.RoomNotFound);

        Report(launch, RoomState.Waiting, 3);
        AssertError(Service.Find(launch.RoomCode, ProtocolVersion.Current), 409, LobbyErrors.RoomFull);

        Report(launch, RoomState.InProgress, 2);
        AssertError(Service.Find(launch.RoomCode, ProtocolVersion.Current), 409, LobbyErrors.RoomInProgress);

        Report(launch, RoomState.Ended, 0);
        AssertError(Service.Find(launch.RoomCode, ProtocolVersion.Current), 409, LobbyErrors.RoomNotJoinable);
    }

    [Fact]
    public void Find_DoesNotReturnRoomStillStarting()
    {
        _ = Service.CreateAsync(ProtocolVersion.Current, CancellationToken.None);
        var (launch, _) = Assert.Single(launcher.Launched);

        AssertError(Service.Find(launch.RoomCode, ProtocolVersion.Current), 409, LobbyErrors.RoomNotJoinable);
    }

    [Fact]
    public async Task ReportStatus_RejectsWrongKeyAndInvalidReports()
    {
        var launch = await CreateReadyRoomAsync();

        AssertError(Service.ReportStatus(launch.RoomCode, "wrong", Status(RoomState.Waiting, 1)), 403, LobbyErrors.Forbidden);
        AssertError(Service.ReportStatus(launch.RoomCode, null, Status(RoomState.Waiting, 1)), 403, LobbyErrors.Forbidden);
        AssertError(Service.ReportStatus(OtherCode(launch.RoomCode), launch.Key, Status(RoomState.Waiting, 1)), 404,
            LobbyErrors.RoomNotFound);
        AssertError(Report(launch, RoomState.Starting, 0), 400, LobbyErrors.InvalidReport);
        AssertError(Report(launch, RoomState.Waiting, -1), 400, LobbyErrors.InvalidReport);
        AssertError(Report(launch, RoomState.Waiting, 4), 400, LobbyErrors.InvalidReport);
        AssertError(Report(launch, (RoomState)99, 0), 400, LobbyErrors.InvalidReport);
        AssertError(Service.ReportStatus(launch.RoomCode, launch.Key, null), 400, LobbyErrors.InvalidReport);
    }

    [Fact]
    public async Task ServerExitAfterReady_RemovesRoomAndFreesPort()
    {
        var launch = await CreateReadyRoomAsync();
        var process = launcher.Launched.Single().Process;

        process.Exit();
        await process.Exited;

        AssertError(Service.Find(launch.RoomCode, ProtocolVersion.Current), 404, LobbyErrors.RoomNotFound);
        Assert.Equal(Ports.Capacity, Ports.AvailableCount);
    }

    [Fact]
    public async Task Sweep_ClosesRoomThatStoppedReporting()
    {
        var launch = await CreateReadyRoomAsync();
        Report(launch, RoomState.InProgress, 2);
        var process = launcher.Launched.Single().Process;

        time.Advance(options.HeartbeatTimeout);
        Assert.Equal(0, Service.Sweep());

        time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, Service.Sweep());

        Assert.True(process.Killed);
        await process.Exited;
        Assert.Equal(0, Service.RoomCount);
    }

    [Fact]
    public async Task Sweep_ClosesWaitingRoomEmptyForTooLong()
    {
        var launch = await CreateReadyRoomAsync();
        var process = launcher.Launched.Single().Process;

        // 생존 신호는 계속 오지만 아무도 들어오지 않는다.
        for (var elapsed = 0; elapsed < options.EmptyRoomTimeoutSeconds; elapsed += 10)
        {
            time.Advance(TimeSpan.FromSeconds(10));
            Report(launch, RoomState.Waiting, 0);
            Assert.Equal(0, Service.Sweep());
        }

        time.Advance(TimeSpan.FromSeconds(1));
        Report(launch, RoomState.Waiting, 0);
        Assert.Equal(1, Service.Sweep());
        Assert.True(process.Killed);
    }

    [Fact]
    public async Task Sweep_KeepsWaitingRoomOncePlayersJoined()
    {
        var launch = await CreateReadyRoomAsync();

        for (var elapsed = 0; elapsed < options.EmptyRoomTimeoutSeconds * 2; elapsed += 10)
        {
            time.Advance(TimeSpan.FromSeconds(10));
            Report(launch, RoomState.Waiting, 1);
            Assert.Equal(0, Service.Sweep());
        }

        Assert.True(Service.Find(launch.RoomCode, ProtocolVersion.Current).IsSuccess);
    }

    [Fact]
    public async Task CloseAll_KillsEveryRoomServerAndFreesPorts()
    {
        await CreateReadyRoomAsync();
        var starting = Service.CreateAsync(ProtocolVersion.Current, CancellationToken.None);
        Assert.Equal(2, launcher.Launched.Count);

        Assert.Equal(2, Service.CloseAll("로비 서버 종료"));

        Assert.All(launcher.Launched, entry => Assert.True(entry.Process.Killed));
        Assert.False((await starting).IsSuccess);
        Assert.Equal(0, Service.RoomCount);
        Assert.Equal(Ports.Capacity, Ports.AvailableCount);
    }

    [Fact]
    public void CloseAll_WithNoRooms_DoesNothing()
    {
        Assert.Equal(0, Service.CloseAll("로비 서버 종료"));
    }

    private async Task<GameServerLaunch> CreateReadyRoomAsync()
    {
        var before = launcher.Launched.Count;
        var pending = Service.CreateAsync(ProtocolVersion.Current, CancellationToken.None);
        var launch = launcher.Launched[before].Launch;
        Assert.True(Report(launch, RoomState.Waiting, 0).IsSuccess);
        Assert.True((await pending).IsSuccess);
        return launch;
    }

    private RoomResult Report(GameServerLaunch launch, RoomState state, int playerCount)
    {
        return Service.ReportStatus(launch.RoomCode, launch.Key, Status(state, playerCount));
    }

    private static GameServerStatusReport Status(RoomState state, int playerCount)
    {
        return new GameServerStatusReport { State = state, PlayerCount = playerCount };
    }

    private static string OtherCode(string code)
    {
        return code == "22222" ? "33333" : "22222";
    }

    private static void AssertError(RoomResult result, int statusCode, string error)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(statusCode, result.StatusCode);
        Assert.Equal(error, result.Error!.Error);
    }
}
