@echo off
rem Game server (Windows headless). Other PCs connect to the IPv4 address below.
echo [server] IPv4 addresses of this PC:
ipconfig | findstr /R /C:"IPv4"
echo.
set ENEMIES=60
set /p ENEMIES=Enemies (Enter=60): 
"%~dp0server\proto-server.exe" -logFile - -mode server -port 7777 -enemies %ENEMIES%
pause
