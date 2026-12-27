# Run with PowerShell 7. Downloads portable tools into the ignored .local directory.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$local = Join-Path $root '.local'
$tools = Join-Path $local 'tools'
$downloads = Join-Path $local 'downloads'
New-Item -ItemType Directory -Force $tools, $downloads | Out-Null
$ProgressPreference = 'SilentlyContinue'

function Expand-CheckedArchive($archive, $destination, $algorithm, $expectedHash) {
    $actual = (Get-FileHash -LiteralPath $archive -Algorithm $algorithm).Hash
    if ($actual -ne $expectedHash) { throw "Checksum mismatch for $archive" }
    New-Item -ItemType Directory -Force $destination | Out-Null
    & tar.exe -xf $archive -C $destination
    if ($LASTEXITCODE) { throw "Archive extraction failed for $archive" }
}

$node = Join-Path $tools 'node/node-v24.24.0-win-x64'
if (-not (Test-Path "$node/node.exe")) {
    $name = 'node-v24.24.0-win-x64.zip'
    $base = 'https://nodejs.org/dist/v24.24.0'
    $sums = (Invoke-WebRequest "$base/SHASUMS256.txt").Content
    $line = ($sums -split "`n" | Where-Object { $_.Trim().EndsWith("  $name") } | Select-Object -First 1)
    if (-not $line) { throw 'Node checksum not found.' }
    $archive = Join-Path $downloads $name
    Invoke-WebRequest "$base/$name" -OutFile $archive
    Expand-CheckedArchive $archive (Join-Path $tools 'node') 'SHA256' ($line.Trim() -split '\s+')[0]
}

$sdk = Join-Path $tools 'dotnet'
if (-not (Test-Path "$sdk/dotnet.exe")) {
    $metadata = Invoke-RestMethod 'https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/10.0/releases.json'
    $release = $metadata.releases | Where-Object { $_.sdk.version -eq '10.0.405' } | Select-Object -First 1
    $file = $release.sdk.files | Where-Object { $_.rid -eq 'win-x64' -and $_.name -like '*.zip' } | Select-Object -First 1
    if (-not $file) { throw 'Pinned .NET SDK archive not found.' }
    $archive = Join-Path $downloads 'dotnet-sdk.zip'
    Invoke-WebRequest $file.url -OutFile $archive
    Expand-CheckedArchive $archive $sdk 'SHA512' $file.hash
}

$env:PATH = "$node;$sdk;$env:PATH"
$pnpm = Join-Path $tools 'pnpm'
if (-not (Test-Path "$pnpm/node_modules/.bin/pnpm.cmd")) {
    & "$node/npm.cmd" install --prefix $pnpm --no-audit --no-fund pnpm@10.34.10
    if ($LASTEXITCODE) { throw 'pnpm installation failed.' }
}
$pg = Join-Path $tools 'postgres'
if (-not (Test-Path "$pg/bin/postgres.exe")) {
    $package = Join-Path $tools 'postgres-package'
    & "$node/npm.cmd" install --prefix $package --no-audit --no-fund --ignore-scripts '@embedded-postgres/windows-x64@17.12.0-beta.19'
    if ($LASTEXITCODE) { throw 'PostgreSQL installation failed.' }
    Copy-Item -LiteralPath "$package/node_modules/@embedded-postgres/windows-x64/native" -Destination $pg -Recurse
}
$poppler = Join-Path $tools 'poppler'
if (-not (Get-ChildItem $poppler -Recurse -Filter pdfinfo.exe -ErrorAction SilentlyContinue | Select-Object -First 1)) {
    $archive = Join-Path $downloads 'poppler.zip'
    Invoke-WebRequest 'https://github.com/oschwartz10612/poppler-windows/releases/download/v26.09.0-0/Release-26.09.0-0.zip' -OutFile $archive
    Expand-CheckedArchive $archive $poppler 'SHA256' '7a6f256a0ddf7536182246a5733331bf4677cbcc34f4663774947ad34556c8d0'
}
$env:PATH = "$pnpm/node_modules/.bin;$env:PATH"
$env:DOTNET_ROOT = $sdk
Set-Location $root
& "$pnpm/node_modules/.bin/pnpm.cmd" install --frozen-lockfile
if ($LASTEXITCODE) { throw 'Workspace dependency installation failed.' }
& "$PSScriptRoot/local-windows.ps1" -Action prepare
