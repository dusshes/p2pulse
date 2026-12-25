[CmdletBinding()]
param(
    [int]$TimeoutSeconds = 900
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$dockerExe = 'C:\Program Files\Docker\Docker\resources\bin\docker.exe'
$dockerDesktop = 'C:\Program Files\Docker\Docker\Docker Desktop.exe'

if (-not (Test-Path -LiteralPath $dockerExe)) {
    $dockerCommand = Get-Command docker.exe -ErrorAction SilentlyContinue
    if (-not $dockerCommand) {
        throw 'Docker CLI was not found. Install Docker Desktop first.'
    }

    $dockerExe = $dockerCommand.Source
}

& $dockerExe info *> $null
if ($LASTEXITCODE -ne 0) {
    if (-not (Get-Process -Name 'Docker Desktop' -ErrorAction SilentlyContinue)) {
        if (-not (Test-Path -LiteralPath $dockerDesktop)) {
            throw "Docker Desktop executable was not found: $dockerDesktop"
        }

        Write-Host 'Starting Docker Desktop...'
        Start-Process -FilePath $dockerDesktop
    }

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        Start-Sleep -Seconds 5
        & $dockerExe info *> $null
    } while ($LASTEXITCODE -ne 0 -and (Get-Date) -lt $deadline)

    if ($LASTEXITCODE -ne 0) {
        throw "Docker engine did not start within $TimeoutSeconds seconds. Open Docker Desktop, finish any first-run prompt and run this script again."
    }
}

Push-Location $repoRoot
try {
    Write-Host 'Building images and starting P2Pulse (PostgreSQL 17 + worker)...'
    & $dockerExe compose up -d --build
    if ($LASTEXITCODE -ne 0) {
        throw "docker compose up failed with exit code $LASTEXITCODE"
    }

    & $dockerExe compose ps
    Write-Host 'Recent worker log:'
    & $dockerExe compose logs --tail 30 worker
}
finally {
    Pop-Location
}
