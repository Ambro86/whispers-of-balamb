@echo off
setlocal
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Setup.ps1" -Action Restore %*
set "result=%errorlevel%"
if "%~1"=="" pause
exit /b %result%
