using LobbyServer.GameServers;

namespace LobbyServer.Tests.Support;

/// <summary>프로세스를 띄우지 않는 방 서버 실행기. 띄운 기록을 남기고, 테스트가 종료를 흉내 낸다.</summary>
public sealed class FakeGameServerLauncher : IGameServerLauncher
{
    private readonly object gate = new();
    private readonly List<(GameServerLaunch Launch, FakeGameServerProcess Process)> launched = [];

    public bool IsConfigured { get; set; } = true;

    /// <summary>true면 Launch가 예외를 던진다.</summary>
    public bool FailLaunch { get; set; }

    /// <summary>띄운 직후 불린다. HTTP 테스트가 준비 보고를 보내는 데 쓴다.</summary>
    public Action<GameServerLaunch>? OnLaunched { get; set; }

    public IReadOnlyList<(GameServerLaunch Launch, FakeGameServerProcess Process)> Launched
    {
        get
        {
            lock (gate)
            {
                return [.. launched];
            }
        }
    }

    public IGameServerProcess Launch(GameServerLaunch launch)
    {
        if (FailLaunch)
        {
            throw new InvalidOperationException("실행 실패 흉내");
        }

        var process = new FakeGameServerProcess();
        lock (gate)
        {
            launched.Add((launch, process));
        }

        OnLaunched?.Invoke(launch);
        return process;
    }
}

public sealed class FakeGameServerProcess : IGameServerProcess
{
    // 종료 알림을 Exit·Kill 안에서 바로 이어 받게 해(동기 연속), 테스트가 정리가 끝난 뒤를 확인하게 한다.
    private readonly TaskCompletionSource exited = new();

    public Task Exited => exited.Task;

    public bool Killed { get; private set; }

    public void Kill()
    {
        Killed = true;
        exited.TrySetResult();
    }

    /// <summary>방 서버가 스스로 끝난 것을 흉내 낸다.</summary>
    public void Exit()
    {
        exited.TrySetResult();
    }
}
