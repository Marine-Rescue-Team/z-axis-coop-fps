using System.ComponentModel.DataAnnotations;

namespace LobbyServer.GameServers;

/// <summary>방 서버 실행과 방 관리 설정. appsettings의 "GameServer" 절.</summary>
public sealed class GameServerOptions : IValidatableObject
{
    public const string SectionName = "GameServer";

    /// <summary>방 서버 실행 파일(Unity Dedicated Server 빌드). 비어 있으면 방을 만들 수 없다(no_game_server).</summary>
    public string ExecutablePath { get; set; } = "";

    /// <summary>방 서버에 더 넘길 실행 인자(예: -logFile 경로). 포트·방 코드·로비 주소·키는 로비 서버가 붙인다.</summary>
    public string[] ExtraArguments { get; set; } = [];

    /// <summary>
    /// 방 서버 로그를 남길 폴더. 정하면 방마다 <c>-logFile &lt;폴더&gt;/room-&lt;방 코드&gt;.log</c>를 붙인다.
    /// 비어 있으면 Unity 기본 위치(Player.log)에 남아 여러 방의 로그가 섞인다.
    /// </summary>
    public string LogDirectory { get; set; } = "";

    /// <summary>클라에게 알려 줄 방 서버 주소. 외부 공개 주소 또는 개발 중 127.0.0.1.</summary>
    [Required]
    public string PublicHost { get; set; } = "127.0.0.1";

    /// <summary>방 서버가 보고를 보낼 로비 서버 주소. 방 서버와 같은 PC에서 닿는 주소.</summary>
    [Required]
    public string LobbyUrl { get; set; } = "http://127.0.0.1:5270";

    /// <summary>방 서버에 나눠 줄 UDP 포트 범위(양 끝 포함). 범위 크기가 동시에 열 수 있는 방 수다.</summary>
    [Range(1, 65535)]
    public int PortRangeStart { get; set; } = 7781;

    [Range(1, 65535)]
    public int PortRangeEnd { get; set; } = 7790;

    /// <summary>방 하나의 최대 인원.</summary>
    [Range(1, 64)]
    public int MaxPlayersPerRoom { get; set; } = 3;

    /// <summary>방 서버가 실행 후 준비(첫 Waiting 보고)를 마쳐야 하는 시간.</summary>
    [Range(1, 600)]
    public int StartTimeoutSeconds { get; set; } = 30;

    /// <summary>준비된 방 서버가 이 시간 동안 보고하지 않으면 응답 없음으로 보고 종료한다.</summary>
    [Range(1, 600)]
    public int HeartbeatTimeoutSeconds { get; set; } = 15;

    /// <summary>대기 중인 방이 이 시간 동안 0명이면 종료한다(방을 만들고 아무도 들어오지 않은 경우).</summary>
    [Range(1, 3600)]
    public int EmptyRoomTimeoutSeconds { get; set; } = 120;

    /// <summary>빠른 참가로 배정한 자리를 방 서버 인원 보고에 잡힐 때까지 잡아 두는 시간. 지나면 다른 사람에게 다시 배정한다.</summary>
    [Range(1, 600)]
    public int JoinReservationSeconds { get; set; } = 15;

    /// <summary>방 정리(응답 없음, 빈 방)를 확인하는 간격.</summary>
    [Range(1, 600)]
    public int SweepIntervalSeconds { get; set; } = 5;

    public TimeSpan StartTimeout => TimeSpan.FromSeconds(StartTimeoutSeconds);
    public TimeSpan HeartbeatTimeout => TimeSpan.FromSeconds(HeartbeatTimeoutSeconds);
    public TimeSpan EmptyRoomTimeout => TimeSpan.FromSeconds(EmptyRoomTimeoutSeconds);
    public TimeSpan SweepInterval => TimeSpan.FromSeconds(SweepIntervalSeconds);
    public TimeSpan JoinReservation => TimeSpan.FromSeconds(JoinReservationSeconds);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (PortRangeEnd < PortRangeStart)
        {
            yield return new ValidationResult("PortRangeEnd는 PortRangeStart 이상이어야 한다.",
                [nameof(PortRangeStart), nameof(PortRangeEnd)]);
        }

        if (!Uri.TryCreate(LobbyUrl, UriKind.Absolute, out _))
        {
            yield return new ValidationResult("LobbyUrl은 절대 주소여야 한다.", [nameof(LobbyUrl)]);
        }
    }
}
