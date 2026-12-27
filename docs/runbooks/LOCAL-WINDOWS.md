# Local Windows development

Use 64-bit Windows and PowerShell 7 with internet access and sufficient free disk space. The portable setup uses PostgreSQL directly, so Docker Desktop is optional.

From the repository root, run

```powershell
pwsh -NoProfile -File scripts/bootstrap-local-windows.ps1
```

This downloads the pinned Node.js, .NET SDK, pnpm, PostgreSQL and Poppler tools into the ignored `.local/tools` directory, installs locked workspace dependencies, builds the renderer and Worker, installs Playwright Chromium, initializes the loopback database and applies migrations. The script verifies the Node, .NET and Poppler archive checksums and uses the npm registry for pnpm and the portable PostgreSQL package.

Start the application from the repository root with

```bat
.\run-local.bat
```

This prepares and builds the services using the existing local tools. Open http://localhost:3000. Press Ctrl+C to stop the application and the local Docresa PostgreSQL instance. Windows may then ask `Terminate batch job (Y/N)?` Press Y to close the batch job after shutdown. The launcher also stops an already-running instance of this repository's local PostgreSQL cluster.

The batch launcher works from Windows PowerShell or Command Prompt without PowerShell 7. If shutdown was interrupted, stop the local database manually with

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\local-windows.ps1 -Action stop
```

The database, private assets, keys and generated connection secret persist under `.local`. Keep this directory private and back it up if needed. Local registration is enabled and email recovery is disabled by default. The script binds PostgreSQL to 127.0.0.1:5432; stop any conflicting service before starting it. For a preparation-only run, use `-Action prepare`.

To enable PSD and raster imports with an existing Ubuntu WSL 2 distribution, run

```powershell
pwsh -NoProfile -File scripts/setup-wsl-importer.ps1 -Distro Ubuntu-24.04
pwsh -NoProfile -File scripts/local-windows.ps1 -Action start
```

The setup installs pinned Node and importer dependencies in the WSL user's home. Startup synchronizes importer sources and passes the WSL configuration to the API and Worker. Imports use Linux `prlimit` and a wall-time timeout. The WSL user can access mounted Windows drives and the network, so use trusted test files locally. Production remains the documented Linux container deployment.

Run local verification with `pwsh -NoProfile -File scripts/local-windows.ps1 -Action verify`. With the WSL setup configured, importer tests run inside Ubuntu. The optional `scripts/smoke-wsl-imports.mjs` checks raster upload and PSD/PNG worker previews against a running local app and requests deletion of its synthetic account.

## Platform limits

Without the WSL setup, native Windows cannot process PSD or raster-backed imports. The Linux runtime uses its existing `prlimit` path without WSL.

Windows rendering can also differ from the frozen Chromium raster references. See [ISS-0006](../tracking/ISSUES.md) for the observed comparison failure. Reference images and tolerances remain unchanged.
