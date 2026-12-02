@echo off
rem Close all prototype servers and clients.
taskkill /IM proto.exe /F 2>nul
taskkill /IM proto-server.exe /F 2>nul
