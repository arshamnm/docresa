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
| TypeScript | 6.0.3 | Latest stable release compatible with `eslint-config-next` 16.5.3's `<6.1.0` peer range. | Apache-2.0. |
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

Install the pinned Node.js and .NET SDK versions, Docker Engine with Compose v2, and Git. Activate Node 24.24.0 with the version manager used on the host. Run `corepack enable` only if the installed Node distribution supplies Corepack; otherwise install pnpm 10.34.10 using the official pnpm installation instructions. Then use `pnpm install --frozen-lockfile` from the repository root. Backend commands use the pinned SDK selected by `global.json`; PostgreSQL runs from the repository Compose file once A09 is implemented.

Frontend tool and dependency versions are exact in the workspace manifests and `pnpm-lock.yaml`. The initial workspace dependency graph has been audited with pnpm: no known vulnerabilities were reported. Re-run `pnpm audit` whenever the lock changes, including at the final gate. This does not audit NuGet packages.

The backend baseline graph was restored in a temporary net10.0 project using the exact versions below and the JsonSchema.Net source project reference. `dotnet list package --vulnerable --include-transitive --framework net10.0 --no-restore` reported no vulnerable packages. Re-run this against the actual backend solution after A03 and for final acceptance.

### JsonSchema.Net source build

NuGet `JsonSchema.Net` 9.7.3 includes `OSMFEULA.txt`, which describes a maintenance fee for revenue-generating users with annual gross revenue of at least US$10,000. The agreement excludes source-built binaries. The exact source commit referenced by the package is pinned as the `external/json-everything` submodule and its MIT license is retained. Build `src/JsonSchema/JsonSchema.csproj` for `net10.0` with `-p:TargetFrameworks=net10.0`; its same-repository JsonPointer and Json.More dependencies are project references. Do not add a `PackageReference` to JsonSchema.Net. The successful upstream source build is recorded in S0007; the application project reference and clean-checkout verification remain in A03.

## Dependency policy

- Keep runtime/framework major versions fixed through Phase 1. Apply supported security patch releases within those majors and refresh the lockfile.
- NuGet package versions are centrally pinned in `backend/Directory.Packages.props`; the JsonSchema.Net source submodule is pinned by its gitlink commit.
- Prefer the licenses identified by the implementation specification. Review transitive notices and package advisories from the actual generated lockfiles rather than inferring them from direct dependencies.
- Do not commit credentials, private deployment configuration, or generated recipient data.
