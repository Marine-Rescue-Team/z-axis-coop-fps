using Game.Shared;

// 메타 서버: 방 코드 발급·조회, 빠른 참가 매칭, 방 서버 프로세스 관리.
// 지금은 실행 확인용 /health만 있다. 기능은 Endpoints/, Rooms/, Matchmaking/, GameServers/에 나눠 넣는다(Server/README.md).
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/health", () => new HealthResponse("ok", ProtocolVersion.Current));

app.Run();

/// <summary>/health 응답. 메타 서버가 떠 있는지와 프로토콜 버전을 알려 준다.</summary>
public sealed record HealthResponse(string Status, int ProtocolVersion);

// 테스트(WebApplicationFactory)가 진입점 형식을 찾을 수 있게 공개한다.
public partial class Program;
