@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Generate.ps1" %*
if errorlevel 1 (pause & exit /b 1)
pause
