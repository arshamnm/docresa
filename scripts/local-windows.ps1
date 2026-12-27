param([ValidateSet('prepare','start','stop','verify')][string]$Action = 'start')

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$local = Join-Path $root '.local'
$tools = Join-Path $local 'tools'
$node = Join-Path $tools 'node/node-v24.24.0-win-x64'
$sdk = Join-Path $tools 'dotnet'
$pg = Join-Path $tools 'postgres/bin'
$pnpm = Join-Path $tools 'pnpm/node_modules/.bin'
$pdfinfo = Get-ChildItem (Join-Path $tools 'poppler') -Recurse -Filter pdfinfo.exe -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $pdfinfo) { throw 'Missing Poppler pdfinfo. Run bootstrap-local-windows.ps1.' }
$data = Join-Path $local 'postgres-data'
$secrets = Join-Path $local 'secrets.json'
$utf8 = [System.Text.UTF8Encoding]::new($false)

foreach ($file in @("$node/node.exe", "$sdk/dotnet.exe", "$pg/pg_ctl.exe", "$pnpm/pnpm.cmd")) {
    if (-not (Test-Path -LiteralPath $file)) { throw "Missing local tool: $file" }
}
$env:PATH = "$node;$sdk;$pg;$pnpm;$($pdfinfo.DirectoryName);$env:PATH"
$env:DOTNET_ROOT = $sdk
$env:DOCRESA_SECRETS_FILE = $secrets
$env:DOCRESA_CONFIG_FILE = Join-Path $root 'config/docresa.local.json'
$env:PLAYWRIGHT_BROWSERS_PATH = Join-Path $local 'browsers'
Set-Location $root

if ($Action -eq 'stop') {
    if (Test-Path (Join-Path $data 'PG_VERSION')) {
        & "$pg/pg_ctl.exe" -D $data -m fast -w stop
        if ($LASTEXITCODE) { throw 'PostgreSQL stop failed.' }
    }
    exit
}

$wslSettings = Join-Path $local 'wsl-importer.json'
if (Test-Path -LiteralPath $wslSettings) {
    $wsl = Get-Content -Raw -LiteralPath $wslSettings | ConvertFrom-Json
    $env:DOCRESA_WSL_DISTRO = $wsl.distro
    $env:DOCRESA_WSL_IMPORTER_ROOT = $wsl.root
    $env:DOCRESA_WSL_NODE = $wsl.node
    & wsl.exe --distribution $wsl.distro --exec bash "$($wsl.mount)/scripts/wsl-importer-setup.sh" $wsl.mount --sync-only
    if ($LASTEXITCODE) { throw 'WSL importer synchronization failed.' }
} else {
    Write-Warning 'Native Windows imports are limited. Run scripts/setup-wsl-importer.ps1 to enable Ubuntu imports.'
}

New-Item -ItemType Directory -Force $local, "$local/private", "$local/temp", "$local/keys" | Out-Null
if (-not (Test-Path -LiteralPath $secrets)) {
    $bytes = New-Object byte[] 32
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    $password = [BitConverter]::ToString($bytes).Replace('-', '')
    $settings = @{
        Database = @{ ConnectionString = "Host=127.0.0.1;Port=5432;Database=docresa;Username=docresa;Password=$password" }
        Storage = @{ RootPath = "$local/private"; TemporaryRootPath = "$local/temp" }
        Identity = @{ KeyRingPath = "$local/keys" }
    }
    [System.IO.File]::WriteAllText($secrets, ($settings | ConvertTo-Json -Depth 5), $utf8)
}
$settings = Get-Content -Raw -LiteralPath $secrets | ConvertFrom-Json
if ($settings.Database.ConnectionString -notmatch '(?:^|;)Password=([^;]+)') {
    throw 'The local connection string must contain a password.'
}
$password = $Matches[1]
if (-not (Test-Path -LiteralPath $env:DOCRESA_CONFIG_FILE)) {
    [System.IO.File]::WriteAllText($env:DOCRESA_CONFIG_FILE, '{"Site":{"PublicOrigin":"http://localhost:3000"}}', $utf8)
}
if (-not (Test-Path (Join-Path $data 'PG_VERSION'))) {
    $pwfile = Join-Path $local 'init-password.tmp'
    try {
        [System.IO.File]::WriteAllText($pwfile, $password, $utf8)
        & "$pg/initdb.exe" -D $data -U docresa --auth=scram-sha-256 "--pwfile=$pwfile" -E UTF8
        if ($LASTEXITCODE) { throw 'PostgreSQL initialization failed.' }
    } finally {
        if (Test-Path -LiteralPath $pwfile) { Remove-Item -LiteralPath $pwfile }
    }
}
& "$pg/pg_ctl.exe" -D $data status *> $null
if ($LASTEXITCODE) {
    & "$pg/pg_ctl.exe" -D $data -l "$local/postgres.log" -o '-h 127.0.0.1 -p 5432' -w start
    if ($LASTEXITCODE) { throw 'PostgreSQL startup failed. See .local/postgres.log.' }
}
# EF creates the database if it does not already exist.
& "$sdk/dotnet.exe" restore backend/Docresa.sln
if ($LASTEXITCODE) { throw '.NET dependency restore failed.' }
& "$pnpm/pnpm.cmd" --filter '@docresa/renderer' run build
if ($LASTEXITCODE) { throw 'Renderer build failed.' }
& "$sdk/dotnet.exe" build backend/src/Docresa.Worker --configuration Release --no-restore
if ($LASTEXITCODE) { throw 'Worker build failed.' }
$playwright = Join-Path $root 'backend/src/Docresa.Worker/bin/Release/net10.0/.playwright'
& "$playwright/node/win32_x64/node.exe" "$playwright/package/cli.js" install chromium
if ($LASTEXITCODE) { throw 'Chromium installation failed.' }
& "$pnpm/pnpm.cmd" db:migrate
if ($LASTEXITCODE) { throw 'Database migration failed.' }
if ($Action -eq 'start') {
    & "$pnpm/pnpm.cmd" dev
    exit $LASTEXITCODE
}
if ($Action -eq 'verify') {
    & "$pnpm/pnpm.cmd" verify
    exit $LASTEXITCODE
}
