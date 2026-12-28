@echo off
chcp 65001 >nul
setlocal
rem 로컬에서 로비 서버를 띄운다. 방을 만들면 로비 서버가 방 서버(RoomServer.exe)를 띄운다.
rem 사용: start-local.bat            방 서버 빌드가 없으면 빌드한 뒤 실행
rem       start-local.bat rebuild    방 서버를 다시 빌드한 뒤 실행 (Client 코드를 바꿨을 때)
rem       start-local.bat lobby      로비 서버만 실행 (방 만들기는 no_game_server)
rem 끝내기: Ctrl+C. 로비 서버가 꺼지면서 띄운 방 서버도 끝낸다.
call "%~dp0_env.bat"

where dotnet >nul 2>nul
if errorlevel 1 goto no_dotnet
call "%~dp0stop-local.bat" quiet

if /i "%~1"=="lobby" goto run
if /i "%~1"=="rebuild" goto build
if exist "%ROOM_EXE%" goto with_room
echo [로컬] 방 서버 빌드가 없어 먼저 빌드한다.

:build
call "%~dp0build-room-server.bat"
if errorlevel 1 exit /b 1

:with_room
set "GameServer__ExecutablePath=%ROOM_EXE%"
set "GameServer__LogDirectory=%LOGS%"

:run
netstat -ano -p tcp | findstr /r /c:":%LOBBY_PORT% .*LISTENING" >nul
if not errorlevel 1 goto port_busy

echo.
echo [로컬] 로비 서버: http://127.0.0.1:%LOBBY_PORT%/health
if defined GameServer__ExecutablePath echo        방 서버:   %ROOM_EXE%
if defined GameServer__ExecutablePath echo        방 로그:   %LOGS%\room-^<방 코드^>.log
if not defined GameServer__ExecutablePath echo        방 서버 없이 실행한다. 방 만들기는 no_game_server로 실패한다.
echo        Unity에서 Assets/Game/Scenes/Dev/Lobby/Lobby.unity를 Play하고 방 만들기를 누른다.
echo        끝내려면 Ctrl+C
echo.
dotnet run --project "%LOBBY_PROJECT%" --launch-profile http
call "%~dp0stop-local.bat" quiet
exit /b 0

:no_dotnet
echo [로컬] dotnet을 찾지 못했다. .NET 10 SDK를 설치한다.
exit /b 1

:port_busy
echo [로컬] 포트 %LOBBY_PORT%를 이미 쓰는 프로그램이 있다. 이미 켜 둔 로비 서버가 있는지 확인한다.
netstat -ano -p tcp | findstr /r /c:":%LOBBY_PORT% .*LISTENING"
exit /b 1
