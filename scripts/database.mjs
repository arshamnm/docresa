import { spawnSync } from "node:child_process";
import { readFile } from "node:fs/promises";

function run(command, args, env = process.env) {
  const result = spawnSync(command, args, { stdio: "inherit", shell: false, env });
  if (result.error) throw result.error;
  if (result.status !== 0) process.exit(result.status ?? 1);
}

const [action] = process.argv.slice(2);
if (action === "up") {
  run(process.env.DOCKER ?? "docker", ["compose", "up", "--detach", "--wait", "db"]);
} else if (action === "down") {
  run(process.env.DOCKER ?? "docker", ["compose", "down"]);
} else if (action === "migrate") {
  const dotnet = process.env.DOTNET ?? "dotnet";
  let connectionString = process.env.DOCRESA_EF_CONNECTION_STRING;
  if (!connectionString && process.env.DOCRESA_SECRETS_FILE) {
    const secrets = JSON.parse(await readFile(process.env.DOCRESA_SECRETS_FILE, "utf8"));
    connectionString = secrets.Database?.ConnectionString;
  }
  if (!connectionString) {
    console.error("Set DOCRESA_SECRETS_FILE to a private file with Database.ConnectionString before applying migrations.");
    process.exit(2);
  }
  run(dotnet, ["tool", "restore"]);
  run(dotnet, ["ef", "database", "update", "--project", "backend/src/Docresa.Infrastructure/Docresa.Infrastructure.csproj",
    "--startup-project", "backend/src/Docresa.Api/Docresa.Api.csproj", "--configuration", "Release"],
  { ...process.env, DOCRESA_EF_CONNECTION_STRING: connectionString });
} else {
  console.error("Usage: database.mjs up|down|migrate");
  process.exitCode = 2;
}
