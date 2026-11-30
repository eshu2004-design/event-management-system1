$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
$folder = Join-Path $env:LOCALAPPDATA 'XYZEvents'
New-Item -ItemType Directory -Force $folder | Out-Null
foreach ($role in @('Organiser','SuperAdmin')) {
    $file = Join-Path $folder "$role.xml"
    if (-not (Test-Path $file)) {
        $password = 'Demo!' + [guid]::NewGuid().ToString('N') + '7'
        $secure = ConvertTo-SecureString $password -AsPlainText -Force
        $credential = New-Object System.Management.Automation.PSCredential("$role@example.test",$secure)
        $credential | Export-Clixml -Path $file
    }
    $credential = Import-Clixml $file
    $password = $credential.GetNetworkCredential().Password
    [Environment]::SetEnvironmentVariable("Seed__${role}__Email",$credential.UserName)
    [Environment]::SetEnvironmentVariable("Seed__${role}__Password",$password)
    Write-Host "Local $role sign-in: $($credential.UserName)    $password"
}
$env:ASPNETCORE_ENVIRONMENT='Development'
$env:Demo__SeedEvents='true'
Start-Job {for($i=0;$i -lt 180;$i++){try{if((Invoke-WebRequest -UseBasicParsing http://localhost:5080/health -TimeoutSec 2).StatusCode -eq 200){Start-Process http://localhost:5080;break}}catch{};Start-Sleep 2}} | Out-Null
dotnet run --project src/Ems.Api --no-launch-profile --urls http://localhost:5080
exit $LASTEXITCODE
