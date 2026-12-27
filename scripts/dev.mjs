import { spawn } from "node:child_process";

const dotnet = process.env.DOTNET ?? "dotnet";
const pnpm = process.env.PNPM ?? (process.platform === "win32" ? "pnpm.cmd" : "pnpm");
const commonEnvironment = {
  ...process.env,
  ASPNETCORE_ENVIRONMENT: "Development",
  DOTNET_ENVIRONMENT: "Development",
};
const children = [
  spawn(dotnet, ["run", "--project", "backend/src/Docresa.Api/Docresa.Api.csproj", "--configuration", "Release", "--no-launch-profile"], {
    env: { ...commonEnvironment, ASPNETCORE_URLS: "http://127.0.0.1:5080" }, stdio: "inherit", shell: false,
  }),
  spawn(dotnet, ["run", "--project", "backend/src/Docresa.Worker/Docresa.Worker.csproj", "--configuration", "Release", "--no-launch-profile"], {
    env: commonEnvironment, stdio: "inherit", shell: false,
  }),
  spawn(pnpm, ["--filter", "@docresa/web", "exec", "next", "dev", "--hostname", "127.0.0.1", "--port", "3000"], {
    env: process.env, stdio: "inherit", shell: process.platform === "win32",
  }),
];
let stopping = false;
function stop(code = 0) {
  if (stopping) return;
  stopping = true;
  for (const child of children) if (child.exitCode === null) child.kill();
  process.exitCode = code;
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
