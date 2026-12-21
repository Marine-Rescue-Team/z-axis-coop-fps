using LobbyServer.GameServers;
using LobbyServer.Rooms;
using Microsoft.Extensions.Options;

namespace LobbyServer.Hosting;

/// <summary>정해진 간격마다 <see cref="RoomService.Sweep"/>을 불러 응답 없는 방과 오래 빈 방을 끝낸다.</summary>
public sealed class RoomJanitor : BackgroundService
{
    private readonly RoomService rooms;
    private readonly GameServerOptions options;
    private readonly TimeProvider time;
    private readonly ILogger<RoomJanitor> logger;

    public RoomJanitor(RoomService rooms, IOptions<GameServerOptions> options, TimeProvider time, ILogger<RoomJanitor> logger)
    {
        this.rooms = rooms;
        this.options = options.Value;
        this.time = time;
        this.logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.SweepInterval, time);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                rooms.Sweep();
            }
            catch (Exception exception)
            {
                // 한 번 실패해도 다음 간격에 다시 정리한다.
                logger.LogError(exception, "방 정리 실패");
            }
        }
    }
}
