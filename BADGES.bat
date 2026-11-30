@echo off
title Adlany's Look - app badges
cd /d "%~dp0"
echo.
echo   Updating the app badges on thumbnails...
set "OUT=%LOCALAPPDATA%\Programs\AdlanysLook"
if not exist "%OUT%" mkdir "%OUT%"
copy /y "%~dp0badges.ps1" "%OUT%\badges.ps1" >nul
powershell -NoProfile -ExecutionPolicy Bypass -File "%OUT%\badges.ps1"
echo   Refreshing File Explorer (the taskbar blinks for a second)...
taskkill /im explorer.exe /f >nul 2>&1
timeout /t 1 /nobreak >nul
del /f /q /a "%LOCALAPPDATA%\Microsoft\Windows\Explorer\thumbcache_*.db" >nul 2>&1
start "" explorer.exe
echo.
echo   Done.
pause
