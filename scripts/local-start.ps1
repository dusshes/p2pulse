[CmdletBinding()]
param(
    [string]$PgBin = $env:P2PULSE_PG_BIN,
    [int]$Port = 5434
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$localDir = Join-Path $repoRoot '.local'
$dataDir = Join-Path $localDir 'postgres-data'
$logDir = Join-Path $localDir 'logs'
$workerProject = Join-Path $repoRoot 'src\P2Pulse.Worker\P2Pulse.Worker.csproj'
$workerDll = Join-Path $repoRoot 'src\P2Pulse.Worker\bin\Release\net10.0\P2Pulse.Worker.dll'
$workerPidFile = Join-Path $localDir 'worker.pid'
$connectionString = "Host=127.0.0.1;Port=$Port;Database=p2pulse;Username=p2pulse;Password=p2pulse"

if ([string]::IsNullOrWhiteSpace($PgBin)) {
    $PgBin = @(
        'C:\Program Files\PostgreSQL\18\bin',
        'C:\Program Files\PostgreSQL\17\bin'
    ) | Where-Object { Test-Path -LiteralPath (Join-Path $_ 'pg_ctl.exe') } | Select-Object -First 1
}

if ([string]::IsNullOrWhiteSpace($PgBin) -or -not (Test-Path -LiteralPath (Join-Path $PgBin 'pg_ctl.exe'))) {
    throw 'PostgreSQL tools were not found. Set P2PULSE_PG_BIN to the PostgreSQL bin directory.'
}

function Get-PgTool([string]$name) {
    $tool = Join-Path $PgBin "$name.exe"
    if (-not (Test-Path -LiteralPath $tool)) {
        throw "PostgreSQL tool not found: $tool"
    }

    return $tool
}

$initdb = Get-PgTool 'initdb'
$pgCtl = Get-PgTool 'pg_ctl'
$psql = Get-PgTool 'psql'
$createdb = Get-PgTool 'createdb'

New-Item -ItemType Directory -Path $localDir, $logDir -Force | Out-Null

if (-not (Test-Path -LiteralPath (Join-Path $dataDir 'PG_VERSION'))) {
    Write-Host "Initializing local PostgreSQL cluster in $dataDir ..."
    $passwordFile = Join-Path $localDir 'postgres-password.tmp'
    try {
        [IO.File]::WriteAllText($passwordFile, 'p2pulse', (New-Object System.Text.UTF8Encoding($false)))
        & $initdb -D $dataDir -U p2pulse -A scram-sha-256 --pwfile=$passwordFile -E UTF8 --locale=C
        if ($LASTEXITCODE -ne 0) {
            throw "initdb failed with exit code $LASTEXITCODE"
        }
    }
    finally {
        Remove-Item -LiteralPath $passwordFile -Force -ErrorAction SilentlyContinue
    }
}

$previousPgPassword = $env:PGPASSWORD
$env:PGPASSWORD = 'p2pulse'
try {
    & $pgCtl -D $dataDir status *> $null
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Starting PostgreSQL on 127.0.0.1:$Port ..."
        & $pgCtl -D $dataDir -l (Join-Path $logDir 'postgres.log') -o "-p $Port -h 127.0.0.1" -w start
        if ($LASTEXITCODE -ne 0) {
            throw "PostgreSQL failed to start; see $(Join-Path $logDir 'postgres.log')"
        }
    }

    $databaseExists = & $psql -h 127.0.0.1 -p $Port -U p2pulse -d postgres -At -c "SELECT 1 FROM pg_database WHERE datname = 'p2pulse';"
    if ($LASTEXITCODE -ne 0) {
        throw "Cannot connect to local PostgreSQL on 127.0.0.1:$Port"
    }

    if ($databaseExists -notcontains '1') {
        & $createdb -h 127.0.0.1 -p $Port -U p2pulse p2pulse
        if ($LASTEXITCODE -ne 0) {
            throw "createdb failed with exit code $LASTEXITCODE"
        }
    }
}
finally {
    $env:PGPASSWORD = $previousPgPassword
}

Write-Host 'Building P2Pulse.Worker (Release)...'
& dotnet build $workerProject --configuration Release --nologo --verbosity quiet
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build failed with exit code $LASTEXITCODE"
}

$workerAlreadyRunning = $false
if (Test-Path -LiteralPath $workerPidFile) {
    $existingPid = [int](Get-Content -LiteralPath $workerPidFile -Raw).Trim()
    $existingProcess = Get-CimInstance Win32_Process -Filter "ProcessId = $existingPid" -ErrorAction SilentlyContinue
    if ($existingProcess -and $existingProcess.CommandLine -like '*P2Pulse.Worker.dll*') {
        $workerAlreadyRunning = $true
        Write-Host "P2Pulse.Worker is already running (PID $existingPid)."
    }
}

if (-not $workerAlreadyRunning) {
    $previousConnectionString = [Environment]::GetEnvironmentVariable('ConnectionStrings__Postgres', 'Process')
    [Environment]::SetEnvironmentVariable('ConnectionStrings__Postgres', $connectionString, 'Process')
    try {
        $worker = Start-Process -FilePath 'dotnet' `
            -ArgumentList @($workerDll) `
            -WorkingDirectory $repoRoot `
            -RedirectStandardOutput (Join-Path $logDir 'worker.log') `
            -RedirectStandardError (Join-Path $logDir 'worker.err.log') `
            -WindowStyle Hidden `
            -PassThru
    }
    finally {
        [Environment]::SetEnvironmentVariable('ConnectionStrings__Postgres', $previousConnectionString, 'Process')
    }

    Set-Content -LiteralPath $workerPidFile -Value $worker.Id -Encoding ascii
    Start-Sleep -Seconds 2
    $worker.Refresh()
    if ($worker.HasExited) {
        $errorTail = Get-Content -LiteralPath (Join-Path $logDir 'worker.err.log') -Tail 30 -ErrorAction SilentlyContinue
        $logTail = Get-Content -LiteralPath (Join-Path $logDir 'worker.log') -Tail 30 -ErrorAction SilentlyContinue
        Write-Host ($errorTail -join [Environment]::NewLine)
        Write-Host ($logTail -join [Environment]::NewLine)
        throw "P2Pulse.Worker exited during startup (exit code $($worker.ExitCode)); see logs in $logDir"
    }

    Write-Host "P2Pulse.Worker started (PID $($worker.Id)). Log: $(Join-Path $logDir 'worker.log')"
}

Write-Host "PostgreSQL: 127.0.0.1:$Port (database p2pulse, user p2pulse)"
Write-Host 'Check worker log with: Get-Content .local\logs\worker.log -Tail 30 -Wait'
Write-Host 'Stop local stack with: .\scripts\local-stop.ps1'
