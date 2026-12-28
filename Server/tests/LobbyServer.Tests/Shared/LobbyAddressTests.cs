using Game.Shared;

namespace LobbyServer.Tests.Shared;

public sealed class LobbyAddressTests
{
    [Theory]
    [InlineData("http://127.0.0.1:5270", "http://127.0.0.1:5270")]
    [InlineData("http://127.0.0.1:5270/", "http://127.0.0.1:5270")]
    [InlineData(" https://lobby.example.com ", "https://lobby.example.com")]
    public void TryNormalize_AcceptsHttpAddresses(string input, string expected)
    {
        Assert.True(LobbyAddress.TryNormalize(input, out var url));
        Assert.Equal(expected, url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("127.0.0.1:5270")]
    [InlineData("ftp://127.0.0.1")]
    public void TryNormalize_RejectsOthers(string? input)
    {
        Assert.False(LobbyAddress.TryNormalize(input!, out var url));
        Assert.Null(url);
    }
}
