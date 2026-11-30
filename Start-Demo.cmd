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
set ASPNETCORE_ENVIRONMENT=Development
start "" powershell -NoProfile -Command "for($i=0;$i -lt 180;$i++){try{if((Invoke-WebRequest -UseBasicParsing http://localhost:5080/health -TimeoutSec 2).StatusCode -eq 200){Start-Process http://localhost:5080;break}}catch{};Start-Sleep 2}"
dotnet run --project src/Ems.Api --no-launch-profile --urls http://localhost:5080
if not errorlevel 1 exit /b
:fail
echo Check the message above. The demo requires the .NET 10 SDK and internet on first run.
pause
