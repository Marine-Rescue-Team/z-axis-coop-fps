using Game.Shared;
using Game.Shared.GameServer;
using Game.Shared.Rooms;
using LobbyServer.GameServers;
using LobbyServer.Rooms;
using LobbyServer.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace LobbyServer.Tests.Matchmaking;

public sealed class QuickMatchTests
{
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero));
    private readonly FakeGameServerLauncher launcher = new();
    private readonly GameServerOptions options = new()
    {
        PortRangeStart = 7781,
        PortRangeEnd = 7785,
        MaxPlayersPerRoom = 3,
        StartTimeoutSeconds = 30,
        HeartbeatTimeoutSeconds = 15,
        EmptyRoomTimeoutSeconds = 120,
        JoinReservationSeconds = 15,
    };

    private RoomService? service;

    private RoomService Service => service ??= new RoomService(new RoomRegistry(new RoomCodeGenerator()),
        new PortPool(options.PortRangeStart, options.PortRangeEnd), launcher, Options.Create(options), time,
        NullLogger<RoomService>.Instance);

    [Fact]
    public async Task OpensPublicRoomWhenNoneIsOpen()
    {
        var pending = Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);
        var launch = ReportReady(0);

        var result = await pending;

        Assert.True(result.IsSuccess);
        Assert.Equal(launch.RoomCode, result.Room!.Code);
        Assert.Equal(RoomState.Waiting, result.Room.State);
    }

    [Fact]
    public async Task JoinsOpenPublicRoomWithoutStartingAnother()
    {
        var first = await QuickMatchReadyAsync();

        var second = await Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);

        Assert.True(second.IsSuccess);
        Assert.Equal(first, second.Room!.Code);
        Assert.Single(launcher.Launched);
    }

    [Fact]
    public async Task NeverPutsStrangersIntoFriendRooms()
    {
        var create = Service.CreateAsync(ProtocolVersion.Current, CancellationToken.None);
        var friendRoom = ReportReady(0).RoomCode;
        await create;

        var pending = Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);
        var publicRoom = ReportReady(1).RoomCode;
        var result = await pending;

        Assert.NotEqual(friendRoom, publicRoom);
        Assert.Equal(publicRoom, result.Room!.Code);
    }

    [Fact]
    public async Task ReservationsStopOverfillingBeforeServerReportsPlayers()
    {
        var first = await QuickMatchReadyAsync();
        var second = await Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);
        var third = await Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);
        Assert.Equal(first, second.Room!.Code);
        Assert.Equal(first, third.Room!.Code);

        // 방 서버는 아직 0명이라고 보고했지만 세 자리가 예약돼 있어 네 번째는 새 방으로 간다.
        var fourth = Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);
        var other = ReportReady(1).RoomCode;

        Assert.NotEqual(first, other);
        Assert.Equal(other, (await fourth).Room!.Code);
        AssertError(Service.Find(first, ProtocolVersion.Current), LobbyErrors.RoomFull);
    }

    [Fact]
    public async Task ExpiredReservationsFreeTheSeats()
    {
        var first = await QuickMatchReadyAsync();
        await Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);
        await Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);
        AssertError(Service.Find(first, ProtocolVersion.Current), LobbyErrors.RoomFull);

        // 예약한 사람이 들어오지 않은 채 예약 시간이 지났다. 생존 신호는 계속 온다.
        time.Advance(options.JoinReservation + TimeSpan.FromSeconds(1));
        Report(0, RoomState.Waiting, 0);

        var again = await Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);
        Assert.Equal(first, again.Room!.Code);
    }

    [Fact]
    public async Task ReportedPlayersReplaceTheirReservations()
    {
        var first = await QuickMatchReadyAsync();
        await Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);

        // 예약한 두 명이 실제로 들어왔다. 예약 2 + 인원 2로 겹쳐 세지 않으므로 한 자리가 남는다.
        Report(0, RoomState.Waiting, 2);

        var third = await Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);
        Assert.Equal(first, third.Room!.Code);
        Assert.Single(launcher.Launched);
    }

    [Fact]
    public async Task SimultaneousRequestsShareOneStartingRoom()
    {
        var a = Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);
        var b = Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);
        Assert.Single(launcher.Launched);
        Assert.False(b.IsCompleted);

        var launch = ReportReady(0);

        Assert.Equal(launch.RoomCode, (await a).Room!.Code);
        Assert.Equal(launch.RoomCode, (await b).Room!.Code);
    }

    [Fact]
    public async Task ReservationsMadeWhileStartingSurviveSlowStart()
    {
        var a = Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);
        var b = Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);
        var c = Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);

        // 준비가 예약 시간보다 오래 걸렸다.
        time.Advance(options.JoinReservation + TimeSpan.FromSeconds(5));
        var launch = ReportReady(0);
        await Task.WhenAll(a, b, c);

        AssertError(Service.Find(launch.RoomCode, ProtocolVersion.Current), LobbyErrors.RoomFull);
    }

    [Fact]
    public async Task WaitersFailWhenSharedRoomNeverBecomesReady()
    {
        var a = Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);
        var b = Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);

        time.Advance(options.StartTimeout + TimeSpan.FromSeconds(1));

        AssertError(await a, LobbyErrors.ServerStartFailed);
        AssertError(await b, LobbyErrors.ServerStartFailed);
        Assert.True(launcher.Launched.Single().Process.Killed);
        Assert.Equal(0, Service.RoomCount);
    }

    [Fact]
    public async Task SkipsRoomsInProgressAndPrefersFullerRoom()
    {
        var started = await QuickMatchReadyAsync();
        Report(0, RoomState.InProgress, 1);

        var pendingSecond = Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);
        var second = ReportReady(1).RoomCode;
        await pendingSecond;
        Assert.NotEqual(started, second);

        // 1번 방이 판을 끝내고 다시 대기로 돌아왔다(빈 방). 2번 방은 1명이 예약돼 있다.
        Report(0, RoomState.Waiting, 0);

        var next = await Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);
        Assert.Equal(second, next.Room!.Code);
    }

    [Fact]
    public async Task CancelledCreatorDoesNotKillSharedRoom()
    {
        using var cancel = new CancellationTokenSource();
        var creator = Service.QuickMatchAsync(ProtocolVersion.Current, cancel.Token);
        var waiter = Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);

        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => creator);
        Assert.False(launcher.Launched.Single().Process.Killed);

        var launch = ReportReady(0);
        Assert.Equal(launch.RoomCode, (await waiter).Room!.Code);
    }

    [Fact]
    public async Task SweepClosesPublicRoomLeftStartingAfterCancel()
    {
        using var cancel = new CancellationTokenSource();
        var creator = Service.QuickMatchAsync(ProtocolVersion.Current, cancel.Token);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => creator);

        time.Advance(options.StartTimeout);
        Assert.Equal(0, Service.Sweep());

        time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, Service.Sweep());
        Assert.True(launcher.Launched.Single().Process.Killed);
        Assert.Equal(0, Service.RoomCount);
    }

    [Fact]
    public async Task RejectsOtherProtocolVersion()
    {
        AssertError(await Service.QuickMatchAsync(ProtocolVersion.Current + 1, CancellationToken.None),
            LobbyErrors.VersionMismatch);
        Assert.Empty(launcher.Launched);
    }

    private async Task<string> QuickMatchReadyAsync()
    {
        var pending = Service.QuickMatchAsync(ProtocolVersion.Current, CancellationToken.None);
        var code = ReportReady(launcher.Launched.Count - 1).RoomCode;
        Assert.True((await pending).IsSuccess);
        return code;
    }

    /// <summary>index번째로 띄운 방 서버가 준비를 보고한다(대기, 0명).</summary>
    private GameServerLaunch ReportReady(int index)
    {
        Report(index, RoomState.Waiting, 0);
        return launcher.Launched[index].Launch;
    }

    private void Report(int index, RoomState state, int playerCount)
    {
        var launch = launcher.Launched[index].Launch;
        var result = Service.ReportStatus(launch.RoomCode, launch.Key,
            new GameServerStatusReport { State = state, PlayerCount = playerCount });
        Assert.True(result.IsSuccess, result.Error?.Message);
    }

    private static void AssertError(RoomResult result, string error)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(error, result.Error!.Error);
    }
}
