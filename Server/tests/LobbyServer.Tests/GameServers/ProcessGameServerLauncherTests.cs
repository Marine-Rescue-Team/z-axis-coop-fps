using LobbyServer.GameServers;

namespace LobbyServer.Tests.GameServers;

public sealed class ProcessGameServerLauncherTests
{
    private static readonly GameServerLaunch Launch = new("AB2CD", 7781, "secret", "http://127.0.0.1:5270");

    [Fact]
    public void BuildArguments_WithoutLogDirectory_PassesExtraThenServerArguments()
    {
        var options = new GameServerOptions { ExtraArguments = ["-nographics"] };

        var arguments = ProcessGameServerLauncher.BuildArguments(options, Launch);

        Assert.Equal(
            ["-nographics", "-port", "7781", "-room", "AB2CD", "-lobbyUrl", "http://127.0.0.1:5270", "-lobbyKey", "secret"],
            arguments);
    }

    [Fact]
    public void BuildArguments_WithLogDirectory_AddsLogFilePerRoom()
    {
        var directory = Path.Combine(Path.GetTempPath(), "lobby-logs");
        var options = new GameServerOptions { LogDirectory = directory };

        var arguments = ProcessGameServerLauncher.BuildArguments(options, Launch);

        var index = Assert.Single(Enumerable.Range(0, arguments.Count), i => arguments[i] == "-logFile");
        Assert.Equal(Path.Combine(Path.GetFullPath(directory), "room-AB2CD.log"), arguments[index + 1]);
        Assert.Equal("-port", arguments[index + 2]);
    }

    [Fact]
    public void BuildArguments_BlankLogDirectory_AddsNoLogFile()
    {
        var options = new GameServerOptions { LogDirectory = "  " };

        var arguments = ProcessGameServerLauncher.BuildArguments(options, Launch);

        Assert.DoesNotContain("-logFile", arguments);
    }
}
