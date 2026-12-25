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

function Test-DockerEngine {
    $previousErrorAction = $ErrorActionPreference
    try {
        # Windows PowerShell 5.1 превращает stderr нативной команды в terminating error
        # при ErrorActionPreference=Stop. Для проверки готовности это ожидаемый случай.
        $ErrorActionPreference = 'Continue'
        & $dockerExe info *> $null
        return $LASTEXITCODE -eq 0
    }
    finally {
        $ErrorActionPreference = $previousErrorAction
    }
}

if (-not (Test-DockerEngine)) {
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
    } while (-not (Test-DockerEngine) -and (Get-Date) -lt $deadline)

    if (-not (Test-DockerEngine)) {
        throw "Docker engine did not start within $TimeoutSeconds seconds. Open Docker Desktop, finish any first-run prompt and run this script again."
    }
}

Push-Location $repoRoot
$previousErrorAction = $ErrorActionPreference
try {
    $ErrorActionPreference = 'Continue'
    Write-Host 'Building images and starting P2Pulse (PostgreSQL 17 + worker)...'
    & $dockerExe compose up -d --build
    if ($LASTEXITCODE -ne 0) {
        throw "docker compose up failed with exit code $LASTEXITCODE"
    }

    & $dockerExe compose ps
    if ($LASTEXITCODE -ne 0) {
        throw "docker compose ps failed with exit code $LASTEXITCODE"
    }

    Write-Host 'Recent worker log:'
    & $dockerExe compose logs --tail 30 worker
    if ($LASTEXITCODE -ne 0) {
        throw "docker compose logs failed with exit code $LASTEXITCODE"
    }
}
finally {
    $ErrorActionPreference = $previousErrorAction
    Pop-Location
}
