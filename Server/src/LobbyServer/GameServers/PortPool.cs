using Microsoft.Extensions.Options;

namespace LobbyServer.GameServers;

/// <summary>방 서버에 나눠 줄 포트. 설정한 범위 안에서 빌려주고 돌려받는다. 여러 스레드에서 불러도 된다.</summary>
public sealed class PortPool
{
    private readonly object gate = new();
    private readonly SortedSet<int> free;
    private readonly int start;
    private readonly int end;

    public PortPool(IOptions<GameServerOptions> options)
        : this(options.Value.PortRangeStart, options.Value.PortRangeEnd)
    {
    }

    public PortPool(int start, int end)
    {
        if (end < start)
        {
            throw new ArgumentOutOfRangeException(nameof(end), "end는 start 이상이어야 한다.");
        }

        this.start = start;
        this.end = end;
        free = new SortedSet<int>(Enumerable.Range(start, end - start + 1));
        Capacity = free.Count;
    }

    /// <summary>범위의 전체 포트 수.</summary>
    public int Capacity { get; }

    public int AvailableCount
    {
        get
        {
            lock (gate)
            {
                return free.Count;
            }
        }
    }

    /// <summary>가장 낮은 빈 포트를 빌린다. 남은 포트가 없으면 false.</summary>
    public bool TryRent(out int port)
    {
        lock (gate)
        {
            if (free.Count == 0)
            {
                port = 0;
                return false;
            }

            port = free.Min;
            free.Remove(port);
            return true;
        }
    }

    /// <summary>빌린 포트를 돌려준다. 빌려준 적 없는 값이면 예외.</summary>
    public void Return(int port)
    {
        lock (gate)
        {
            if (port < start || port > end || free.Contains(port))
            {
                throw new InvalidOperationException($"빌려주지 않은 포트를 돌려받았다: {port}");
            }

            free.Add(port);
        }
    }
}
