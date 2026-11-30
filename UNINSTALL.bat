@echo off
title Adlany's Look - uninstall
taskkill /im AdlanysLook.exe /f >nul 2>&1
set "BADGES=%~dp0badges.ps1"
if not exist "%BADGES%" set "BADGES=%LOCALAPPDATA%\Programs\AdlanysLook\badges.ps1"
if exist "%BADGES%" powershell -NoProfile -ExecutionPolicy Bypass -File "%BADGES%" -Uninstall
for %%e in (.jpg .jpeg .jfif .jpe .png .gif .bmp .dib .tif .tiff) do (
  reg delete "HKCU\Software\Classes\%%e\ShellEx\{e357fccd-a995-4576-b01f-234630154e96}" /f >nul 2>&1
  reg delete "HKCU\Software\Classes\SystemFileAssociations\%%e\ShellEx\{e357fccd-a995-4576-b01f-234630154e96}" /f >nul 2>&1
)
for %%e in (.ai .psd .psb .pdf .indd .eps .svg .svgz .tga) do reg delete "HKCU\Software\Classes\SystemFileAssociations\%%e\ShellEx\{e357fccd-a995-4576-b01f-234630154e96}" /f >nul 2>&1
reg delete "HKCU\Software\Classes\CLSID\{80ec6ee3-8fbe-4745-9de8-5af9994f56ac}" /f >nul 2>&1
taskkill /im dllhost.exe /f >nul 2>&1
taskkill /im explorer.exe /f >nul 2>&1
del /f /q /a "%LOCALAPPDATA%\Microsoft\Windows\Explorer\thumbcache_*.db" >nul 2>&1
start "" explorer.exe
ping -n 3 127.0.0.1 >nul
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v AdlanysLook /f >nul 2>&1
reg delete "HKCU\Software\AdlanysLook" /f >nul 2>&1
reg delete "HKCU\Software\Classes\*\shell\AdlanysLook" /f >nul 2>&1
for %%e in (.psd .psb .ai .pdf) do reg delete "HKCU\Software\Classes\SystemFileAssociations\%%e\shell\AdlanysLayers" /f >nul 2>&1
del "%APPDATA%\Microsoft\Windows\Start Menu\Programs\Adlany's Look.lnk" >nul 2>&1
rmdir /s /q "%LOCALAPPDATA%\Programs\AdlanysLook" >nul 2>&1
echo Adlany's Look is removed.
pause
