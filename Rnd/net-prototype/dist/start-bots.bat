@echo off
rem Headless bot clients that fill empty seats. Use stop-all.bat to close.
set ADDR=127.0.0.1
set /p ADDR=Server IP (Enter=127.0.0.1): 
set N=2
set /p N=Bot count (Enter=2): 
for /L %%i in (1,1,%N%) do start "" /B "%~dp0client\proto.exe" -batchmode -nographics -logFile "%~dp0bot%%i.log" -mode client -address %ADDR% -port 7777 -bot -tag bot%%i
echo Started %N% bots.
timeout /t 3 >nul
