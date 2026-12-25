[CmdletBinding()]
param(
    [string]$PgBin = $env:P2PULSE_PG_BIN
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$localDir = Join-Path $repoRoot '.local'
$dataDir = Join-Path $localDir 'postgres-data'
$workerPidFile = Join-Path $localDir 'worker.pid'

if ([string]::IsNullOrWhiteSpace($PgBin)) {
    $PgBin = @(
        'C:\Program Files\PostgreSQL\18\bin',
        'C:\Program Files\PostgreSQL\17\bin'
    ) | Where-Object { Test-Path -LiteralPath (Join-Path $_ 'pg_ctl.exe') } | Select-Object -First 1
}

if (Test-Path -LiteralPath $workerPidFile) {
    $workerPid = [int](Get-Content -LiteralPath $workerPidFile -Raw).Trim()
    $worker = Get-CimInstance Win32_Process -Filter "ProcessId = $workerPid" -ErrorAction SilentlyContinue
    if ($worker -and $worker.CommandLine -like '*P2Pulse.Worker.dll*') {
        Stop-Process -Id $workerPid -Force
        Write-Host "Stopped P2Pulse.Worker (PID $workerPid)."
    }
    else {
        Write-Host "P2Pulse.Worker (PID $workerPid) is not running."
    }

    Remove-Item -LiteralPath $workerPidFile -Force -ErrorAction SilentlyContinue
}
else {
    Write-Host 'P2Pulse.Worker PID file was not found.'
}

if ($PgBin -and (Test-Path -LiteralPath (Join-Path $PgBin 'pg_ctl.exe')) -and (Test-Path -LiteralPath (Join-Path $dataDir 'PG_VERSION'))) {
    & (Join-Path $PgBin 'pg_ctl.exe') -D $dataDir -m fast -w stop
    if ($LASTEXITCODE -ne 0) {
        throw "PostgreSQL failed to stop with exit code $LASTEXITCODE"
    }
    Write-Host 'Stopped local PostgreSQL.'
}
else {
    Write-Host 'Local PostgreSQL cluster was not found or PostgreSQL tools are unavailable.'
}
