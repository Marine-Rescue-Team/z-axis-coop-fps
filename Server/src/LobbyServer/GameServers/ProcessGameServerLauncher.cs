using System.Diagnostics;
using Game.Shared.GameServer;
using Microsoft.Extensions.Options;

namespace LobbyServer.GameServers;

/// <summary>방 서버를 로비 서버와 같은 PC의 프로세스로 띄운다.</summary>
public sealed class ProcessGameServerLauncher : IGameServerLauncher
{
    private readonly GameServerOptions options;
    private readonly ILogger<ProcessGameServerLauncher> logger;

    public ProcessGameServerLauncher(IOptions<GameServerOptions> options, ILogger<ProcessGameServerLauncher> logger)
    {
        this.options = options.Value;
        this.logger = logger;
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.ExecutablePath) && File.Exists(options.ExecutablePath);

    public IGameServerProcess Launch(GameServerLaunch launch)
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException($"방 서버 실행 파일이 없다: '{options.ExecutablePath}'");
        }

        var startInfo = new ProcessStartInfo(options.ExecutablePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(options.ExecutablePath)) ?? "",
        };

        if (!string.IsNullOrWhiteSpace(options.LogDirectory))
        {
            Directory.CreateDirectory(options.LogDirectory);
        }

        foreach (var argument in BuildArguments(options, launch))
        {
            startInfo.ArgumentList.Add(argument);
        }

        var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("방 서버 프로세스를 시작하지 못했다.");
        logger.LogInformation("방 서버 실행: 방 {Room}, 포트 {Port}, pid {Pid}", launch.RoomCode, launch.Port, process.Id);
        return new GameServerProcess(process, launch.RoomCode, logger);
    }

    /// <summary>
    /// 방 서버에 넘길 실행 인자. 순서: <see cref="GameServerOptions.ExtraArguments"/>,
    /// 방별 로그 파일(<see cref="GameServerOptions.LogDirectory"/>가 있을 때), 포트·방 코드·로비 주소·키.
    /// </summary>
    public static IReadOnlyList<string> BuildArguments(GameServerOptions options, GameServerLaunch launch)
    {
        var arguments = new List<string>(options.ExtraArguments);
        if (!string.IsNullOrWhiteSpace(options.LogDirectory))
        {
            arguments.Add("-logFile");
            arguments.Add(Path.Combine(Path.GetFullPath(options.LogDirectory), $"room-{launch.RoomCode}.log"));
        }

        arguments.Add(GameServerArgs.Port);
        arguments.Add(launch.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
        arguments.Add(GameServerArgs.Room);
        arguments.Add(launch.RoomCode);
        arguments.Add(GameServerArgs.LobbyUrl);
        arguments.Add(launch.LobbyUrl);
        arguments.Add(GameServerArgs.LobbyKey);
        arguments.Add(launch.Key);
        return arguments;
    }

    private sealed class GameServerProcess : IGameServerProcess
    {
        private readonly Process process;
        private readonly string roomCode;
        private readonly ILogger logger;

        public GameServerProcess(Process process, string roomCode, ILogger logger)
        {
            this.process = process;
            this.roomCode = roomCode;
            this.logger = logger;
            Exited = WaitAndDisposeAsync();
        }

        public Task Exited { get; }

        public void Kill()
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException)
            {
                // 확인과 종료 사이에 이미 끝났다.
            }
        }

        private async Task WaitAndDisposeAsync()
        {
            try
            {
                await process.WaitForExitAsync().ConfigureAwait(false);
                logger.LogInformation("방 서버 종료: 방 {Room}, 종료 코드 {ExitCode}", roomCode, process.ExitCode);
            }
            finally
            {
                process.Dispose();
            }
        }
    }
}
