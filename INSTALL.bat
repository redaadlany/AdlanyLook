@echo off
setlocal
title Adlany's Look - install
cd /d "%~dp0"
set "SILENT=0"
if /i "%~1"=="/silent" set "SILENT=1"
echo.
echo   Adlany's Look - building and installing...
echo.

set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%FW%\csc.exe" (
  echo   .NET Framework 4 was not found on this PC.
  if "%SILENT%"=="0" pause
  exit /b 1
)
set "WM=%WINDIR%\System32\WinMetadata"
set "OUT=%LOCALAPPDATA%\Programs\AdlanysLook"
if not exist "%OUT%" mkdir "%OUT%"

taskkill /im AdlanysLook.exe /f >nul 2>&1
ping -n 2 127.0.0.1 >nul

set "REFS=/r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:Microsoft.CSharp.dll /r:System.Xaml.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:"%FW%\WPF\PresentationCore.dll" /r:"%FW%\WPF\WindowsBase.dll""
set "OPTS=/nologo /target:winexe /optimize+ /codepage:65001 /win32icon:src\icon.ico /out:"%OUT%\AdlanysLook.exe""
set "PDFREFS=/define:PDF /r:"%WM%\Windows.Foundation.winmd" /r:"%WM%\Windows.Storage.winmd" /r:"%WM%\Windows.Data.winmd" /r:"%FW%\System.Runtime.dll" /r:"%FW%\System.Runtime.InteropServices.WindowsRuntime.dll""

echo   Step 1/3: building (with PDF and AI pages)...
"%FW%\csc.exe" %OPTS% %REFS% %PDFREFS% src\*.cs > "%~dp0build-log.txt" 2>&1
if errorlevel 1 (
  echo   PDF part could not be built on this PC, building without it...
  echo. >> "%~dp0build-log.txt"
  echo ===== without PDF ===== >> "%~dp0build-log.txt"
  "%FW%\csc.exe" %OPTS% %REFS% src\*.cs >> "%~dp0build-log.txt" 2>&1
  if errorlevel 1 (
    echo.
    echo   Build failed. Send the file build-log.txt to Claude.
    if "%SILENT%"=="1" (
      start "" "%OUT%\AdlanysLook.exe"
      exit /b 1
    )
    start "" notepad "%~dp0build-log.txt"
    pause
    exit /b 1
  )
)

copy /y "%~dp0VERSION.txt" "%OUT%\VERSION.txt" >nul

echo   Step 2/3: thumbnails in File Explorer (AI, PSD, PDF, INDD, EPS, SVG, TGA)...
set "THUMBS=0"
taskkill /im dllhost.exe /f >nul 2>&1
ping -n 2 127.0.0.1 >nul
set "TOPTS=/nologo /target:library /optimize+ /codepage:65001 /out:"%OUT%\AdlanysThumbs.dll""
set "TREFS=/r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Xml.dll"
echo. >> "%~dp0build-log.txt"
echo ===== thumbnails ===== >> "%~dp0build-log.txt"
"%FW%\csc.exe" %TOPTS% %TREFS% %PDFREFS% thumbs\*.cs >> "%~dp0build-log.txt" 2>&1
if not errorlevel 1 set "THUMBS=1"
if "%THUMBS%"=="0" (
  echo ===== thumbnails without PDF ===== >> "%~dp0build-log.txt"
  "%FW%\csc.exe" %TOPTS% %TREFS% thumbs\*.cs >> "%~dp0build-log.txt" 2>&1
  if not errorlevel 1 set "THUMBS=1"
)
if "%THUMBS%"=="0" (
  echo   Thumbnails could not be built. Adlany's Look still works.
  echo   Send build-log.txt to Claude to fix the thumbnails.
  goto :badges
)

set "CLSID={80ec6ee3-8fbe-4745-9de8-5af9994f56ac}"
set "K=HKCU\Software\Classes\CLSID\%CLSID%"
set "CB=file:///%OUT:\=/%/AdlanysThumbs.dll"
set "ASM=AdlanysThumbs, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null"
reg add "%K%" /ve /d "Adlany's Look thumbnails" /f >nul
for %%s in ("" "\1.0.0.0") do (
  reg add "%K%\InprocServer32%%~s" /ve /d "mscoree.dll" /f >nul
  reg add "%K%\InprocServer32%%~s" /v ThreadingModel /d "Both" /f >nul
  reg add "%K%\InprocServer32%%~s" /v Class /d "AdlanysThumbs.ThumbProvider" /f >nul
  reg add "%K%\InprocServer32%%~s" /v Assembly /d "%ASM%" /f >nul
  reg add "%K%\InprocServer32%%~s" /v RuntimeVersion /d "v4.0.30319" /f >nul
  reg add "%K%\InprocServer32%%~s" /v CodeBase /d "%CB%" /f >nul
)
for %%e in (.ai .psd .psb .pdf .indd .eps .svg .svgz .tga) do (
  reg add "HKCU\Software\Classes\SystemFileAssociations\%%e\ShellEx\{e357fccd-a995-4576-b01f-234630154e96}" /ve /d "%CLSID%" /f >nul
)
rem photos: Adlany's Look makes these thumbnails too, so it can draw the app badge on them
for %%e in (.jpg .jpeg .jfif .jpe .png .gif .bmp .dib .tif .tiff) do (
  reg add "HKCU\Software\Classes\%%e\ShellEx\{e357fccd-a995-4576-b01f-234630154e96}" /ve /d "%CLSID%" /f >nul
  reg add "HKCU\Software\Classes\SystemFileAssociations\%%e\ShellEx\{e357fccd-a995-4576-b01f-234630154e96}" /ve /d "%CLSID%" /f >nul
)

:badges
echo   App badges on thumbnails (Ps, Ai, Id, Photos...)...
copy /y "%~dp0badges.ps1" "%OUT%\badges.ps1" >nul
powershell -NoProfile -ExecutionPolicy Bypass -File "%OUT%\badges.ps1"

if "%SILENT%"=="1" goto :start
echo   Refreshing File Explorer (the taskbar blinks for a second)...
taskkill /im explorer.exe /f >nul 2>&1
ping -n 2 127.0.0.1 >nul
del /f /q /a "%LOCALAPPDATA%\Microsoft\Windows\Explorer\thumbcache_*.db" >nul 2>&1
start "" explorer.exe
ping -n 3 127.0.0.1 >nul

:start
echo   Step 3/3: starting...
powershell -NoProfile -ExecutionPolicy Bypass -Command "$s=(New-Object -ComObject WScript.Shell).CreateShortcut([Environment]::GetFolderPath('Programs')+'\Adlany''s Look.lnk'); $s.TargetPath='%OUT%\AdlanysLook.exe'; $s.Save()" >nul 2>&1
start "" "%OUT%\AdlanysLook.exe"
echo.
echo   Done! Adlany's Look is running (lime "A" icon near the clock).
echo   In File Explorer, select a file and press Space.
if "%THUMBS%"=="1" echo   AI, PSD, PDF, INDD, EPS, SVG and TGA files now show their picture
if "%THUMBS%"=="1" echo   (View ^> Large icons). Big folders can take a few seconds the first time.
echo   Each thumbnail shows the icon of its app in the corner (Ps, Ai, Id...).
echo   Changed the app that opens a type of file? Double-click BADGES.bat.
echo.
if "%SILENT%"=="0" pause
