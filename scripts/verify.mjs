import { spawnSync } from "node:child_process";

const pnpm = process.platform === "win32" ? "pnpm.cmd" : "pnpm";
const dotnet = process.env.DOTNET ?? (process.platform === "win32" ? "dotnet.exe" : "dotnet");

function run(command, args, cwd = process.cwd()) {
  const result = spawnSync(command, args, { cwd, stdio: "inherit", shell: process.platform === "win32" && command.endsWith(".cmd"), env: process.env });
  if (result.error) throw result.error;
  if (result.status !== 0) process.exit(result.status ?? 1);
}

function pnpmRun(...args) {
  run(pnpm, args);
}

function dotnetRun(...args) {
  run(dotnet, args);
}

const [task] = process.argv.slice(2);
const tasks = {
  lint() {
    pnpmRun("--filter", "@docresa/web", "run", "lint");
  },
  typecheck() {
    pnpmRun("--filter", "@docresa/document-schema", "run", "typecheck");
    pnpmRun("--filter", "@docresa/web", "run", "typecheck");
    pnpmRun("--filter", "@docresa/renderer", "run", "typecheck");
  },
  build() {
    pnpmRun("--filter", "@docresa/renderer", "run", "build");
    dotnetRun("build", "backend/Docresa.sln", "--configuration", "Release");
    pnpmRun("--filter", "@docresa/web", "run", "build");
  },
  test() {
    pnpmRun("--filter", "@docresa/document-schema", "run", "test");
    pnpmRun("--filter", "@docresa/web", "run", "test:interaction");
    pnpmRun("--filter", "@docresa/renderer", "run", "fonts:check");
    if (process.platform === "win32" && process.env.DOCRESA_WSL_DISTRO && process.env.DOCRESA_WSL_IMPORTER_ROOT && process.env.DOCRESA_WSL_NODE) {
      const importer = process.env.DOCRESA_WSL_IMPORTER_ROOT + "/packages/design-importer/test";
      run("wsl.exe", ["--distribution", process.env.DOCRESA_WSL_DISTRO, "--exec", process.env.DOCRESA_WSL_NODE,
        "--test", importer + "/import-psd.test.mjs", importer + "/normalize-raster.test.mjs"]);
    } else {
      pnpmRun("--filter", "@docresa/design-importer", "run", "test");
    }
    dotnetRun("test", "backend/tests/Docresa.UnitTests/Docresa.UnitTests.csproj", "--configuration", "Release");
    const rendererHangTimeout = process.env.DOCRESA_RUN_RENDER_BENCHMARKS === "1" ? "4h" : "2m";
    dotnetRun("test", "backend/tests/Docresa.RenderingTests/Docresa.RenderingTests.csproj", "--configuration", "Release", "--logger", "console;verbosity=detailed", "--blame-hang-timeout", rendererHangTimeout);
  },
  integration() {
    if (!process.env.DOCRESA_TEST_CONNECTION_STRING) {
      console.error("Set DOCRESA_TEST_CONNECTION_STRING to a dedicated PostgreSQL 17 test database before running integration tests.");
      process.exit(2);
    }
    dotnetRun("test", "backend/tests/Docresa.IntegrationTests/Docresa.IntegrationTests.csproj", "--configuration", "Release");
  },
  contract() {
    pnpmRun("contract:generate");
    run("git", ["diff", "--exit-code", "--", "docs/contracts/openapi.v1.json", "apps/web/src/api/generated.ts", "packages/document-schema/src/generated/document-v1.ts"]);
  },
  workflow() {
    run(process.execPath, ["scripts/check-workflow-triggers.mjs"]);
  },
  tracking() {
    pnpmRun("tracking:check");
  },
  verify() {
    for (const name of ["lint", "typecheck", "test", "build", "contract", "workflow", "tracking"]) tasks[name]();
  },
};

if (!tasks[task]) {
  console.error("Usage: node scripts/verify.mjs lint|typecheck|test|integration|build|contract|workflow|tracking|verify");
  process.exit(2);
}

tasks[task]();
