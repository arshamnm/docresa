$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$pg = Join-Path $root '.local/tools/postgres/bin/pg_ctl.exe'
$data = Join-Path $root '.local/postgres-data'
$code = 0
$env:MSBUILDDISABLENODEREUSE = '1'
$env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
$env:UseSharedCompilation = 'false'

try {
    # Preparation sets the environment for the application in this process.
    & "$PSScriptRoot/local-windows.ps1" -Action prepare
    Set-Location $root
    Write-Host 'Starting Docresa at http://localhost:3000. Press Ctrl+C to stop.'
    & node scripts/dev.mjs
    $code = $LASTEXITCODE
} catch {
    Write-Error $_ -ErrorAction Continue
    $code = 1
} finally {
    if ((Test-Path -LiteralPath $pg) -and (Test-Path -LiteralPath "$data/PG_VERSION")) {
        & $pg -D $data status *> $null
        if ($LASTEXITCODE -eq 0) {
            Write-Host 'Stopping the local Docresa PostgreSQL instance.'
            & $pg -D $data -m fast -w stop
            if ($LASTEXITCODE -ne 0) { Write-Warning 'PostgreSQL stop failed. Run scripts/local-windows.ps1 -Action stop.'; $code = 1 }
        }
    }
}
exit $code
