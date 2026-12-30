import { spawn } from "node:child_process";
import { createServer } from "node:net";
import { mkdir, writeFile } from "node:fs/promises";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const root = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const assembly = resolve(root, process.env.DOCRESA_API_ASSEMBLY ?? "backend/src/Docresa.Api/bin/Release/net10.0/Docresa.Api.dll");
const output = resolve(root, "docs/contracts/openapi.v1.json");
const server = createServer();
server.listen(0, "127.0.0.1");
await new Promise((done, fail) => {
  server.once("listening", done);
  server.once("error", fail);
});
const { port } = server.address();
await new Promise(done => server.close(done));
const environment = { ...process.env, ASPNETCORE_ENVIRONMENT: "Development", ASPNETCORE_URLS: `http://127.0.0.1:${port}` };
for (const key of ["DOCRESA_DEFAULT_CONFIG_FILE", "DOCRESA_ENV_CONFIG_FILE", "DOCRESA_CONFIG_FILE", "DOCRESA_SECRETS_FILE"]) delete environment[key];
const child = spawn(process.env.DOTNET ?? "dotnet", [assembly], {
  cwd: root,
  env: environment,
  stdio: "ignore",
});

try {
  let response;
  const deadline = Date.now() + 30_000;
  while (Date.now() < deadline) {
    if (child.exitCode !== null) throw new Error(`API exited before OpenAPI was available (exit ${child.exitCode}).`);
    try {
      response = await fetch(`http://127.0.0.1:${port}/openapi/v1.json`, { signal: AbortSignal.timeout(1000) });
      if (response.ok) break;
    } catch {
      await new Promise(done => setTimeout(done, 250));
    }
  }
  if (!response?.ok) throw new Error("Development API did not serve OpenAPI within 30 seconds.");
  const openApi = await response.json();
  delete openApi.servers;
  await mkdir(dirname(output), { recursive: true });
  await writeFile(output, `${JSON.stringify(openApi, null, 2)}\n`);
} finally {
  if (child.exitCode === null) child.kill();
}
