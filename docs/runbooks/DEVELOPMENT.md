# Development prerequisites

Version resolution date: 2026-12-21. Use the exact versions below; do not install an unbounded `latest` release. `global.json`, `.nvmrc`, and `package.json` are the machine-readable pins.

| Tool | Pin | Basis/source | License |
| --- | --- | --- | --- |
| .NET SDK | 10.0.405 | Latest .NET 10 SDK listed in the official v10.0.16 servicing release ([release](https://github.com/dotnet/core/releases/tag/v10.0.16)); .NET 10 remains the selected LTS baseline ([support policy](https://dotnet.microsoft.com/en-us/platform/support/policy)). | MIT for the SDK/runtime components; component notices ship with the SDK. |
| .NET runtime / ASP.NET Core / EF Core | 10.0.16 | Same official .NET 10 servicing release. Keep framework and EF package patches aligned. | MIT for ASP.NET Core and EF Core. |
| Node.js | 24.24.0 LTS (Krypton) | Latest Node 24 LTS release in the [official release index](https://nodejs.org/dist/index.json), dated 2026-12-07. | MIT. |
| pnpm | 10.34.10 | Latest 10.x registry release on resolution date; `packageManager` pins it. | MIT. |
| Next.js | 16.5.3 | Latest stable 16.x registry release on resolution date; package declares Node `>=20.9.0`, compatible with Node 24. | MIT. |
| React / React DOM | 19.3.1 | Latest stable 19.x registry release; within Next.js 16 peer range. | MIT. |
| TypeScript | 5.9.3 | Pinned because the required `openapi-typescript` 7.13.0 generator declares a TypeScript 5 peer; also supported by the pinned Next/ESLint toolchain. | Apache-2.0. |
| ESLint | 10.17.0 | Latest registry release; supported by `typescript-eslint` 8.76.0. | MIT. |
| `@next/eslint-plugin-next` | 16.5.3 | Same patch as Next.js; use directly with flat ESLint config to avoid stale transitive ESLint 9 peer declarations. | MIT. |
| `typescript-eslint` | 8.76.0 | Declares ESLint `^8.57 || ^9 || ^10` and TypeScript `<6.1.0`. | MIT. |
| `@types/node` | 24.19.5 | Latest stable Node 24 type package. | MIT. |
| `@types/react` | 19.3.4 | Latest registry release. | MIT. |
| `@types/react-dom` | 19.3.0 | Latest registry release; peer-compatible with `@types/react` 19.3.4. | MIT. |
| react-moveable | 0.56.0 | Planned editor interaction primitive. | MIT. |
| react-selecto | 1.26.3 | Planned marquee selection primitive. | MIT. |
| PostgreSQL | 17.12 | Latest supported minor for the selected PostgreSQL 17 major in the [official version list](https://www.postgresql.org/versions.json). | PostgreSQL License. |
| AJV | 8.20.0 | Latest registry release. | MIT. |
| json-schema-to-typescript | 16.0.0 | Latest registry release. | MIT. |
| esbuild | 0.28.2 | Latest registry release. | MIT. |
| Immer | 11.2.15 | Latest registry release. | MIT. |
| TanStack Query | 5.108.9 | Latest registry release. | MIT. |
| TanStack Virtual | 3.15.4 | Latest registry release. | MIT. |
| ag-psd | 34.2.8 | Latest registry release. | MIT. |
| node-canvas | 3.2.5 | Latest registry release. | MIT. |
| Npgsql EF Core provider | 10.0.4 | Latest stable NuGet 10.x package; supports EF Core 10. | PostgreSQL License. |
| EF Core | 10.0.16 | Aligned to .NET 10 servicing patch. | MIT. |
| ASP.NET Core Identity, OpenAPI, and integration-test host | 10.0.16 | Aligned to .NET 10 servicing patch. | MIT. |
| CsvHelper | 34.1.0 | Latest stable NuGet release; choose its Apache-2.0 license option. | MS-PL or Apache-2.0. |
| Open XML SDK | 3.5.1 | Latest stable NuGet release. | MIT. |
| Playwright for .NET | 1.66.1 | Latest stable NuGet release. | MIT. |
| Microsoft.NET.Test.Sdk | 18.13.0 | Latest stable NuGet release. | MIT. |
| xUnit / VS runner | 2.9.3 / 4.0.2 | Latest stable releases on resolution date. | Apache-2.0. |
| dotnet-ef tool | 10.0.16 | Aligned to EF Core patch; exact local tool pin in `.config/dotnet-tools.json`. | MIT. |

## Local setup

Install the pinned Node.js and .NET SDK versions, Docker Engine with Compose v2, and Git. Activate Node 24.24.0 with the version manager used on the host. Run `corepack enable` only if the installed Node distribution supplies Corepack; otherwise install pnpm 10.34.10 using the official pnpm installation instructions. Then use `pnpm install --frozen-lockfile` from the repository root. Backend commands use the pinned SDK selected by `global.json`; PostgreSQL 17 is configured in the repository Compose file. Runtime availability depends on writable Docker daemon storage.

The cross-platform root commands use a Node.js process runner instead of shell-specific chaining:

```sh
pnpm install --frozen-lockfile
pnpm lint
pnpm typecheck
pnpm test
pnpm build
pnpm contract:check
pnpm verify
```

`pnpm test` runs the document-schema tests and backend unit tests. Database-backed integration tests require a dedicated PostgreSQL 17 database and the explicit `DOCRESA_TEST_CONNECTION_STRING`; run those with the commands in the PostgreSQL section below. `pnpm verify` runs lint, typecheck, those unit tests, the Release solution/web build, and contract regeneration with a clean-diff assertion. `pnpm contract:generate` is available when intentionally updating the checked-in contract outputs.

The checked-in non-secret defaults are `config/docresa.example.json`. `config/docresa.development.example.json` is the optional local-origin overlay (`http://localhost:3000`); use it via `DOCRESA_ENV_CONFIG_FILE` during development. Optional private non-secret overrides are identified by `DOCRESA_CONFIG_FILE`. Secret paths are identified only by `DOCRESA_SECRETS_FILE`; database, storage, Identity key-ring, and SMTP sections are rejected from the non-secret files. Config file contents are strict JSON with unknown keys rejected. Configuration values are not taken from environment variables. Filesystem, database, and key-ring values are required in Production. SMTP is required there when confirmation or recovery is enabled. The local profile disables recovery and requires no email delivery. To exercise confirmation/recovery locally, enable both flags in the ignored private config and set `Smtp.DevelopmentSinkPath` in the ignored secrets file to an absolute directory outside the repository; Development writes restrictive `.eml` files there and never connects to SMTP. Production ignores that sink and requires complete SMTP credentials.

`GET /api/v1/capabilities` is no-store and exposes only the config version, account flags, user-input limits, and capability arrays. Formats, import types, presets, and fonts are returned as empty arrays until actual render/import support and licensed font metadata exist. This prevents the starter UI from claiming features that have not passed their owning implementation gates.

Frontend tool and dependency versions are exact in the workspace manifests and `pnpm-lock.yaml`. The workspace dependency graph has been audited with pnpm: no known vulnerabilities were reported. Re-run `pnpm audit` whenever the lock changes, including at the final gate. This does not audit NuGet packages.

The backend baseline graph was restored in a temporary net10.0 project using the exact versions below and the JsonSchema.Net source project reference. `dotnet list package --vulnerable --include-transitive --framework net10.0 --no-restore` reported no vulnerable packages. Re-run this against the actual backend solution after A03 and for final acceptance.

### JsonSchema.Net source build

NuGet `JsonSchema.Net` 9.7.3 includes `OSMFEULA.txt`, which describes a maintenance fee for revenue-generating users with annual gross revenue of at least US$10,000. The agreement excludes source-built binaries. The exact source commit referenced by the package is pinned as the `external/json-everything` submodule and its MIT license is retained. Build `src/JsonSchema/JsonSchema.csproj` for `net10.0` with `-p:TargetFrameworks=net10.0`; its same-repository JsonPointer and Json.More dependencies are project references. Do not add a `PackageReference` to JsonSchema.Net. The successful upstream source build is recorded in S0007; the application project reference and clean-checkout verification remain in A03.

## Dependency policy

- Keep runtime/framework major versions fixed through Phase 1. Apply supported security patch releases within those majors and refresh the lockfile.
- NuGet package versions are centrally pinned in `backend/Directory.Packages.props`; the JsonSchema.Net source submodule is pinned by its gitlink commit.
- Prefer the licenses identified by the implementation specification. Review transitive notices and package advisories from the actual generated lockfiles rather than inferring them from direct dependencies.
- Do not commit credentials, private deployment configuration, or generated recipient data.

### PostgreSQL foundation and worker heartbeat

The API and Worker load `Database.ConnectionString` from `DOCRESA_SECRETS_FILE`. The Worker requires a database connection and writes one upserted `WorkerHeartbeat` row per process; no service applies migrations on startup. Apply migrations explicitly with the pinned EF tool:

```sh
dotnet tool restore
dotnet ef database update --project backend/src/Docresa.Infrastructure --startup-project backend/src/Docresa.Api --configuration Release
```

For isolated PostgreSQL 17 integration checks, set `DOCRESA_TEST_CONNECTION_STRING` to a dedicated test database and run `dotnet test backend/tests/Docresa.IntegrationTests --configuration Release`. The heartbeat test creates and drops a unique schema in that database, applies the real migration there, starts the real hosted heartbeat service, and checks the stored row. The integration test fails clearly when the variable is missing; it does not silently skip the database check. Do not point the integration test at a database containing user data.

The secret file must provide both `Storage.RootPath` and `Storage.TemporaryRootPath`. Both must be absolute and the temporary root must be outside the private storage tree. The API and Worker create private areas for staging, normalized assets, batch scratch and published artifacts, plus a separate temporary area. The readiness check writes and reads a small probe under the temporary root and checks the configured free-space reserve. Keep these roots off any static/public web path, persist them for API/Worker only, and grant access only to the service identities that need them.

### Document schema v1

The source of truth is `packages/document-schema/v1/document.schema.json` (draft 2020-12). Regenerate the TypeScript discriminated union with `pnpm --filter @docresa/document-schema run generate`, then run its `typecheck` and `test` scripts. AJV applies the schema and semantic checks; the backend adapter uses the pinned source-built JsonSchema.Net validator plus the same semantic checks. Both consume `packages/document-schema/fixtures/valid` and `fixtures/invalid`, including Farsi and English examples. Production callers supply their supported font IDs and ready asset IDs; the adapters do not claim unimplemented fonts or assets.

### HTTP API and generated client

Build the API in Release, then run `pnpm contract:generate`. The command regenerates document-schema TypeScript, starts the API privately in Development using checked-in non-secret defaults, exports a normalized OpenAPI 3.1 snapshot to `docs/contracts/openapi.v1.json`, and regenerates `apps/web/src/api/generated.ts`. The TypeScript `api` wrapper in `apps/web/src/api/client.ts` uses `openapi-fetch`, same-origin credentials and `no-store`. Production does not map the OpenAPI route. Re-run `pnpm --filter @docresa/web run typecheck` after generation.

### Local service startup and one-origin API proxy

The database is the only Compose service for local development. Start it with `pnpm infra:up` after copying `.env.example` to `.env` and setting a local database password. The PostgreSQL port is bound to loopback. Copy `config/docresa.secrets.example.json` to the ignored `config/secrets.local.json`, replace the password and both separate absolute storage roots, then set `DOCRESA_SECRETS_FILE` to that path in the shell used for the API, Worker, and migration command. For browser mutations, create the ignored `config/docresa.local.json` with `{"Site":{"PublicOrigin":"http://localhost:3000"}}` and set `DOCRESA_CONFIG_FILE` to it; the browser Origin must exactly match this configured origin. Keep `Accounts.PublicBeta` false for private development. A public-beta Production deployment must enable registration, confirmed email and recovery, provide working SMTP settings, and mount the protected Identity key ring plus its encryption certificate through the secrets file.

Apply the schema explicitly with `pnpm db:migrate`; this command reads the connection string from the private secrets file for EF tooling and never prints it. Then `pnpm dev` starts the API on `127.0.0.1:5080`, the Worker, and Next.js on `127.0.0.1:3000`. Next rewrites browser `/api/*` and `/auth/*` requests to the API, so browser API calls stay on one origin. Production must route both prefixes to the API on the same public origin.

Open `http://localhost:3000/dev/api-check` in Development to see a real request to `/api/v1/capabilities` and its HTTP/config-version result. The route returns not-found outside Development. The check does not substitute sample data or prove database readiness. `/health/live` reports process liveness; `/health/ready` returns only a generic healthy/unhealthy status and remains unhealthy until the database is available and migrated.

Stop local processes with Ctrl+C. Stop PostgreSQL with `pnpm infra:down`; its named data volume remains for the next local start.
