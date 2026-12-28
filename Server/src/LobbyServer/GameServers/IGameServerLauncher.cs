namespace LobbyServer.GameServers;

/// <summary>방 서버 하나를 띄울 때 넘기는 값.</summary>
public sealed record GameServerLaunch(string RoomCode, int Port, string Key, string LobbyUrl);

/// <summary>
/// 방 서버 프로세스를 띄운다. 같은 PC의 프로세스로 띄우는 방식(<see cref="ProcessGameServerLauncher"/>)을 쓰고,
/// 나중에 띄우는 방식이 바뀌면(컨테이너, 다른 PC) 이것만 바꾼다.
/// </summary>
public interface IGameServerLauncher
{
    /// <summary>방 서버를 띄울 준비가 됐는지(실행 파일이 설정돼 있는지).</summary>
    bool IsConfigured { get; }

    /// <summary>방 서버를 띄운다. 띄우지 못하면 예외.</summary>
    IGameServerProcess Launch(GameServerLaunch launch);
}

/// <summary>띄운 방 서버 하나.</summary>
public interface IGameServerProcess
{
    /// <summary>프로세스가 끝나면 완료된다(정상 종료, 오류, Kill 모두).</summary>
    Task Exited { get; }

    /// <summary>프로세스를 끝낸다. 이미 끝났으면 아무 일도 하지 않는다.</summary>
    void Kill();
}
