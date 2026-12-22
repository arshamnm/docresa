import { writeFile } from "node:fs/promises";

const path = process.env.DOCRESA_SECRETS_FILE;
const connectionString = process.env.DOCRESA_TEST_CONNECTION_STRING;
const root = process.env.RUNNER_TEMP;
if (!path || !connectionString || !root) {
  console.error("CI secrets require DOCRESA_SECRETS_FILE, DOCRESA_TEST_CONNECTION_STRING and RUNNER_TEMP.");
  process.exit(2);
}

const secrets = {
  Database: { ConnectionString: connectionString },
  Storage: {
    RootPath: `${root}/docresa-private`,
    TemporaryRootPath: `${root}/docresa-temporary`,
  },
  Identity: { KeyRingPath: `${root}/docresa-keyring` },
  Smtp: {
    Host: "", Port: 0, Username: "", Password: "", FromAddress: "",
    DevelopmentSinkPath: `${root}/docresa-mail`,
  },
};
await writeFile(path, `${JSON.stringify(secrets, null, 2)}\n`, { mode: 0o600 });
console.log("Created ephemeral CI secrets file with private storage paths.");
