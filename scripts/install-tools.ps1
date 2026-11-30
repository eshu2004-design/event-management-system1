# Optional full Windows developer workstation setup. Start-Demo.cmd needs only the SDK.
$ErrorActionPreference = 'Stop'
foreach ($id in @('Microsoft.DotNet.SDK.10','OpenJS.NodeJS.LTS','Git.Git','GitHub.cli','Microsoft.VisualStudioCode','Microsoft.AzureCLI','Docker.DockerDesktop')) {
    winget install --id $id --exact --accept-source-agreements --accept-package-agreements
    if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne -1978335189) {
        throw "Check the installer output for $id before continuing."
    }
}
Write-Host 'Open a fresh terminal, start Docker Desktop, then run dotnet tool restore and docker run --rm hello-world.'
