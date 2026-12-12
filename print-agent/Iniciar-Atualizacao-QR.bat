@echo off
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0AutoTermoPrintAgent.ps1" -ServerUrl "http://localhost:8080" -NetworkOnly
pause
