@echo off
rem Client with simulated latency (ms) for testing aim and sync under lag.
set LAT=100
set /p LAT=Simulated latency ms (Enter=100): 
start "" "%~dp0client\proto.exe" -latency %LAT%
