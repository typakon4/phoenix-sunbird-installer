@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Windows .NET Framework 4 x64 compiler not found.
  exit /b 1
)

set "MODE=%~1"
if "%MODE%"=="" set "MODE=all"
set "CACHE=%~dp0.build-cache-v085"

echo [1/4] Compiling lightweight Online installer (Phoenix-Sunbird-Setup-Online.exe)...
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /debug- /warn:4 /warnaserror+ /codepage:65001 ^
  /define:ONLINE ^
  /win32manifest:setup.manifest /win32icon:app.ico ^
  /out:"%~dp0Phoenix-Sunbird-Setup-Online.exe" ^
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Core.dll ^
  /reference:System.IO.Compression.dll /reference:System.Net.Http.dll /reference:System.Web.Extensions.dll ^
  /resource:preset.json,Preset /resource:app.ico,AppIcon ^
  Setup.cs SelfTests.cs
if errorlevel 1 exit /b 1
echo Built Phoenix-Sunbird-Setup-Online.exe

if /i "%MODE%"=="online" goto done

if not exist "%CACHE%\app\Discord.exe" (
  if exist "%CACHE%\full.distro" (
    echo [2/4] Unpacking official Discord Phoenix full.distro via UnpackDistro.ps1...
    pwsh -NoProfile -File "%~dp0UnpackDistro.ps1" -DistroPath "%CACHE%\full.distro" -OutputDir "%CACHE%\app" -ExpectedSha256 "4d138bbaa391a1bc0a0e2a149e95e6aa533d0e02fc0fccbf897afd1119cb7c1f" -ExpectedVersion "2.0.101321"
    if errorlevel 1 exit /b 1
  ) else (
    echo Missing %CACHE%\app\Discord.exe and %CACHE%\full.distro - skipping offline bundle.
    goto done
  )
)

if not exist "%CACHE%\sunbird.exe" (
  echo Missing %CACHE%\sunbird.exe - skipping offline bundle.
  goto done
)
if not exist "%CACHE%\phoenix-windows-x86_64.dll" (
  echo Missing %CACHE%\phoenix-windows-x86_64.dll - skipping offline bundle.
  goto done
)
if not exist "%CACHE%\version.txt" (
  echo 2026.12.17.1810-f215d3acb> "%CACHE%\version.txt"
)

echo [2/4] Compiling Offline Setup stub...
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /debug- /warn:4 /warnaserror+ /codepage:65001 ^
  /win32manifest:setup.manifest /win32icon:app.ico ^
  /out:"%CACHE%\SetupStub.exe" ^
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Core.dll ^
  /reference:System.IO.Compression.dll /reference:System.Web.Extensions.dll ^
  /resource:preset.json,Preset /resource:app.ico,AppIcon ^
  Setup.cs SelfTests.cs
if errorlevel 1 exit /b 1

echo [3/4] Compiling Pack utility...
"%CSC%" /nologo /target:exe /platform:x64 /optimize+ /debug- /warn:4 /warnaserror+ /codepage:65001 ^
  /out:"%CACHE%\Pack.exe" ^
  /reference:System.Core.dll /reference:System.IO.Compression.dll /reference:System.Web.Extensions.dll ^
  Pack.cs
if errorlevel 1 exit /b 1

echo [4/4] Packing single-file offline Phoenix-Sunbird-Setup.exe...
"%CACHE%\Pack.exe" ^
  "%CACHE%\SetupStub.exe" ^
  "%~dp0Phoenix-Sunbird-Setup.exe" ^
  "%CACHE%\app" ^
  "%CACHE%\sunbird.exe" ^
  "%CACHE%\phoenix-windows-x86_64.dll" ^
  "%CACHE%\version.txt" ^
  "%CACHE%\plugins" ^
  "%~dp0preset.json"
if errorlevel 1 exit /b 1

echo Done! Built Phoenix-Sunbird-Setup-Online.exe and Phoenix-Sunbird-Setup.exe

:done
endlocal
