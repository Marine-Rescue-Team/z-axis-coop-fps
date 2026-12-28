@echo off
rem Server\scripts\*.bat 공용 경로. 사용: call "%~dp0_env.bat"
rem Unity 경로를 바꾸려면 실행 전에 UNITY_EXE 환경 변수를 정한다.
for %%I in ("%~dp0..\..") do set "REPO=%%~fI"
set "CLIENT=%REPO%\Client"
set "BUILDS=%CLIENT%\Builds"
set "ROOM_EXE=%BUILDS%\RoomServer-Windows\RoomServer.exe"
set "LOGS=%BUILDS%\logs"
set "LOBBY_PROJECT=%REPO%\Server\src\LobbyServer\LobbyServer.csproj"
set "LOBBY_PORT=5270"
if not exist "%LOGS%" mkdir "%LOGS%"
if defined UNITY_EXE goto :eof
for /f "tokens=2" %%V in ('findstr /b /c:"m_EditorVersion:" "%CLIENT%\ProjectSettings\ProjectVersion.txt"') do set "UNITY_VERSION=%%V"
set "UNITY_EXE=%ProgramFiles%\Unity\Hub\Editor\%UNITY_VERSION%\Editor\Unity.exe"
goto :eof
