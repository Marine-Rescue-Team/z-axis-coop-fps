using Game.Shared;
using LobbyServer.Endpoints;
using LobbyServer.GameServers;
using LobbyServer.Hosting;
using LobbyServer.Rooms;

// 로비 서버: 방 코드 발급·조회, 빠른 참가, 방 서버 프로세스 관리. 구조는 Server/README.md.
var builder = WebApplication.CreateBuilder(args);

// Unity JsonUtility와 같은 JSON이 되도록 공유 형식의 public 필드를 이름 그대로 쓴다. 열거형은 숫자다.
builder.Services.ConfigureHttpJsonOptions(json =>
{
    json.SerializerOptions.IncludeFields = true;
    json.SerializerOptions.PropertyNamingPolicy = null;
});

builder.Services.AddOptions<GameServerOptions>()
    .Bind(builder.Configuration.GetSection(GameServerOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<PortPool>();
builder.Services.AddSingleton<IGameServerLauncher, ProcessGameServerLauncher>();
builder.Services.AddSingleton<RoomCodeGenerator>();
builder.Services.AddSingleton<RoomRegistry>();
builder.Services.AddSingleton<RoomService>();
builder.Services.AddHostedService<RoomJanitor>();

var app = builder.Build();

app.MapGet("/health", () => new HealthResponse("ok", ProtocolVersion.Current));
app.MapRoomEndpoints();
app.MapMatchmakingEndpoints();
app.MapGameServerEndpoints();

app.Run();

/// <summary>/health 응답. 로비 서버가 떠 있는지와 프로토콜 버전을 알려 준다.</summary>
public sealed record HealthResponse(string Status, int ProtocolVersion);

// 테스트(WebApplicationFactory)가 진입점 형식을 찾을 수 있게 공개한다.
public partial class Program;
