# 개발 PC에서 로비 서버를 실행한다. http://localhost:5270/health 로 확인한다.
# 사용: powershell -File Server/scripts/run-dev.ps1
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\src\LobbyServer\LobbyServer.csproj'
dotnet run --project $project --launch-profile http
