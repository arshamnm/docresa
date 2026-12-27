import { spawn, spawnSync } from "node:child_process";
import { createRequire } from "node:module";
import { fileURLToPath } from "node:url";

const dotnet = process.env.DOTNET ?? "dotnet";
const pnpm = process.env.PNPM ?? (process.platform === "win32" ? "pnpm.cmd" : "pnpm");
const commonEnvironment = {
  ...process.env,
  ASPNETCORE_ENVIRONMENT: "Development",
  DOTNET_ENVIRONMENT: "Development",
};
const webRoot = fileURLToPath(new URL("../apps/web", import.meta.url));
const webRequire = createRequire(new URL("../apps/web/package.json", import.meta.url));
const children = [
  spawn(dotnet, ["run", "--project", "backend/src/Docresa.Api/Docresa.Api.csproj", "--configuration", "Release", "--no-launch-profile"], {
    env: { ...commonEnvironment, ASPNETCORE_URLS: "http://127.0.0.1:5080" }, stdio: "inherit", shell: false,
  }),
  spawn(dotnet, ["run", "--project", "backend/src/Docresa.Worker/Docresa.Worker.csproj", "--configuration", "Release", "--no-launch-profile"], {
    env: commonEnvironment, stdio: "inherit", shell: false,
  }),
  process.platform === "win32"
    ? spawn(process.execPath, [webRequire.resolve("next/dist/bin/next"), "dev", "--hostname", "127.0.0.1", "--port", "3000"], {
      cwd: webRoot, env: process.env, stdio: "inherit",
    })
    : spawn(pnpm, ["--filter", "@docresa/web", "exec", "next", "dev", "--hostname", "127.0.0.1", "--port", "3000"], {
      env: process.env, stdio: "inherit",
    }),
];
let stopping = false;
function stop(code = 0) {
  if (stopping) return;
  stopping = true;
  process.exitCode = code;
  if (process.platform === "win32") {
    // Let console Ctrl+C reach the services, then remove any remaining process trees.
    setTimeout(() => {
      for (const child of children) {
        if (child.pid && child.exitCode === null) {
          spawnSync("taskkill.exe", ["/PID", String(child.pid), "/T", "/F"], { stdio: "ignore", windowsHide: true });
        }
      }
    }, 1500);
  } else {
    for (const child of children) if (child.exitCode === null) child.kill();
  }
}
for (const child of children) {
  child.on("error", error => {
    console.error(`Could not start a development service: ${error.message}`);
    stop(1);
  });
  child.on("exit", (code, signal) => {
    if (!stopping) {
      console.error(`A development service stopped (${signal ?? code ?? "unknown"}).`);
      stop(code && code !== 0 ? code : 1);
    }
  });
}
process.on("SIGINT", () => stop(0));
process.on("SIGTERM", () => stop(0));
