@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>nul || goto install
dotnet --list-sdks | findstr /b "10." >nul && goto launch
:install
echo Installing Microsoft .NET 10 SDK for this demo...
winget install --id Microsoft.DotNet.SDK.10 --exact --accept-source-agreements --accept-package-agreements
if errorlevel 1 goto fail
set "PATH=%ProgramFiles%\dotnet;%PATH%"
:launch
powershell -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0scripts\start-local.ps1"
if not errorlevel 1 exit /b
:fail
echo Check the message above. The demo requires the .NET 10 SDK and internet on first run.
pause
