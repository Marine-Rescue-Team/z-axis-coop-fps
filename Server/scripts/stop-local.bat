@echo off
chcp 65001 >nul
setlocal
rem 로컬에서 띄운 방 서버(RoomServer.exe)와 로비 서버(LobbyServer.exe)를 끝낸다.
rem 창을 X로 닫아 정리가 안 됐을 때 쓴다. start-local.bat도 시작할 때 이것을 부른다.
rem 사용: stop-local.bat [quiet]
set "QUIET=%~1"
call :kill RoomServer.exe "방 서버"
call :kill LobbyServer.exe "로비 서버"
exit /b 0

:kill
tasklist /fi "imagename eq %~1" /nh 2>nul | findstr /i /c:"%~1" >nul
if errorlevel 1 goto kill_none
taskkill /f /im "%~1" >nul 2>nul
echo [정리] %~2 종료: %~1
exit /b 0

:kill_none
if /i not "%QUIET%"=="quiet" echo [정리] %~2: 실행 중인 것이 없다.
exit /b 0
