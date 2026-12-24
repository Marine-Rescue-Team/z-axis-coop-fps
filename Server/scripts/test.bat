@echo off
chcp 65001 >nul
setlocal
rem 로비 서버 테스트를 돌린다.
call "%~dp0_env.bat"
dotnet test "%REPO%\Server\LobbyServer.slnx"
exit /b %errorlevel%
