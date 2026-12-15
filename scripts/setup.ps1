<#
.SYNOPSIS
    Installs everything needed to build, run and test this project on Windows.

.DESCRIPTION
    1. .NET SDK 10 or newer  (winget: Microsoft.DotNet.SDK.10)
    2. Node.js 24+ and npm   (winget: OpenJS.NodeJS.LTS)
    3. Docker Desktop        (winget: Docker.DockerDesktop) - PostgreSQL for the app and the API tests
    4. dotnet-ef global tool (to add migrations / produce migration scripts)
    5. Restores and builds the .NET solution, runs `npm ci` in web/
    6. Pulls the postgres:17 image used by docker compose and Testcontainers

    Already installed tools are detected and skipped, so it is safe to run again.

.PARAMETER RunTests
    Runs `dotnet test` and the web tests at the end, to prove the setup works.

.PARAMETER SkipDocker
    Does not install or check Docker. API tests then need RESERVATIONS_TEST_DB or Postgres on localhost:5432.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\setup.ps1 -RunTests
#>
[CmdletBinding()]
param(
    [switch]$RunTests,
    [switch]$SkipDocker
)

# Not 'Stop': in Windows PowerShell 5.1 that turns any stderr line of a native tool (docker, npm warnings)
# into a fatal error. Failures are caught through exit codes and `throw` instead.
$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
$problems = New-Object System.Collections.Generic.List[string]

function Write-Step([string]$text) { Write-Host "`n==> $text" -ForegroundColor Cyan }
function Write-Ok([string]$text)   { Write-Host "    $text" -ForegroundColor Green }
function Write-Warn([string]$text) { Write-Host "    $text" -ForegroundColor Yellow; $problems.Add($text) }

function Test-Command([string]$name) { [bool](Get-Command $name -ErrorAction SilentlyContinue) }

# winget installs update PATH in the registry, not in this session: reload it.
function Update-SessionPath {
    $machine = [Environment]::GetEnvironmentVariable('Path', 'Machine')
    $user = [Environment]::GetEnvironmentVariable('Path', 'User')
    $env:Path = "$machine;$user"
}

function Install-WithWinget([string]$id) {
    if (-not (Test-Command 'winget')) {
        throw "winget is not available. Install '$id' by hand (or install App Installer from the Microsoft Store) and run this script again."
    }
    Write-Host "    Installing $id with winget..."
    winget install --id $id --exact --silent --accept-package-agreements --accept-source-agreements
    if ($LASTEXITCODE -ne 0) { throw "winget failed to install $id (exit code $LASTEXITCODE)." }
    Update-SessionPath
}

function Invoke-Native([string]$what, [scriptblock]$command) {
    & $command
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit code $LASTEXITCODE)." }
}

# --- 1. .NET SDK 10+ ----------------------------------------------------------
Write-Step '.NET SDK 10+ (the projects target net10.0)'
function Test-DotnetSdk {
    if (-not (Test-Command 'dotnet')) { return $false }
    foreach ($line in (dotnet --list-sdks)) {
        if ($line -match '^(\d+)\.' -and [int]$Matches[1] -ge 10) { return $true }
    }
    return $false
}
if (-not (Test-DotnetSdk)) {
    Install-WithWinget 'Microsoft.DotNet.SDK.10'
    if (-not (Test-DotnetSdk)) { throw '.NET SDK 10 is still not found after install. Open a new terminal and run the script again.' }
}
Write-Ok ("dotnet " + (dotnet --version))

# --- 2. Node.js 24+ -----------------------------------------------------------
Write-Step 'Node.js 24+'
function Get-NodeMajor {
    if (-not (Test-Command 'node')) { return 0 }
    return [int]((node --version).TrimStart('v').Split('.')[0])
}
if ((Get-NodeMajor) -lt 24) {
    Install-WithWinget 'OpenJS.NodeJS.LTS'
    if ((Get-NodeMajor) -lt 24) { throw "Node.js 24 or newer is required, found '$(node --version)'. Upgrade Node.js and run the script again." }
}
Write-Ok ("node " + (node --version) + ", npm " + (npm --version))

# --- 3. Docker ----------------------------------------------------------------
$dockerRunning = $false
if (-not $SkipDocker) {
    Write-Step 'Docker'
    if (-not (Test-Command 'docker')) {
        Install-WithWinget 'Docker.DockerDesktop'
        $dockerBin = Join-Path $env:ProgramFiles 'Docker\Docker\resources\bin'
        if (Test-Path $dockerBin) { $env:Path += ";$dockerBin" }
    }
    if (Test-Command 'docker') {
        docker info 2>&1 | Out-Null
        $dockerRunning = ($LASTEXITCODE -eq 0)
        if ($dockerRunning) {
            Write-Ok ((docker --version) -join ' ')
        } else {
            Write-Warn 'Docker is installed but not running. Start Docker Desktop (a sign-out/reboot may be needed after a fresh install), then run this script again to pull postgres:17.'
        }
    } else {
        Write-Warn 'Docker was installed but is not on PATH yet. Open a new terminal and run this script again.'
    }
}

# --- 4. dotnet-ef -------------------------------------------------------------
Write-Step 'dotnet-ef tool'
$efInstalled = (dotnet tool list --global) -match '^dotnet-ef\s'
if ($efInstalled) {
    Invoke-Native 'Updating dotnet-ef' { dotnet tool update --global dotnet-ef --version '10.*' }
} else {
    Invoke-Native 'Installing dotnet-ef' { dotnet tool install --global dotnet-ef --version '10.*' }
}
Write-Ok 'dotnet-ef installed'

# --- 5. Project dependencies --------------------------------------------------
Write-Step 'Restoring and building the .NET solution'
Push-Location $root
try {
    Invoke-Native 'dotnet build' { dotnet build RestaurantReservations.sln }
} finally { Pop-Location }
Write-Ok 'Solution built'

Write-Step 'Installing web UI packages (npm ci)'
Push-Location (Join-Path $root 'web')
try {
    Invoke-Native 'npm ci' { npm ci }
} finally { Pop-Location }
Write-Ok 'web/node_modules ready'

# --- 6. PostgreSQL image ------------------------------------------------------
if ($dockerRunning) {
    Write-Step 'Pulling postgres:17'
    Invoke-Native 'docker pull' { docker pull postgres:17 }
    Write-Ok 'postgres:17 ready'
}

# --- Optional: tests ----------------------------------------------------------
if ($RunTests) {
    Write-Step 'Running .NET tests'
    Push-Location $root
    try {
        # Fail rather than skip the API tests when no database is reachable, so a pass means they ran.
        $env:RESERVATIONS_TEST_REQUIRE_DB = 'true'
        Invoke-Native 'dotnet test' { dotnet test RestaurantReservations.sln --no-build }
    } finally {
        Remove-Item Env:RESERVATIONS_TEST_REQUIRE_DB -ErrorAction SilentlyContinue
        Pop-Location
    }

    Write-Step 'Running web tests'
    Push-Location (Join-Path $root 'web')
    try { Invoke-Native 'npm test' { npm test } } finally { Pop-Location }
}

# --- Summary ------------------------------------------------------------------
Write-Host ''
if ($problems.Count -gt 0) {
    Write-Host 'Setup finished with warnings:' -ForegroundColor Yellow
    $problems | ForEach-Object { Write-Host "  - $_" -ForegroundColor Yellow }
} else {
    Write-Host 'Setup complete.' -ForegroundColor Green
}
Write-Host @'

Next steps:
  docker compose up --build                     # whole stack: http://localhost:3000, API http://localhost:8080/swagger
  dotnet test                                   # all .NET tests
  cd web; npm test                              # web UI tests
'@
