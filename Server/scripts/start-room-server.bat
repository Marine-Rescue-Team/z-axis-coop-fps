@echo off
chcp 65001 >nul
setlocal
rem 로비 서버 없이 방 서버(Mirror)만 띄운다. 클라에서 IP와 포트를 직접 넣어 접속해 시험한다.
rem 사용: start-room-server.bat [포트]   (기본 7777, UDP)
rem 끝내기: Ctrl+C
call "%~dp0_env.bat"
set "PORT=%~1"
if "%PORT%"=="" set "PORT=7777"
if not exist "%ROOM_EXE%" goto no_build

netstat -ano -p udp | findstr /r /c:":%PORT% " >nul
if not errorlevel 1 goto port_busy

echo [방 서버] 단독 실행: UDP 포트 %PORT%, 로비 보고 없음
echo           이 PC의 주소 (같은 네트워크의 클라에서 입력):
for /f "tokens=2 delims=:" %%A in ('ipconfig ^| findstr /c:"IPv4"') do echo             %%A
echo           다른 PC에서 접속하려면 Windows 방화벽에서 UDP %PORT%를 허용한다.
echo           끝내려면 Ctrl+C
echo.
"%ROOM_EXE%" -port %PORT% -logFile -
if errorlevel 2 echo [방 서버] 실행 인자가 틀려 끝났다.
exit /b %errorlevel%

:no_build
echo [방 서버] 빌드가 없다: %ROOM_EXE%
echo           build-room-server.bat 또는 Unity 메뉴 Game ^> Build ^> Room Server (Windows)로 먼저 빌드한다.
exit /b 1

:port_busy
echo [방 서버] UDP 포트 %PORT%를 이미 쓰는 프로그램이 있다. 다른 포트를 준다: start-room-server.bat 7778
exit /b 1
