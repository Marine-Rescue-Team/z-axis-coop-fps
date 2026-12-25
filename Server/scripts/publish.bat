@echo off
chcp 65001 >nul
setlocal
rem 로비 서버 배포용 빌드. 개발 중에는 Windows, 배포할 때만 Linux를 만든다.
rem 사용: publish.bat [win-x64^|linux-x64]   (기본 win-x64)
rem 결과: Server\publish\<런타임>\ (커밋하지 않음)
call "%~dp0_env.bat"
set "RUNTIME=%~1"
if "%RUNTIME%"=="" set "RUNTIME=win-x64"
if /i "%RUNTIME%"=="win-x64" goto publish
if /i "%RUNTIME%"=="linux-x64" goto publish
echo [배포] 런타임은 win-x64 또는 linux-x64: %RUNTIME%
exit /b 1

:publish
set "OUT=%REPO%\Server\publish\%RUNTIME%"
dotnet publish "%LOBBY_PROJECT%" -c Release -r %RUNTIME% --self-contained false -o "%OUT%"
if errorlevel 1 exit /b 1
echo [배포] 출력: %OUT%
exit /b 0
