@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Windows .NET Framework 4 x64 compiler not found.
  exit /b 1
)

set "CACHE=%~dp0.build-cache"
if not exist "%CACHE%\phoenix-setup.exe" (
  echo Missing %CACHE%\phoenix-setup.exe
  exit /b 1
)
if not exist "%CACHE%\sunbird.exe" (
  echo Missing %CACHE%\sunbird.exe
  exit /b 1
)
if not exist "%CACHE%\phoenix-windows-x86_64.dll" (
  echo Missing %CACHE%\phoenix-windows-x86_64.dll
  exit /b 1
)

echo [1/3] Compiling Setup stub...
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /debug- /warn:4 /codepage:65001 ^
  /win32manifest:setup.manifest /win32icon:app.ico ^
  /out:"%CACHE%\SetupStub.exe" ^
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Core.dll ^
  /reference:System.IO.Compression.dll /reference:System.Web.Extensions.dll /reference:Microsoft.CSharp.dll ^
  /resource:preset.json,Preset /resource:app.ico,AppIcon ^
  Setup.cs SelfTests.cs
if errorlevel 1 exit /b 1

echo [2/3] Compiling Pack utility...
"%CSC%" /nologo /target:exe /platform:x64 /optimize+ /debug- /warn:4 /codepage:65001 ^
  /out:"%CACHE%\Pack.exe" ^
  /reference:System.Core.dll /reference:System.IO.Compression.dll /reference:System.Web.Extensions.dll ^
  Pack.cs
if errorlevel 1 exit /b 1

echo [3/3] Packing single-file offline Phoenix-Sunbird-Setup.exe...
"%CACHE%\Pack.exe" ^
  "%CACHE%\SetupStub.exe" ^
  "%~dp0Phoenix-Sunbird-Setup.exe" ^
  "%CACHE%\phoenix-setup.exe" ^
  "%CACHE%\sunbird.exe" ^
  "%CACHE%\phoenix-windows-x86_64.dll" ^
  "%CACHE%\version.txt" ^
  "%CACHE%\plugins" ^
  "%~dp0preset.json"
if errorlevel 1 exit /b 1

echo Done! Built offline installer: Phoenix-Sunbird-Setup.exe
endlocal
