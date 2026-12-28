using LobbyServer.GameServers;

namespace LobbyServer.Tests.Rooms;

public sealed class PortPoolTests
{
    [Fact]
    public void RentsLowestFreePortAndReusesReturnedOne()
    {
        var pool = new PortPool(7781, 7783);

        Assert.True(pool.TryRent(out var first));
        Assert.True(pool.TryRent(out var second));
        Assert.Equal(7781, first);
        Assert.Equal(7782, second);

        pool.Return(first);
        Assert.True(pool.TryRent(out var again));
        Assert.Equal(7781, again);
    }

    [Fact]
    public void FailsWhenEmpty()
    {
        var pool = new PortPool(7781, 7781);

        Assert.True(pool.TryRent(out _));
        Assert.False(pool.TryRent(out var port));
        Assert.Equal(0, port);
        Assert.Equal(1, pool.Capacity);
        Assert.Equal(0, pool.AvailableCount);
    }

    [Theory]
    [InlineData(7780)]
    [InlineData(7784)]
    [InlineData(7781)]
    public void RejectsPortThatWasNotRented(int port)
    {
        var pool = new PortPool(7781, 7783);

        Assert.Throws<InvalidOperationException>(() => pool.Return(port));
    }

    [Fact]
    public void RejectsInvertedRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PortPool(7790, 7781));
    }
}
