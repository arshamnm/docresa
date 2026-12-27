param([string]$Distro = 'Ubuntu-24.04')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$mount = (& wsl.exe --distribution $Distro --exec wslpath -a -u $root).Trim()
if ($LASTEXITCODE -or -not $mount) { throw 'Cannot map the workspace into WSL.' }
& wsl.exe --distribution $Distro --exec bash "$mount/scripts/wsl-importer-setup.sh" $mount
if ($LASTEXITCODE) { throw 'WSL importer setup failed.' }
$homePath = (& wsl.exe --distribution $Distro --exec printenv HOME).Trim()
if ($LASTEXITCODE -or -not $homePath.StartsWith('/')) { throw 'Cannot locate the WSL user home.' }
$base = "$homePath/.local/share/docresa"
$settings = @{ distro = $Distro; root = "$base/importer"; node = "$base/tools/node/bin/node"; mount = $mount }
New-Item -ItemType Directory -Force (Join-Path $root '.local') | Out-Null
[System.IO.File]::WriteAllText((Join-Path $root '.local/wsl-importer.json'),
    ($settings | ConvertTo-Json), [System.Text.UTF8Encoding]::new($false))
Write-Output 'WSL importer configured. Start with scripts/local-windows.ps1.'
