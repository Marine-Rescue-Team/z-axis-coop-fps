# 로비 서버 배포용 빌드. 개발 중에는 Windows, 배포할 때만 Linux를 만든다.
# 사용: powershell -File Server/scripts/publish.ps1 [-Runtime win-x64|linux-x64]
# 결과: Server/publish/<런타임>/ (커밋하지 않음)
param(
    [ValidateSet('win-x64', 'linux-x64')]
    [string]$Runtime = 'win-x64'
)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\src\LobbyServer\LobbyServer.csproj'
$output = Join-Path $PSScriptRoot "..\publish\$Runtime"
dotnet publish $project -c Release -r $Runtime --self-contained false -o $output
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "출력: $output"
