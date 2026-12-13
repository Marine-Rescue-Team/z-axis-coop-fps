@echo off
rem Run as administrator, once, on the server PC. Allows inbound UDP 7777.
netsh advfirewall firewall add rule name="Proto Game Server UDP 7777" dir=in action=allow protocol=UDP localport=7777
pause
