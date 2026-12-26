# Production deployment and operations

This runbook is a deployment template. It contains no domain, SMTP credential, TLS certificate, encryption certificate, operator contact or backup destination. Supply and verify those values before opening registration or inviting external testers.

## Prepare host and configuration

1. Install the pinned Docker Engine/Compose versions supported by the host. Reserve persistent, monitored storage for PostgreSQL, private files, temporary work and the Identity Data Protection key ring.
2. Copy `config/docresa.production.example.json` to a protected deployment config file. Set `Site.PublicOrigin` and `DOCRESA_PUBLIC_HOST` to the same HTTPS host. Keep `Accounts.PublicBeta` false and registration disabled until notices and contact details are approved.
3. Create a private secrets file based on `config/docresa.secrets.example.json`. Set the runtime DB connection to `Host=db;Port=5432;Database=<name>;Username=<runtime-role>;Password=<runtime-password>`; do not use the bootstrap administrator for API/Worker. Create separate runtime and migration roles from the bootstrap DB account. Give the runtime role only connect, schema usage, table DML and sequence usage; give the migration role schema ownership needed by EF. Set absolute storage roots `/var/lib/docresa` and `/var/tmp/docresa`, key ring `/var/lib/docresa-keys`, and mounted encryption certificate path `/run/docresa/key-encryption.pfx`. Ensure the mounted PFX is readable by the API service UID 10001. Configure an authenticated TLS SMTP relay before enabling confirmation or recovery. Keep the file and certificates outside Git and readable only by the deployment operator and service.
4. Create a mode-restricted environment file for the Compose variables. Set `DOCRESA_DB_ADMIN_USER`, `DOCRESA_DB_ADMIN_PASSWORD`, `DOCRESA_DB_NAME`, `DOCRESA_CONFIG_FILE`, `DOCRESA_SECRETS_FILE`, `DOCRESA_KEY_CERT`, `DOCRESA_TLS_DIR`, and `DOCRESA_PUBLIC_HOST`. Choose an unused private Docker subnet in `DOCRESA_PRIVATE_SUBNET` and assign the proxy's fixed private address in `DOCRESA_TRUSTED_PROXY_ADDRESS` within that subnet; the API trusts forwarded scheme and client address headers only from that proxy address. The defaults are `172.30.0.0/24` and `172.30.0.254`, outside the low addresses assigned dynamically to other services. The bootstrap DB credentials are used only by the database container health check and operator provisioning. Install `fullchain.pem` and `privkey.pem` in the TLS directory. Protect the environment file and keep it out of shell history.
5. Validate configuration without printing secret contents: `docker compose --env-file <protected-env-file> -f compose.production.yaml config --quiet`. Inspect the rendered service names and mount paths using a redacted review method.

The Worker enables Chromium's sandbox by default. On container hosts where the setuid sandbox cannot run, set `DOCRESA_CHROMIUM_SANDBOX=false` for the Worker only. Keep the Worker non-root, read-only, capability-dropped, resource-limited and on the private network; verify a rendered batch after changing this setting.

## Provision database roles

Open an interactive administrative `psql` session inside the database container:

```sh
docker compose --env-file <protected-env-file> -f compose.production.yaml exec db sh -lc 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB"'
```

Replace the DB and role names below with the exact names selected for this deployment; enter each password at the `\password` prompt, not in a command argument or shell history.

```sql
CREATE ROLE docresa_migrator LOGIN;
CREATE ROLE docresa_runtime LOGIN;
\password docresa_migrator
\password docresa_runtime
GRANT CONNECT ON DATABASE docresa TO docresa_migrator, docresa_runtime;
ALTER SCHEMA public OWNER TO docresa_migrator;
GRANT USAGE ON SCHEMA public TO docresa_runtime;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO docresa_runtime;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO docresa_runtime;
ALTER DEFAULT PRIVILEGES FOR ROLE docresa_migrator IN SCHEMA public
  GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO docresa_runtime;
ALTER DEFAULT PRIVILEGES FOR ROLE docresa_migrator IN SCHEMA public
  GRANT USAGE, SELECT ON SEQUENCES TO docresa_runtime;
```

## Deploy and migrate

Build images before maintenance. Put the proxy in maintenance mode, stop API, Worker and cleanup writes, and confirm no active import/batch lease remains. Create a temporary migration secrets file with the migration role connection string and point `DOCRESA_SECRETS_FILE` at it for the checked-in EF migrations. Run `pnpm db:migrate` with the pinned .NET SDK; do not use the runtime role for DDL. Then start DB, API, Worker, web and proxy, verify `/health/live`, `/health/ready`, same-origin capabilities, Worker heartbeat/generation health, and one synthetic document/dataset/import/batch/download journey. Remove the temporary migration secrets file after use.

Routine rollback is allowed only when the old image supports the current schema. Do not downgrade the database to roll back an image. For incompatible schema changes, restore the complete previous backup set into an isolated environment and rehearse the rollback before production use.

## Alerts and routine checks

- The Worker image installs Playwright-pinned Chromium and its required libraries at build time. The Worker stays non-root with all Linux capabilities dropped; its Chromium sandbox helper is the only setuid binary, and the Worker omits `no-new-privileges` so Chromium can use that sandbox. Keep sandboxing enabled unless the host cannot run it; if needed, set `DOCRESA_CHROMIUM_SANDBOX=false` for the Worker only, preserve the other Worker restrictions, and verify one rendered batch on that host before opening admission.
- Before changing config, install the new file atomically with operator-only permissions and run `docker compose ... config --quiet` using the protected environment file. Restart only the affected API/Worker services; do not rely on startup to run migrations. Confirm readiness, capabilities and generation heartbeat before enabling new work.
- To disable registration, set `Accounts.RegistrationEnabled` false and restart API. Keep public beta disabled until confirmed email, recovery, privacy/acceptable-use details and operational contact are in place.
- Investigate a Worker heartbeat older than 30 seconds. Do not manually reassign a job before its lease expires.
- Escalate a queue age above 10 minutes, lease recovery exhaustion, repeated cleanup/finalization errors, low free storage, or an unready DB.
- For stuck batches/imports, correlate service logs by opaque resource ID and inspect status, lease expiry and count fields with read-only SQL. Use owner-scoped status/items APIs for details. Cancel through the owner flow, then wait for fencing/recovery; never set status, counts or lease tokens directly in SQL.
- Cleanup expires artifact/import metadata and removes files through the Worker. Check cleanup logs/counters and retained storage references before retrying cleanup; never delete files by hand or construct paths from row data. Quota reconciliation derives usage from durable metadata; inspect its reported drift and keep valid referenced files.
- Account deletion disables access immediately and queues purge after the configured retention period. Check purge status/logs; do not delete account rows or pinned revisions manually. Encrypted backups can retain deleted-account data until their backup retention ends.
- On low disk, disable batch/import admission, allow bounded work to finish or cancel it and wait for lease expiry. Check the configured storage and temporary mounts plus backup-system retention. Remove only expired backups through the backup system; do not clear active scratch or published files manually.
- On SMTP failure, disable new account confirmation/recovery actions if delivery is unavailable; do not log or copy token-bearing links. Test relay connectivity with a synthetic account after recovery.
- Before renderer/font upgrades, disable admission, drain active work, verify no active leases, deploy the matching web/API/Worker release and manifests, then re-enable admission.

## Backup target

The target is nightly backups, RPO 24 hours, RTO 4 hours, and 14-day retention. These are operational targets, not service guarantees. Use an off-host backup destination with access controls and encryption configured at the backup system.

For consistency, enable maintenance response at the proxy, stop API/Worker/cleanup writes, wait for bounded work or fence expired leases, and then capture PostgreSQL, private storage, Data Protection keys, image/config manifests and the minimum private config required to decrypt data. Do not include SMTP passwords or TLS private keys unless the backup system specifically requires them; store those through the separate secret-management recovery procedure.

## Restore drill

Restore into a fresh isolated host/volume set, never over production. Record the backup identifier and start/end times. Restore PostgreSQL and private files, mount the matching key ring and required config, apply compatible migrations, verify artifact references/checksums and run quota reconciliation. Authenticate a synthetic account, reopen one document and dataset, create a new batch and download/inspect its ZIP. Capture elapsed time, observed data age, failures and cleanup. If elapsed restore time exceeds four hours, record the RTO target as unmet and update the recovery procedure before claiming readiness.
