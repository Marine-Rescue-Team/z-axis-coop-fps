@echo off
chcp 65001 >nul
setlocal
rem 방 서버(Unity Dedicated Server)를 배치 모드로 빌드한다.
rem 결과: Client\Builds\RoomServer-Windows\RoomServer.exe (커밋하지 않음)
call "%~dp0_env.bat"

rem 에디터가 Client 프로젝트를 열고 있으면 잠금 파일을 읽을 수 없다.
if not exist "%CLIENT%\Temp\UnityLockfile" goto check_unity
type "%CLIENT%\Temp\UnityLockfile" >nul 2>nul
if errorlevel 1 goto editor_open

:check_unity
if not exist "%UNITY_EXE%" goto no_unity

echo [빌드] 방 서버를 빌드한다. 몇 분 걸린다.
echo        Unity: %UNITY_EXE%
echo        로그:  %LOGS%\build-room-server.log
"%UNITY_EXE%" -batchmode -quit -projectPath "%CLIENT%" -executeMethod Game.Server.Editor.RoomServerBuild.BuildWindowsBatch -logFile "%LOGS%\build-room-server.log"
if errorlevel 1 goto failed
if not exist "%ROOM_EXE%" goto failed
echo [빌드] 완료: %ROOM_EXE%
exit /b 0

:editor_open
echo [빌드] Unity 에디터가 Client 프로젝트를 열고 있어 배치 빌드를 할 수 없다.
echo        에디터 메뉴 Game ^> Build ^> Room Server (Windows)로 빌드하거나, 에디터를 닫고 다시 실행한다.
exit /b 1

:no_unity
echo [빌드] Unity를 찾지 못했다: %UNITY_EXE%
echo        Unity Hub로 %UNITY_VERSION%을 설치하거나, UNITY_EXE 환경 변수에 Unity.exe 경로를 정한다.
exit /b 1

:failed
echo [빌드] 실패. 로그를 확인한다: %LOGS%\build-room-server.log
findstr /c:"Dedicated Server support for" "%LOGS%\build-room-server.log" >nul 2>nul
if errorlevel 1 exit /b 1
echo        Dedicated Server 빌드 모듈이 없다. Unity Hub에서 %UNITY_VERSION%에
echo        Windows Dedicated Server Build Support 모듈을 설치한다.
exit /b 1
