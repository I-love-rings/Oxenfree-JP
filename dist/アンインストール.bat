@echo off
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0OxenfreeJP_install.ps1" -Uninstall %*
pause
