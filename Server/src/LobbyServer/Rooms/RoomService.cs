using System.Security.Cryptography;
using System.Text;
using Game.Shared;
using Game.Shared.GameServer;
using Game.Shared.Rooms;
using LobbyServer.GameServers;
using Microsoft.Extensions.Options;

namespace LobbyServer.Rooms;

/// <summary>
/// 방 만들기, 코드로 찾기, 방 서버 보고, 정리를 맡는다. 방 표와 방의 변하는 값은 이 클래스의 잠금 하나로 지킨다.
/// <para>
/// 방의 일생: 만들기 요청 → 포트를 빌리고 코드 발급 → 방 서버 실행(Starting) → 첫 Waiting 보고로 준비 → 만들기 응답.
/// 끝: 방 서버 프로세스가 끝나면 표에서 빼고 포트를 돌려준다. 로비 서버가 끝내는 경우(준비 시간 초과, 응답 없음, 빈 방)에는
/// 먼저 Ended로 바꿔 새 입장을 막고 프로세스를 끝낸 뒤, 프로세스 종료에서 같은 방법으로 정리한다.
/// </para>
/// </summary>
public sealed class RoomService
{
    private readonly object gate = new();
    private readonly RoomRegistry registry;
    private readonly PortPool ports;
    private readonly IGameServerLauncher launcher;
    private readonly GameServerOptions options;
    private readonly TimeProvider time;
    private readonly ILogger<RoomService> logger;

    public RoomService(RoomRegistry registry, PortPool ports, IGameServerLauncher launcher,
        IOptions<GameServerOptions> options, TimeProvider time, ILogger<RoomService> logger)
    {
        this.registry = registry;
        this.ports = ports;
        this.launcher = launcher;
        this.options = options.Value;
        this.time = time;
        this.logger = logger;
    }

    /// <summary>지금 표에 있는 방 수(끝나는 중인 방 포함).</summary>
    public int RoomCount
    {
        get
        {
            lock (gate)
            {
                return registry.Count;
            }
        }
    }

    /// <summary>
    /// 친구용 방을 만들고 방 서버가 준비될 때까지 기다린다. 싱글도 1인 방으로 같은 경로를 쓴다.
    /// 이 방은 비공개라 빠른 참가가 사람을 넣지 않는다. 친구는 방 코드로 들어온다.
    /// </summary>
    public async Task<RoomResult> CreateAsync(int protocolVersion, CancellationToken cancellationToken)
    {
        if (!ProtocolVersion.IsCompatible(protocolVersion))
        {
            return VersionMismatch(protocolVersion);
        }

        return await StartRoomAsync(isPublic: false, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 빠른 참가. 자리가 남은 공개 방(<see cref="Matchmaking.QuickMatchPolicy"/>)에 자리를 예약해 넣고, 없으면 새 공개 방을 연다.
    /// 고른 방이 아직 준비 중이면 준비될 때까지 함께 기다린다.
    /// </summary>
    public async Task<RoomResult> QuickMatchAsync(int protocolVersion, CancellationToken cancellationToken)
    {
        if (!ProtocolVersion.IsCompatible(protocolVersion))
        {
            return VersionMismatch(protocolVersion);
        }

        Room? room;
        lock (gate)
        {
            var now = time.GetUtcNow();
            room = Matchmaking.QuickMatchPolicy.Choose(registry.Snapshot(), now);
            room?.Reserve(now + options.JoinReservation);
        }

        if (room == null)
        {
            return await StartRoomAsync(isPublic: true, cancellationToken).ConfigureAwait(false);
        }

        return await WaitUntilJoinableAsync(room, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 포트와 코드를 잡고 방 서버를 띄운 뒤 준비를 기다린다. 공개 방이면 요청한 사람의 자리를 미리 예약한다.
    /// 비공개 방은 요청이 취소되면 방도 끝낸다. 공개 방은 함께 기다리는 사람이 있을 수 있어 그대로 두고,
    /// 준비되지 않으면 <see cref="Sweep"/>이 준비 시간 초과로 끝낸다.
    /// </summary>
    private async Task<RoomResult> StartRoomAsync(bool isPublic, CancellationToken cancellationToken)
    {
        if (!launcher.IsConfigured)
        {
            return RoomResult.Fail(StatusCodes.Status503ServiceUnavailable, LobbyErrors.NoGameServer,
                "방 서버 실행 파일이 설정되지 않았다.");
        }

        if (!ports.TryRent(out var port))
        {
            return RoomResult.Fail(StatusCodes.Status503ServiceUnavailable, LobbyErrors.NoCapacity,
                "남은 방 자리가 없다.");
        }

        Room room;
        lock (gate)
        {
            var now = time.GetUtcNow();
            try
            {
                room = registry.Add(code => new Room(code, port, NewKey(), options.MaxPlayersPerRoom, isPublic, now));
            }
            catch
            {
                ports.Return(port);
                throw;
            }

            if (isPublic)
            {
                room.Reserve(now + options.JoinReservation);
            }
        }

        IGameServerProcess process;
        try
        {
            process = launcher.Launch(new GameServerLaunch(room.Code, room.Port, room.Key, options.LobbyUrl));
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "방 서버 실행 실패: 방 {Room}", room.Code);
            Release(room);
            return StartFailed("방 서버를 실행하지 못했다.");
        }

        lock (gate)
        {
            room.Process = process;
        }

        // 이미 끝난 프로세스여도 바로 이어서 정리된다.
        _ = process.Exited.ContinueWith(_ => OnProcessExited(room), CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

        try
        {
            var result = await WaitUntilJoinableAsync(room, cancellationToken).ConfigureAwait(false);
            if (!result.IsSuccess && result.Error!.Error == LobbyErrors.ServerStartFailed)
            {
                Close(room, "준비 전에 종료되었거나 준비 시간 초과");
            }

            return result;
        }
        catch (OperationCanceledException) when (!isPublic)
        {
            Close(room, "만들기 요청이 취소됨");
            throw;
        }
    }

    /// <summary>방이 준비될 때까지(이미 준비됐으면 바로) 기다리고, 들어갈 수 있는 대기 중인 방이면 그 정보를 돌려준다.</summary>
    private async Task<RoomResult> WaitUntilJoinableAsync(Room room, CancellationToken cancellationToken)
    {
        bool ready;
        try
        {
            ready = await room.Ready.Task.WaitAsync(options.StartTimeout, time, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            ready = false;
        }

        if (!ready)
        {
            return StartFailed("방 서버가 시간 안에 준비되지 않았다.");
        }

        lock (gate)
        {
            if (room.Released || room.State != RoomState.Waiting)
            {
                return RoomResult.Fail(StatusCodes.Status409Conflict, LobbyErrors.RoomNotJoinable,
                    "준비를 기다리는 동안 방이 시작했거나 끝났다.");
            }

            return RoomResult.Ok(ToInfo(room));
        }
    }


    /// <summary>코드로 방을 찾는다. 들어갈 수 있는 방일 때만 성공한다.</summary>
    public RoomResult Find(string? code, int? protocolVersion)
    {
        if (protocolVersion is not { } version || !ProtocolVersion.IsCompatible(version))
        {
            return VersionMismatch(protocolVersion);
        }

        if (!RoomCode.TryNormalize(code!, out var normalized))
        {
            return RoomResult.Fail(StatusCodes.Status400BadRequest, LobbyErrors.InvalidCode, "방 코드 형식이 틀렸다.");
        }

        lock (gate)
        {
            if (!registry.TryGet(normalized, out var room))
            {
                return NotFound();
            }

            switch (room.State)
            {
                // 빠른 참가로 예약된 자리도 찬 자리로 센다.
                case RoomState.Waiting when room.OccupiedSeats(time.GetUtcNow()) >= room.MaxPlayers:
                    return RoomResult.Fail(StatusCodes.Status409Conflict, LobbyErrors.RoomFull, "방이 가득 찼다.");
                case RoomState.Waiting:
                    return RoomResult.Ok(ToInfo(room));
                case RoomState.InProgress:
                    return RoomResult.Fail(StatusCodes.Status409Conflict, LobbyErrors.RoomInProgress, "판이 이미 시작했다.");
                default:
                    return RoomResult.Fail(StatusCodes.Status409Conflict, LobbyErrors.RoomNotJoinable,
                        "방이 준비 중이거나 끝나 들어갈 수 없다.");
            }
        }
    }

    /// <summary>방 서버의 상태 보고. 첫 Waiting 보고가 준비 완료다.</summary>
    public RoomResult ReportStatus(string code, string? key, GameServerStatusReport? report)
    {
        lock (gate)
        {
            if (!registry.TryGet(code, out var room))
            {
                return NotFound();
            }

            if (key == null || !KeysEqual(room.Key, key))
            {
                return RoomResult.Fail(StatusCodes.Status403Forbidden, LobbyErrors.Forbidden, "보고 키가 틀렸다.");
            }

            if (report == null || report.State == RoomState.Starting || !Enum.IsDefined(report.State)
                || report.PlayerCount < 0 || report.PlayerCount > room.MaxPlayers)
            {
                return RoomResult.Fail(StatusCodes.Status400BadRequest, LobbyErrors.InvalidReport,
                    "State는 Waiting·InProgress·Ended, PlayerCount는 0 이상 최대 인원 이하여야 한다.");
            }

            if (room.State == RoomState.Ended)
            {
                return RoomResult.Fail(StatusCodes.Status409Conflict, LobbyErrors.RoomNotJoinable, "이미 끝난 방이다.");
            }

            var now = time.GetUtcNow();
            if (room.State == RoomState.Starting)
            {
                // 준비 중에 받은 예약은 준비된 순간부터 다시 센다. 준비가 예약 시간보다 오래 걸려도 자리를 잃지 않게 한다.
                room.RestartReservations(now + options.JoinReservation);
            }

            if (report.PlayerCount > room.PlayerCount)
            {
                room.ConsumeReservations(report.PlayerCount - room.PlayerCount);
            }

            room.State = report.State;
            room.LastReportAt = now;
            if (report.PlayerCount == 0)
            {
                room.EmptySince ??= now;
            }
            else
            {
                room.EmptySince = null;
            }

            room.PlayerCount = report.PlayerCount;
            room.Ready.TrySetResult(true);
            return RoomResult.NoContent();
        }
    }

    /// <summary>
    /// 응답 없는 방(마지막 보고가 응답 없음 시간보다 오래됨)과 오래 빈 대기 방을 끝낸다. 끝낸 방 수를 돌려준다.
    /// 준비 중인 방은 보통 만들기 요청이 자기 시간 초과로 끝낸다. 그 요청이 취소된 공개 방처럼 남은 경우에만
    /// 준비 시간을 넘긴 방을 여기서 끝낸다.
    /// </summary>
    public int Sweep()
    {
        var now = time.GetUtcNow();
        var toClose = new List<(Room Room, string Reason)>();
        lock (gate)
        {
            foreach (var room in registry.Snapshot())
            {
                if (room.State == RoomState.Starting)
                {
                    if (now - room.CreatedAt > options.StartTimeout)
                    {
                        toClose.Add((room, "준비 시간 초과"));
                    }

                    continue;
                }

                if (now - room.LastReportAt > options.HeartbeatTimeout)
                {
                    toClose.Add((room, "응답 없음"));
                }
                else if (room.State == RoomState.Waiting && room.EmptySince is { } emptySince
                         && now - emptySince > options.EmptyRoomTimeout)
                {
                    toClose.Add((room, "빈 방"));
                }
            }
        }

        foreach (var (room, reason) in toClose)
        {
            Close(room, reason);
        }

        return toClose.Count;
    }

    /// <summary>
    /// 모든 방을 끝낸다. 로비 서버가 꺼질 때 불러, 띄운 방 서버 프로세스가 남지 않게 한다. 끝낸 방 수를 돌려준다.
    /// </summary>
    public int CloseAll(string reason)
    {
        List<Room> all;
        lock (gate)
        {
            all = registry.Snapshot();
        }

        foreach (var room in all)
        {
            Close(room, reason);
        }

        return all.Count;
    }

    /// <summary>새 입장을 막고 방 서버를 끝낸다. 표에서 빼는 일은 프로세스 종료에서 한다.</summary>
    private void Close(Room room, string reason)
    {
        IGameServerProcess? process;
        lock (gate)
        {
            if (room.Released)
            {
                return;
            }

            room.State = RoomState.Ended;
            room.Ready.TrySetResult(false);
            process = room.Process;
        }

        logger.LogInformation("방 종료: 방 {Room}, 이유 {Reason}", room.Code, reason);
        if (process == null)
        {
            Release(room);
            return;
        }

        process.Kill();
    }

    private void OnProcessExited(Room room)
    {
        lock (gate)
        {
            room.State = RoomState.Ended;
            room.Ready.TrySetResult(false);
        }

        Release(room);
    }

    /// <summary>표에서 빼고 포트를 돌려준다. 한 방에 한 번만 한다.</summary>
    private void Release(Room room)
    {
        lock (gate)
        {
            if (room.Released)
            {
                return;
            }

            room.Released = true;
            room.State = RoomState.Ended;
            room.Ready.TrySetResult(false);
            registry.Remove(room);
            ports.Return(room.Port);
        }
    }

    private RoomInfo ToInfo(Room room)
    {
        return new RoomInfo
        {
            Code = room.Code,
            Host = options.PublicHost,
            Port = room.Port,
            State = room.State,
            PlayerCount = room.PlayerCount,
            MaxPlayers = room.MaxPlayers,
        };
    }

    private static string NewKey()
    {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    }

    private static bool KeysEqual(string expected, string actual)
    {
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(actual));
    }

    private static RoomResult VersionMismatch(int? version)
    {
        return RoomResult.Fail(StatusCodes.Status409Conflict, LobbyErrors.VersionMismatch,
            $"프로토콜 버전이 다르다. 서버 {ProtocolVersion.Current}, 요청 {version?.ToString() ?? "없음"}.");
    }

    private static RoomResult NotFound()
    {
        return RoomResult.Fail(StatusCodes.Status404NotFound, LobbyErrors.RoomNotFound, "그런 방이 없다.");
    }

    private static RoomResult StartFailed(string message)
    {
        return RoomResult.Fail(StatusCodes.Status503ServiceUnavailable, LobbyErrors.ServerStartFailed, message);
    }
}
