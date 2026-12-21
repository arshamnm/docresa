# Docresa — Phase 1 implementation specification

**Date:** 2026-12-21  
**Status:** Implementation-ready specification; feasibility gates still require execution.  
**Audience:** Luna and subsequent implementation agents.  
**Scope:** Phase 1 of [Docresa_Development_Plan.md](Docresa_Development_Plan.md), revision 2.0.  
**Frontend handoff:** [Docresa_Phase_1_Frontend_Brief.md](Docresa_Phase_1_Frontend_Brief.md).

**Approved visual design:** The user locked direction A (مسیر الف) in [S0005](../tracking/sessions/S0005.md). Use the [selected gallery](../ui_design/selected.html), [editor](../ui_design/editor.html) and [design handoff](../ui_design/README.md) for frontend appearance. The brief and this specification continue to define required behavior and scope. Design approval alone does not authorize a milestone; current authorization is recorded in [S0006](../tracking/sessions/S0006.md).

**Development tracking:** [Current progress](../PROGRESS.md), [tracking workflow](../tracking/README.md), and [initiation/continuation prompts](../prompts/INITIATE.md). Application work is limited to the currently authorized milestone recorded by the tracker; milestone 1A is active under [S0006](../tracking/sessions/S0006.md).

## 0. How to use this document

Read the source development plan, this specification, `docs/PROGRESS.md`, and `docs/DECISIONS.md` before implementation. At authoring time the repository contains the development plan and no application implementation. Do not assume scaffolding, migrations, fixtures, dependencies, benchmarks, or tests already exist.

This document resolves Phase 1 implementation choices. The user's requirements take precedence: the product UI is Farsi; documents and editor content support Farsi and English; operations use configuration files without an administration panel; CI is manually triggered; visual design comes from separately generated HTML mockups. These override conflicting recommendations in the source plan. Other scope boundaries and its milestone approval gates remain in force.

Implement one approved milestone at a time. Each task below is required unless explicitly marked conditional or deferred. A milestone is complete only when its executable checks pass, its manual checks have recorded evidence, and its limitations are documented. Do not automatically start the next milestone: the source plan requires approval at that boundary. Planning this phase does not authorize bypassing those gates.

Use these classifications:

- **Fixed:** implement as written; record any necessary deviation before changing the contract.
- **Evidence gate:** a selected baseline must pass the specified experiment. Failure blocks dependent work; it is not permission to remove the requirement or silently choose a different stack.
- **Configuration:** the initial value is fixed for implementation, but operators can change it in validated configuration files.
- **Deferred:** do not scaffold it.

No architecture or timing claims here are benchmark results. No dependency patch version is claimed tested. Pin exact compatible releases in milestone 1A; record the resolution date, licenses, and lockfiles. Only the renderer/interaction feasibility gate may change their selected baselines without a separate product scope decision.

## 1. Product contract and explicit exclusions

### 1.1 Required complete journey

1. Visit `/`, whose only required product action is `شروع طراحی`.
2. That action opens `/workspace` for an authenticated user, otherwise `/login?returnTo=%2Fworkspace`; registration returns to the same destination.
3. Create a blank design or inspect an imported design and accept its compatibility report.
4. Edit, define variables, save, leave, and reopen without losing document state.
5. Create or reuse an independent dataset through direct entry, spreadsheet paste, CSV, or XLSX.
6. Map dataset columns to stable variable IDs; validate every selected row; preview several personalized rows.
7. Explicitly submit a batch for PDF, PNG, or JPEG. Each selected row produces one single-page file.
8. Observe durable progress, cancel when necessary, and download the private ZIP when available.
9. Reuse the design with another dataset, or explicitly create a new batch from previous batch settings.

### 1.2 Do not implement

Payments, credits, subscriptions, pricing screens, wallets, recipient/public document URLs, email/SMS/WhatsApp document delivery, marketplace, RSVP, organizations, collaboration, public template galleries, multi-page designs, conditional layout, expressions, PSD export, arbitrary HTML elements, user font uploads, full mobile editing, an administration UI, or APIs for changing operational configuration.

Transactional account email is allowed for account confirmation/recovery. It is separate from document distribution. End-user account controls and dataset/document editing are product operations, not administration.

### 1.3 Language contract

- All navigation, buttons, dialogs, validation explanations, progress states, account emails, empty states, and product notices are Farsi. Set the application root to `lang="fa"`, `dir="rtl"`.
- Use message keys and `apps/web/src/messages/fa.json`; do not build an English UI switcher in Phase 1. Backend errors carry stable English machine codes plus Farsi human messages. Logs and internal documentation may be English.
- User document text, document titles, layer names, variable labels, dataset headers, and cell values accept Farsi and English without transliteration.
- Email, password, URLs, UUIDs, code samples, and file extensions use appropriate isolated direction. Never mirror the document coordinate system because the application is RTL.
- Display dates using `fa-IR-u-ca-persian` and `Asia/Tehran`; store and transmit UTC ISO-8601 timestamps with `Z`. No Jalali date strings in persistence or API contracts.
- Display Farsi digits for UI counts where suitable. Numeric property inputs accept Latin, Persian, and Arabic-Indic digits and normalize only those numeric inputs before parsing. Do not rewrite digits or characters in document text or dataset values.
- Preserve ZWNJ, joining behavior, diacritics, and original Unicode data. Do not globally replace Arabic yeh/kaf with Persian characters. Header comparison normalization is narrowly defined in section 10.

## 2. Fixed architecture and repository boundaries

### 2.1 Runtime choices

- Backend: .NET 10 LTS, ASP.NET Core controllers, ASP.NET Core Identity, EF Core 10 and compatible Npgsql provider. Use the latest serviced compatible patch at initialization, locked afterward. .NET 10 is the chosen LTS baseline; confirm patch servicing against the [official support policy](https://dotnet.microsoft.com/en-us/platform/support/policy).
- Frontend: Next.js 16 App Router, compatible React 19, strict TypeScript, pnpm 10, Node.js 24 LTS. These are chosen baselines rather than instructions to install unbounded `latest`. Confirm support and advisories at initialization using [Next.js support](https://nextjs.org/support-policy) and [Node release information](https://nodejs.org/en/about/previous-releases).
- Database: PostgreSQL 17, UTF-8, UTC sessions. Use the same major in local development, integration tests, CI, and deployment.
- Rendering: one shared TypeScript DOM/SVG renderer, hosted directly in the editor and in a local trusted harness driven by Playwright for .NET/Chromium. This selection is conditional on 1B evidence.
- Editor interaction: `react-moveable` for manipulation and `react-selecto` for marquee selection. They manipulate an adapter around our schema, never become the persisted document format. Validate group transforms, zoom, RTL isolation, and React compatibility at 1B. Upstream [Moveable](https://github.com/daybrush/moveable) and [Selecto](https://github.com/daybrush/selecto) provide the candidate interaction primitives.
- Jobs: durable PostgreSQL tables consumed by one separate .NET Worker. Start with one active batch globally and one item at a time; configurable bounded increases require benchmarks.
- Files: a private persistent filesystem shared by API and worker; a narrow `IPrivateFileStore`. Do not add S3, Redis, a message broker, Hangfire, or Kubernetes.
- Deployment target: a single Linux host using Docker Compose, a TLS reverse proxy, and persistent volumes. Local web/API/worker processes may also run directly on Windows or Linux against Compose PostgreSQL.

If a chosen major is no longer serviced when implementation begins, document the reason and choose its supported successor before creating lockfiles. Do not silently upgrade majors midway through a milestone.

### 2.2 Repository layout

```text
apps/web/src/
  app/                         # route composition; no business rules in route files
  features/{auth,workspace,editor,datasets,generation,batches,imports}/
  components/                  # genuinely shared controls only
  lib/{api,localization}/
  messages/fa.json
backend/
  Docresa.sln
  Directory.Packages.props
  src/Docresa.Api/              # controllers, auth endpoints, HTTP validation
  src/Docresa.Core/             # entities, application services, contracts
  src/Docresa.Infrastructure/   # EF, filesystem, imports, browser orchestration
  src/Docresa.Worker/           # hosting, lease loops, cleanup scheduling
  tests/{Docresa.UnitTests,Docresa.IntegrationTests,Docresa.RenderingTests}/
packages/
  document-schema/             # JSON Schema v1, generated TS types, fixtures
  renderer/                    # shared renderer, browser harness, export bundle
  design-importer/             # isolated raster/PSD Node CLI; no HTTP server
  api-client/                  # generated OpenAPI types + typed fetch wrapper
tests/e2e/
config/{docresa.example.json,fonts.json,document-presets.json}
infra/{compose.yaml,proxy/,docker/}
scripts/                       # cross-platform Node orchestration commands
docs/{PROGRESS.md,DECISIONS.md,runbooks/,rendering/,imports/}
docs/plans/                    # this specification and frontend brief
.github/workflows/verify.yml  # workflow_dispatch only
```

Project references: Core has no dependency on other backend projects; Infrastructure references Core; API and Worker reference Core and Infrastructure. Do not introduce CQRS buses, a generic repository, generic plugin systems, or microservices. EF Core is the unit of work. Use ordinary feature application services with explicit transactions.

Dependencies must have an actual use: AJV for browser schema validation; schema-to-TypeScript generation; esbuild for the standalone renderer; Immer patches for editor undo; TanStack Query for remote server state; TanStack Virtual for dataset row virtualization; CsvHelper for CSV; Open XML SDK for bounded XLSX reading/writing; JsonSchema.Net for backend JSON Schema validation; Playwright for .NET; ag-psd plus node-canvas in the isolated PSD CLI. Use the Open XML SDK directly to avoid accidental formula evaluation and workbook-wide object expansion. Do not add ClosedXML or a second spreadsheet parser unless a documented fixture proves a necessary gap. CsvHelper is available under an Apache-2.0 option; document the selected license using its [official project](https://joshclose.github.io/CsvHelper/index.html).

### 2.3 One origin and request paths

- Browser requests only its own origin. Proxy `/api/*` to ASP.NET and other routes to Next.js. Next development rewrites provide the same contract on `http://localhost:3000`.
- ASP.NET owns authentication, domain APIs, downloads, and authorization. Next route guards improve navigation but never establish authorization.
- Do not implement a second domain API or sessions in Next Server Actions. Protected product queries use the generated client after the session bootstrap; no shared/CDN caching of account data.
- API binds privately in deployment; PostgreSQL, worker control endpoints, and storage are not public. Trust forwarded headers only from the configured proxy.
- API responses containing user data, files, CSRF tokens, or auth state use `Cache-Control: no-store`. Never log request bodies by default.

## 3. Configuration and resource limits

### 3.1 Configuration sources

All operational behavior is file-configured. Checked-in examples have safe non-secret defaults; production mounts a complete private `docresa.json` and separate secrets file outside the repository. Local ignored equivalents are allowed. Environment variables may identify those file paths and deployment plumbing, but no settings UI or editable configuration database is introduced.

Load, bind, and validate options at startup. Precedence: checked-in defaults → environment-specific non-secret file → mounted private configuration/secrets file. Use `ValidateOnStart`; reject unknown keys in application configuration. No hot reload in Phase 1: apply changes by validating and restarting API/worker. Both processes log the same non-secret configuration version and renderer release identifier. Do not print config values containing credentials.

Frontend gets a whitelist-only `GET /api/v1/capabilities` response containing enabled formats, accepted import types, numeric limits needed for validation, recovery/registration availability, preset catalog, font catalog metadata, and config version. No storage paths, connection strings, SMTP details, or worker internals. Every limit remains enforced server-side.

### 3.2 Initial settings

Implement these exact initial defaults; use named typed options and document units. MiB means 1,048,576 bytes.

```json
{
  "ConfigVersion": "phase1-v1",
  "Site": { "PublicOrigin": "https://docresa.example", "DisplayTimeZone": "Asia/Tehran" },
  "Accounts": { "RegistrationEnabled": true, "RequireConfirmedEmail": false, "RecoveryEnabled": false },
  "Processing": { "BatchAdmissionEnabled": true, "DesignImportAdmissionEnabled": true },
  "Limits": {
    "DesignUploadMiB": 50, "ImageUploadMiB": 25, "SvgUploadMiB": 2,
    "DatasetUploadMiB": 10, "DocumentJsonMiB": 2, "DatasetJsonMiB": 8,
    "MaxElements": 100, "MaxGroupDepth": 5, "MaxVariables": 100,
    "MaxRows": 500, "MaxColumns": 100, "MaxCellCharacters": 4000,
    "MaxTextCharacters": 10000, "MaxImageMegapixels": 25,
    "MaxOutputMegapixels": 25, "MaxArchiveEntries": 1000,
    "MaxExpandedArchiveMiB": 200, "MaxExpansionRatio": 100,
    "MaxDecodedImportMiB": 256, "MaxActiveBatchesPerUser": 1,
    "MaxActiveImportsPerUser": 1, "MaxQueuedBatchesGlobal": 100,
    "MaxStoredBytesPerUserMiB": 2048, "MaxArtifactMiB": 512,
    "MaxBatchScratchMiB": 1024, "MinFreeStorageMiB": 2048,
    "MaxDocumentsPerUser": 100, "MaxDatasetsPerUser": 100,
    "MaxImportsPerUserPerHour": 10, "MaxBatchesPerUserPerHour": 20
  },
  "Worker": {
    "MaxConcurrentBatches": 1, "MaxConcurrentItems": 1,
    "PollSeconds": 2, "HeartbeatSeconds": 10, "LeaseSeconds": 60,
    "MaxLeaseAcquisitions": 3, "MaxItemAttempts": 3,
    "RenderTimeoutSeconds": 30, "ImportTimeoutSeconds": 60,
    "CleanupIntervalMinutes": 15
  },
  "Retention": {
    "ArtifactsHours": 24, "BatchMetadataDays": 30,
    "ImportSessionHours": 24, "UnreferencedAssetGraceHours": 24,
    "UnpinnedRevisionDays": 7, "KeepRecentUnpinnedRevisions": 20,
    "AccountPurgeHours": 24
  },
  "Output": { "DefaultDpi": 150, "AllowedDpi": [72, 96, 150, 300], "JpegQuality": 90, "JpegBackground": "#ffffff" }
}
```

Filesystem root, database connections, Identity key-ring directory, SMTP credentials, and proxy settings are required deployment configuration omitted from this public example. Public/external testing requires confirmed email and recovery enabled with functioning SMTP; private testing may explicitly disable them. Production startup must reject a public-beta profile without these capabilities.

Additional fixed validation: page dimensions 10–2,000 mm per side after conversion; all coordinates finite; names/titles 1–200 characters; SVG path/point data at most 100,000 characters per asset; dataset/header labels at most 200 characters; archive nesting rejected. Enforce actual decoded byte counts and peak-memory isolation as well as compressed limits. Use checked arithmetic for dimension multiplication.

Per-user quota includes live assets, uploaded staging files, document/dataset JSON bytes, published artifacts, and output reservations. In a transaction lock the user quota row and reserve 512 MiB before accepting a batch; release the unused reservation after publication. Reserve upload bytes before persisting an upload; imported normalized assets consume the same reservation, expanded as necessary under the lock. Refuse a job if there is insufficient user quota or free scratch space. A batch crossing artifact/scratch limits fails with an explicit resource error and no published ZIP. Do not delete the user's older artifacts automatically to make room.

The defaults are abuse/resource guardrails, not commercial plans. They may be lowered after 1B measurements. Raising them requires rerunning the relevant maximum-size benchmark.

## 4. Persistence, ownership, and invariants

### 4.1 Common rules

- UUIDs generated by the application; PostgreSQL `timestamptz` timestamps from UTC. JSON serialized in camelCase. Foreign keys are real constraints.
- Every user-owned root row has `owner_id`. Owned dependents also have `owner_id`; use composite foreign keys `(owner_id, parent_id)` against unique parent keys to prevent cross-owner references.
- Repository/application service entrypoints require the current user ID. No unscoped `Find(id)` in an HTTP path. Worker loads by both batch owner and referenced IDs.
- No file paths or user-provided storage keys in JSON documents, API DTOs, or route parameters. Only asset IDs.
- Use explicit `bigint version` on mutable aggregate roots, incremented transactionally. Do not depend on PostgreSQL `xmin` for the public concurrency contract.
- JSONB holds bounded immutable snapshots. Validate JSON Schema and semantic invariants before every new revision.

### 4.2 Required tables

1. **Identity tables / User:** UUID Identity user, unique normalized email, display name, account state (`active`, `deletion_pending`), created/deletion timestamps. No roles/admin accounts required.
2. **UserStorageUsage:** owner PK, used bytes, reserved bytes, version. Both counts non-negative. Reconciliation cleanup repairs drift; request paths still enforce reservations under row locks.
3. **Document:** ID, owner, title, `current_revision_id`, version, created/updated/deleted timestamps. A soft-deleted document is excluded from normal access and cannot create new batches.
4. **DocumentRevision:** ID, owner, document ID, revision number, schema version, JSONB design, serialized byte count, content checksum, created timestamp, nullable `client_save_id`. Unique `(document_id, revision_number)` and `(document_id, client_save_id)` when present. Check the current revision belongs to that document.
5. **Asset:** ID, owner, generated storage key, validated media type, byte size, checksum, dimensions, lifecycle state (`staging`, `ready`, `deletion_pending`), created timestamp. Files are immutable. No cross-user deduplication.
6. **DocumentRevisionAsset:** revision/asset IDs and owner; one row for each distinct referenced asset, including background and bounded SVG assets. These rows make ownership and cleanup enforceable outside JSON.
7. **Dataset:** ID, owner, name, optional source document ID, current revision ID, version, timestamps/deleted timestamp. Source document deletion sets the optional relation to null; it does not delete the dataset.
8. **DatasetRevision:** ID, owner, dataset ID, revision number, normalized columns/rows JSONB, counts, serialized byte count, checksum, created timestamp, client save ID. Same uniqueness/current-revision rules as documents.
9. **DesignImport:** ID, owner, source asset ID, detected format, state (`queued`, `running`, `needs_review`, `failed`, `committed`, `canceled`), normalized draft JSON, report JSON, resulting document ID, error code, version, lease fields, timestamps/expiry. Parsing never overwrites an existing document.
10. **DatasetImport:** ID, owner, staged source asset ID, file metadata, bounded worksheet descriptors, selected parse result, report JSON, state (`inspected`, `parsed`, `committed`, `canceled`, `failed`), expiry, resulting dataset/revision IDs. It is a short-lived import session, not a reusable dataset.
11. **Batch:** ID, owner, immutable document/dataset revision IDs, selected original row indices, mapping JSON, resolved output options, font/renderer release IDs, status, `requested_count`, counters, timestamps, cancel timestamp, terminal error code, lease fields, artifact ID, retention deadline. Counts are non-negative and their sum reconciles with items.
12. **BatchSubmission:** owner, idempotency UUID, batch ID, canonical payload fingerprint, created timestamp; unique `(owner_id, idempotency_key)`. Keep for batch metadata retention. This separates deduplication from a mutable HTTP attempt.
13. **BatchItem:** ID, owner, batch ID, original row index, safe unique filename, status (`pending`, `running`, `succeeded`, `failed`, `canceled`), attempt count, sanitized error code, relative temporary output key, byte size/checksum, timestamps. Unique `(batch_id, row_index)` and `(batch_id, output_name)`.
14. **Artifact:** ID, owner, batch ID, private key, media type `application/zip`, size, checksum, created/expiry/deleted timestamps. One published artifact per batch.
15. **WorkerHeartbeat:** worker ID, release/config versions, last heartbeat, safe health code. No user contents.

Lease fields are `lease_token` (random UUID changed on every claim), `lease_owner`, `lease_expires_at`, and acquisition count. Index queued/running state and expiry for both job types; index owner+updated time for product lists. A partial unique index on batch owner for `status IN ('queued','running')` enforces one active batch even during races. All foreign keys default to restrict; implement explicit purge order rather than broad cascading deletion.

Root/current-revision cycles require explicit constraints: pre-generate root/revision IDs, insert both in one transaction, and use a composite current-revision FK to `(owner_id, document_id, revision_id)` (dataset equivalent), `DEFERRABLE INITIALLY DEFERRED`. Current revision is non-null at commit and cannot point to another root's revision. Implement the deferred FK explicitly in the EF migration; do not disable constraints or leave a persisted root without a revision. Deleting a root/revision pair uses the same deferred-constraint transaction after removing external pins/references.

Do not create future-phase entities. Do not expose EF entities directly through the API.

### 4.3 Revision and deletion rules

- New saves append revisions; referenced revision content is never edited. Metadata rename updates the aggregate, not old revisions.
- Keep the current revision, the most recent 20 unpinned revisions, all revisions newer than 7 days, and any revision pinned by a retained batch. Both conditions for age/count must permit deletion before deleting an unpinned revision.
- Batch metadata remains 30 days; its revision pins last that long even though ZIP expiry is 24 hours. A rerun within metadata retention can reproduce the same snapshot, subject to the recorded renderer still being installed.
- Document/dataset deletion is soft and immediate for workspace visibility. Active jobs retain access to their pinned revisions/assets. Historical batch views retain safe snapshot titles in batch metadata and continue to work. New batches from a deleted design/dataset are forbidden; rerun requires first restoring/duplicating into an active resource through an explicit user action. Phase 1 offers duplicate-from-retained-snapshot, not a general trash UI.
- Unreferenced assets have a 24-hour grace period. An asset referenced by any retained revision or non-expired import cannot be removed; return `409 asset_in_use`. A direct delete cannot invalidate a batch.
- Purge expired artifacts independently of batch metadata. Expired artifact download returns `410 artifact_expired`; the batch's historical processing status remains unchanged.
- Account deletion verifies the password, invalidates sessions immediately, disables new operations, requests cancellation, and schedules purge within 24 hours after leases are fenced. Remove artifacts, staged sources, normalized assets, revisions, roots, quota rows, and Identity data in dependency order. Document backup retention separately; do not claim immediate deletion from backups.
- Filesystem and DB are not a distributed transaction: write files to generated temporary keys, flush and atomically rename, then commit ready metadata. Crash orphans are cleaned only after a grace period and after checking references. Failed filesystem deletion is retried and tracked.

## 5. Document schema v1 and layout semantics

### 5.1 Canonical schema

Author `packages/document-schema/v1/document.schema.json` using JSON Schema draft 2020-12, `additionalProperties: false`, explicit discriminated element types, numeric/string bounds, and fixture files. Generate TypeScript types from this schema. Backend typed models and semantic validation must run the same valid/invalid fixture corpus; do not maintain divergent undocumented schemas. Unknown schema versions fail with `unsupported_schema_version`; never reinterpret them as v1.

Document object:

```ts
type DocumentV1 = {
  schemaVersion: 1;
  page: { width: number; height: number; unit: 'mm' | 'px'; background: Background };
  elements: Element[]; // nested tree; each array is back-to-front paint order
  variables: Variable[];
  guides: { axis: 'x' | 'y'; position: number }[];
};
type Background =
  | { kind: 'transparent' }
  | { kind: 'color'; color: string }
  | { kind: 'image'; assetId: string; fit: 'contain' | 'cover' };
type Variable = {
  id: string; key: string; label: string; required: boolean; defaultValue: string | null;
};
type BaseElement = {
  id: string; name: string; visible: boolean; locked: boolean; opacity: number;
  width: number; height: number;
  transform: [number, number, number, number, number, number];
};
type TextSegment = { kind: 'literal'; text: string } | { kind: 'variable'; variableId: string };
```

`Element` is a discriminated union of:

- `text`: base + `segments`, `fontId`, `fontSize`, `fontWeight` (`400` or `700`), `color`, `alignment` (`start`,`center`,`end`), `direction` (`rtl`,`ltr`,`auto`), `lineHeight`, `wrap` (`word`,`none`), `overflow` (`clip`,`error`). Font size is in canonical document pixels; lineHeight is a unitless multiplier. Uniform styling per text element; no rich HTML or per-character styles.
- `image`: base + `assetId`, `fit` (`contain`,`cover`,`stretch`). No nondestructive crop/mask tool in Phase 1.
- `rectangle`: base + fill, stroke color or null, strokeWidth, cornerRadius.
- `ellipse`: base + fill, stroke color or null, strokeWidth.
- `line`: base + stroke color and strokeWidth; local endpoints `(0,0)` and `(width,height)`. Permit one zero dimension, but not both.
- `group`: base + `children: Element[]`. No fill or clipping; group bounds describe manipulation bounds. Children inherit opacity/visibility/locking.
- `svg`: base + sanitized SVG `assetId`, `fit` (`contain`,`stretch`). It remains a bounded asset, not an editable path document.

Store colors only as normalized `#rrggbb`/`#rrggbbaa` or explicit null for no fill/stroke. Do not accept CSS expressions, URLs, custom properties, gradients from arbitrary strings, or arbitrary style dictionaries. Validate opacity in `[0,1]`, supported font IDs/weights, unique IDs across the tree, no missing variable references, non-negative dimensions subject to the line exception, finite non-singular matrices, maximum nesting, and authorized ready assets.

### 5.2 Coordinates and transforms

- Element coordinates, dimensions, guide positions, font sizes, and stroke sizes use CSS pixels at 96 px/inch. The page's declared unit applies only to its width/height; derive canonical pixel dimensions once. `mm × 96 / 25.4 = px`; `px × 25.4 / 96 = mm`.
- Origin is the document's top-left; positive X goes right and positive Y goes down regardless of interface language. Matrices follow SVG/DOMMatrix `[a,b,c,d,e,f]`; local point maps to `(a*x+c*y+e, b*x+d*y+f)`.
- Nested groups provide parent relationships; do not store a redundant parentId or zIndex. World matrix is parent-world multiplied by local. Paint order is array order; layer presentation may reverse it but serialization must not.
- Canonical affine matrices avoid lossy decomposition when ungrouping rotated/non-uniformly scaled groups. Store the matrix as authority; position/rotation property values are derived. Do not also persist independent conflicting x/y/rotation fields.
- Group only selected siblings. Ungroup maps children by `groupMatrix × childMatrix`; hidden state and effective opacity are preserved. If group opacity cannot be distributed without changing overlap compositing, refuse ungroup until the user resets group opacity to 1, explaining why. Do not silently alter appearance.
- A new group is inserted at the highest selected sibling's original paint-order position; selected children keep their original relative order and world matrices. Nonselected siblings keep their mutual order. Grouping nonadjacent siblings can change their overlap with intervening layers, as implied by the new group order; undo restores the original tree exactly. Ungroup inserts children at the group's position. Never sort selected children by UUID, selection-click order or screen position.
- Numeric position means matrix translation in the parent's coordinate space; numeric rotation applies a rotation delta about the element/group center. For skewed matrices, preserve the affine component and apply rotation as a matrix operation; do not zero skew. Width/height edits resize local geometry. Group resize scales children through its matrix; ordinary text-box resize changes wrapping, not font size. Provide a separate explicit scale action if proportional text scaling is needed.
- Keep full finite numeric precision in state; round only displayed property values. Do not round at every drag tick. Reject zero/near-singular transforms with a documented epsilon (`1e-8` determinant).
- Page bounds clip final output. Elements may extend beyond the page and remain editable; no automatic resizing/repositioning to fit.

Presets are document data, not UI design instructions: A4 portrait/landscape, A5 portrait/landscape, and a custom-size option. Preset definitions live in `config/document-presets.json` and are read-only product capabilities.

### 5.3 Text and variables

- Store structured segments; never parse `{{...}}` in arbitrary strings. Literal braces remain literal. Variable chips/labels in the editor are views of stable variable IDs.
- Keys must match `[A-Za-z][A-Za-z0-9_]{0,63}` and be unique case-insensitively within a document. Labels may be Farsi. Auto-suggest `field_1`, `field_2`, etc.; editable key and display label remain distinct.
- Key/label renames preserve ID. Deleting an in-use variable requires explicit confirmation to replace its tokens with its default (or empty literal); do not leave dangling IDs. This whole operation is one undo step. Unused definitions are allowed.
- Mapping values are `{ variableId: columnId }`; every referenced variable has exactly one column mapping or an explicitly selected default-only binding. Unknown/duplicate variable/column IDs block validation.
- Resolve each value: mapped usable cell → variable default → empty string. For required variables, zero-length or whitespace-only cells are missing and use a non-whitespace default if available; otherwise they are errors. For optional variables, only zero-length cells trigger a default, and nonempty whitespace is preserved. Do not trim the actual chosen value. Optional unmapped variables resolve to their default/empty string. Required unmapped variables are allowed only when a non-whitespace default exists and default-only was explicitly chosen.
- Substitute once by joining resolved literal/value strings. Never recurse into values, interpret braces, evaluate expressions, or insert user values as HTML. Preserve their logical order and original Farsi/English characters; rely on the shared text-layout engine and explicit base direction. Do not insert hidden bidi controls into saved user data.
- `auto` uses the first-strong-direction behavior of `dir=auto`; use Farsi/RTL if the resolved text has no strong character. Explicit `rtl`/`ltr` overrides it. Wrapping, punctuation and joining use browser shaping of the complete resolved text, not character-by-character SVG placement.
- Use text nodes / `textContent`. Handle newlines with `white-space: pre-wrap`; word wrapping includes `overflow-wrap: anywhere` to bound long identifiers. `wrap=none` preserves lines without wrapping. There is no auto-shrink or ellipsis. Measure overflow after fonts load; `error` fails that row, `clip` emits a warning and clips.
- Bundled document fonts start with Vazirmatn regular/bold and Noto Sans regular/bold, including license files and exact checksums. These are document rendering resources, not a mandated UI typeface. Validate scripts/glyph coverage during 1B. Missing imported font maps to a configured font only with an import warning. No OS-dependent fallback or synthetic bold in final output; unsupported glyphs are a documented validation error when coverage checks detect them.

The [Vazirmatn project](https://github.com/googlefonts/vazirmatn) supplies the Persian font baseline. Keep font IDs and immutable font manifests versioned; old retained batches refer to their original font manifest.

## 6. Shared renderer and feasibility gate

### 6.1 Baseline implementation

`packages/renderer` exposes a single renderer accepting a validated document, resolved variable values, a font manifest, and an asset resolver. It creates an inline SVG document tree. Use SVG primitives/images/groups and trusted `foreignObject` text blocks with minimal internally generated XHTML/CSS for Arabic shaping, bidi, wrapping, and overflow measurement. User-imported SVG must never contain `foreignObject`; internally generated text blocks are trusted code populated with text nodes.

Render SVG inline in a DOM, not as an `<img>` or a canvas-converted data URI. This matters for font loading, foreignObject behavior, and consistent export. Editor handles, guides, selection state, and interaction overlays are separate from this export tree. A browser preview uses exactly this export tree and manifest.

The worker ships a built local IIFE renderer/harness bundle and fonts in its release image. It does not load Next.js, an editor route, or public internet URLs. Playwright creates an isolated browser context, loads the trusted harness, and passes structured input using Playwright argument serialization, never interpolated JavaScript. The harness signals `ready` only after `document.fonts.ready`, explicit font loads, all asset image decodes, layout completion, and overflow checks.

Use an intercepted synthetic origin such as `https://renderer.invalid/`: route only exact generated asset/font URLs to authorized local bytes; abort every other request. Disable service workers, downloads, popups, unsolicited navigation, external network, and access to arbitrary local files. User values cannot choose URLs. The Node import subprocess has no credentials or network privileges. Run Chromium as non-root with its sandbox enabled and the documented container security configuration; never ship `--no-sandbox` as the fix for environment problems.

### 6.2 Export contract

- PDF: one page, exact physical page width/height converted to mm, zero print margins, no browser headers/footers, background graphics enabled, scale 1. Set trusted `@page` size and `PreferCSSPageSize=true`. Verify exactly one page using a PDF inspection tool. Do not use named A4 format for arbitrary document dimensions.
- PNG/JPEG: pixel width/height are `round(pageCssPx × dpi / 96)`, minimum 1; reject above the configured megapixel limit before allocating a browser surface. Match the screenshot surface/clip exactly; no editor UI or extra whitespace. Verify DPR/viewport scaling with a known-size fixture; a huge CSS viewport without adjusting scale is incorrect.
- PDF does not use raster DPI as a page-size multiplier. Bitmap assets keep their source resolution. Do not rasterize the whole PDF unless the feasibility gate explicitly records and approves that limitation.
- PNG preserves transparency. JPEG has no alpha; composite against the explicitly resolved configured JPEG background before capture, with quality 90 initially. The UI must explain that background choice before generation.
- Preserve selectable PDF text when Chromium's output supports it. Test copy/extraction for Farsi and English; report any ordering/font limitations honestly. Appearance is mandatory even when extraction has limitations.
- Output is RGB/screen-color based, with no CMYK, bleed, crop marks, PDF/A, or professional color-management guarantee in Phase 1.
- The [Playwright .NET page API](https://playwright.dev/dotnet/docs/api/class-page) documents print media, page sizing and screenshot options; implement against the installed pinned version rather than invented method signatures.

Use one browser process per worker initially, fresh context/page per batch, and one item at a time. Recycle after a batch or browser failure. Include browser child RSS in measurements. Use a 30-second item deadline; close the failed context/process tree on timeout. Avoid unbounded in-memory byte arrays: at most one bounded rendered item is held at once, then written to disk and released.

### 6.3 Mandatory 1B experiment

Build fixtures before a full editor:

1. Farsi joining, ZWNJ, diacritics, Persian digits, Arabic-Indic digits, English IDs and punctuation in one line.
2. RTL/LTR/auto paragraphs, multiple lines, centered/end alignment, long unbroken IDs, and clipping/error overflow.
3. Multiple variables and literal braces, defaults/empty values, mixed-script substitutions.
4. Both font weights and missing glyph/font handling.
5. Transparent PNG, JPEG background, embedded image, SVG asset, rotated text, nested groups, overlaps and opacity.
6. A4 and custom px/mm page sizes; raster at 96/150/300 DPI within configured limits.
7. Imported representative PSD/ORA composites as references, not promises of universal fidelity.
8. Moveable/Selecto at multiple zoom levels, multi-selection, transformed groups, and an RTL application shell with an unmirrored document.

For 1, 100, and 500 rows record machine CPU/RAM/OS, image/browser/runtime versions, fixture sizes, cold start, warm throughput, p50/p95 item time, total duration, process-tree peak RSS, scratch peak, artifact size, and API responsiveness during processing. Benchmark PNG, JPEG, and PDF independently. The 500-row workload must stay within artifact limits; additionally test a single near-25MP output and a limit-rejection case.

Initial release budgets on a documented 4-vCPU/8-GiB Linux reference host: 100 representative A4 rows at 150 DPI in at most 10 minutes per format, 500 in at most 45 minutes; worker plus browser RSS at most 2 GiB; API p95 under 500 ms for health/list/status queries under a 5-request/second concurrent probe. Editor target: 100 supported elements, p95 pointer transaction frame under 33 ms in the tested desktop Chromium environment. These are proposed acceptance budgets to validate, not measured promises; the 1B gate must record an explicitly approved replacement if they prove unrealistic.

Golden checks: dimensions exact for raster; PDF page size tolerance 0.1 mm; browser/reference Chromium raster comparison at the same resolution initially allows 0.5% pixels differing by more than 16/255 per channel. Apply comparison to complete fixtures and text-region crops so missing small text cannot hide in a large blank page. Manually inspect all bidi/shaping fixtures. Cross-browser preview differences have a separate recorded tolerance; server Chromium is authoritative. Freeze actual tolerances and approved references in `docs/rendering/ADR-001-renderer.md`; never auto-update goldens to pass a failing test.

**Gate result must include:** artifacts, human review, benchmarks, font licenses/manifest, interaction-library experiment, confirmed schema semantics, supported deployment sandbox, and a decision to retain this renderer. If foreignObject/PDF/preview fidelity fails, stop full editor work and document the smallest alternative experiment. Do not build two production renderers or declare the gate passed using screenshots of an unrelated implementation.

## 7. Authentication, privacy boundaries, and account lifecycle

- Email/password accounts only. Use Identity's password hashing, confirmation/recovery tokens, security stamps and lockout. No custom password/token cryptography or JWT storage in the browser.
- Password policy: 12–128 characters, allow paste/password managers and Unicode, no forced special-character composition. Never trim a password. Email validation/normalization uses Identity conventions; unique normalized email. Display name optional, up to 100 characters.
- Secure, HttpOnly, SameSite=Lax session cookie; production `__Host-` prefix, path `/`, no Domain attribute. Explicitly named non-Secure local-development cookie is allowed only under Development. Session idle window 8 hours with sliding renewal, security-stamp validation every 15 minutes. No remember-me option initially.
- `GET /auth/csrf` issues the antiforgery cookie and returns a request token; keep the token in memory and send `X-CSRF-TOKEN` on every mutation including registration, login, logout and upload. Refresh after auth transitions and after CSRF rejection; replay only safe/idempotent operations, never automatically create a fresh batch key. Also validate Origin against the configured origin for browser mutations. SameSite alone is insufficient.
- Login is rate limited (5 failed attempts/account/15 minutes, bounded IP limiter), locks out for 15 minutes after 5 failures, and returns generic Farsi invalid-credentials messages. Registration/recovery do not expose whether an email exists; publicly visible responses are generic and recovery always responds `202`. Database duplicates still cannot create two accounts.
- In private mode with confirmation disabled, successful new registration signs in and redirects to returnTo. Generic duplicate-registration feedback explains checking login/recovery. In public-beta mode, registration shows a generic check-email state, confirmation must complete before login, and the return destination is preserved.
- Recovery uses configured SMTP, one-hour Identity reset tokens, generic request responses, and invalidates existing sessions after reset. Do not expose tokens through logs or a fake production mail adapter. An explicit local file-mail sink outside source control is permitted only in Development with test accounts.
- Confirmation/reset pages consume opaque encoded Identity tokens, remove token-bearing query parameters after reading them, and set `Referrer-Policy: no-referrer`. No analytics on auth pages.
- Require authentication for all document, asset, dataset, import and batch endpoints. Return `404` for an authenticated user requesting another user's object; `401` when unauthenticated; `403` for CSRF/policy denial; never redirect API requests to HTML login.
- Sanitize returnTo to allowlisted relative application paths; reject protocol-relative, absolute and encoded external destinations. Default `/workspace`.
- Logout clears the server cookie and all frontend user/query/editor state. Session expiry preserves the current in-memory editor state, offers reauthentication, then retries a concurrency-checked save. Never place private document/dataset content in localStorage. A tab refresh before saving may lose edits; show a native leave warning for unsaved state rather than claiming offline persistence.
- Account view: display email/confirmation state, display-name update, password change, logout, and password-confirmed account deletion. No operational settings there.

Use persistent protected Identity Data Protection keys shared by API instances and preserved across restart. Treat production key storage as a secret volume with restrictive permissions and include it in backup/restore planning.

## 8. Editor state, commands, saving, and recovery

### 8.1 State ownership

Separate three kinds of state:

1. **Persistent document:** schema v1 only, revision ID, document title metadata, ETag.
2. **Editor session:** selection, active tool, zoom/pan, guide visibility, snapping preference, focused text input, hover, sample values, preview row. Never save these in document JSON except actual guide coordinates.
3. **Remote state:** query results, capabilities, assets, revision save responses. Use TanStack Query without persisting its cache to browser storage. Clear it on account transitions.

Use a typed editor reducer and Immer forward/inverse patches for user command transactions. Do not capture DOM or interaction-library objects in history. Bound history to 100 transactions or 32 MiB of patches, whichever is reached first. One drag/resize/rotation/text-edit session is one history entry, not every pointer tick. New edits after undo clear redo. Save completion never adds an undo entry or clears history; reopening starts fresh history. Do not permit undoing into invalid asset references after actual asset deletion.

### 8.2 Required actions and behavior

- Add/edit/delete all supported element types; duplicate regenerates element IDs recursively while preserving variable IDs and asset references. Duplicate selection retains relative world positions and applies a fixed document-coordinate offset; this is behavior, not a visual-layout prescription.
- Select/multi-select, pan, zoom, fit page; text inputs and canvas shortcuts do not conflict. A locked ancestor blocks manipulation of descendants. Hidden elements remain accessible through the layer list.
- Layer naming/reorder/visibility/lock; sibling grouping/ungrouping using section 5 transforms. Multi-select spanning parents supports selection but disables invalid group/reorder operations with a reason.
- Alignment to page or selection bounds; distribution only for at least three selected sibling objects. Compute using world-space axis-aligned bounds; preserve each object's existing linear transform while changing translation.
- Snapping to page bounds/centers, visible unlocked sibling bounds/centers, and persistent guides. Ignore selected objects as targets. Initial snap threshold is 6 screen pixels converted by zoom; it is an interaction threshold, not a mockup dimension. Provide a toggle and temporary modifier; deterministic tie order: guides → page → sibling, then shortest distance.
- Images are immutable uploads with editable element placement/fit. Replacing an image creates a new asset reference and is undoable. Normalize EXIF orientation on upload and strip metadata; no animated images or remote image URLs.
- Text editing uses a plain textarea or equivalent plain-text control plus explicit variable insertion. No contentEditable HTML persistence. Variable insertion uses caret ranges over a structured segment projection, treating a variable as one atomic token; test edits/backspace around tokens and IME composition. Never process shortcuts or commit a text transaction during `isComposing`.
- Keyboard actions: save, undo/redo, duplicate, delete, select all, escape, nudge (1 document pixel; modifier 10), group/ungroup, zoom and pan. Scope to the editor canvas/layers; don't hijack typing, browser/system shortcuts, or IME. Expose the shortcuts in a Farsi help view. macOS uses Meta equivalents where appropriate.
- Every drag-only action has a button/property-input alternative. Layer selection and numeric edits must be usable without the canvas. Preserve focus after dialogs; announce save/progress changes without moving focus.

### 8.3 Optimistic save contract

`GET /documents/{id}` returns the current revision and aggregate ETag `"doc-{id}-v{version}"`. Revision save and metadata mutations require `If-Match`; missing header returns `428 precondition_required`, stale returns `412 revision_conflict` with current version/revision metadata. Do not silently merge whole design JSON.

Autosave starts 2 seconds after the last completed command/text session, with a 10-second maximum wait during continuous completed edits. Do not serialize an in-progress IME/drag. At most one save request is in flight per document; later edits queue a follow-up snapshot.

Each save has `clientSaveId` (UUID), expected ETag and exact snapshot. Server performs:

1. Authenticate/authorize and validate immutable asset ownership/schema.
2. If that client save ID already committed for the document and the same snapshot fingerprint, return the original revision result, even if the aggregate has since advanced. If content differs, `409 save_id_reused`.
3. Otherwise compare If-Match under row lock, append revision/reference rows, increment aggregate version, commit, return revision+new ETag.

The client marks only the submitted snapshot as saved. Edits made during the request remain dirty. AbortController cancellation or a network timeout does not imply the transaction failed; retry the same clientSaveId and snapshot. Backoff 2/5/10 seconds for network/5xx; after three automatic attempts show a manual retry action and keep dirty content. For validation/auth/conflict errors, stop automatic retry until resolved.

On conflict, pause autosave and offer: reload current server revision (confirm discarding local changes), save local design as a new document, or cancel and keep local edits. No automatic overwrite or JSON merge. Metadata renames use the same aggregate ETag; serialize them with design saves in the editor to avoid self-conflicts. Two tabs produce an expected visible conflict.

Save states are `clean`, `dirty`, `saving`, `error`, `conflict`, `reauthentication_required`. Generation requires a successful explicit flush of the document and dataset; use the returned revision IDs, never a guessed latest revision. `Ctrl/Meta+S` flushes the pending save. Route changes warn when dirty/saving/error; a pending request is not proof of durability.

## 9. Private assets and design imports

### 9.1 Storage implementation

`IPrivateFileStore` has narrowly scoped operations: stage bounded stream, open read, atomically promote, remove, obtain size/free space. Generate keys internally using owner UUID/resource UUID; resolve every key under a configured absolute root and reject any escape. Never concatenate an uploaded filename into a path. Storage must be outside static/public directories. Do not serve the root through web-server static-file middleware.

Use directories for staged uploads, normalized assets, batch attempt scratch, and published ZIPs. Restrict filesystem permissions to service identities. The web container has no storage mount; API and worker get only required volumes. Source filenames are display metadata only, stripped of path/control/bidi-override characters and length-bounded.

Asset upload accepts PNG/JPEG or SVG only under their separate validators. Verify file signatures and decoded dimensions, normalize EXIF orientation, strip metadata and re-encode raster images; hash normalized bytes. Detect and reject animated/multi-frame inputs. Do not trust browser MIME or extension. Do not fetch remote assets. Design-source PSD/ORA bytes are staging-only sources, not directly embeddable image assets.

Image decoding must use a bounded isolated subprocess rather than running an unbounded native decode in the API. `packages/design-importer` is one Node CLI handling raster normalization (1C) and PSD parsing (1E) using node-canvas; it remains an internal executable, not a service. API/worker invoke it with argument arrays and a generated manifest, never a shell command. Bound process time, output bytes, dimensions, temporary paths, and process-tree memory; a Node heap flag alone does not limit native buffers. Record Cairo/node-canvas transitive licenses and verify its deployment image in 1C, then the expanded PSD path in 1E. Do not defer basic upload safety until PSD is implemented.

### 9.2 Design-import lifecycle

1. Browser uploads a source through `POST /design-imports` with file, requested title, and import kind (`new_document`). Server streams into private staging with byte/quota checks and returns `202`, import ID and status URL. A disconnected upload leaves no committed source; abandoned staging is cleaned later.
2. Worker claims it through the same lease/fencing protocol used for batches. Parse/normalize only in private attempt scratch. Imported assets remain staging and are inaccessible through ordinary asset reads.
3. Produce a native v1 draft plus an ordered report. State becomes `needs_review`, even for a clean import. Show preview only after server sanitization; never display raw uploaded SVG markup.
4. Report entries contain `code`, `severity` (`info`,`warning`,`blocking`), source layer/path, affected generated element IDs, Farsi explanation, and whether the result is editable/rasterized/skipped. No raw parser stack traces.
5. Commit requires the current import version and an explicit acknowledgement of warning IDs. Blocking entries disable commit. Successful commit creates a new document/revision and promotes referenced assets in one coordinated promotion/DB flow. Repeat commit returns the same resulting document, not a duplicate.
6. Cancel deletes staged results asynchronously and never changes an existing document. Imports expire after 24 hours; committing an expired import returns `410 import_expired`.

The workspace import flow creates a new document. An existing editor may add sanitized SVG/raster as assets, but importing PSD/ORA into an existing document or merging layer trees is not required. A successful design import opens the created editor; rejection/cancellation returns to the originating workspace.

### 9.3 Format-specific contract

**PSD:** select ag-psd, reading a metadata-only pass before pixel decoding. Explicitly restrict initial support to RGB, 8-bit PSD; reject PSB and unsupported color/bit-depth modes with an explanation rather than inaccurate conversion. Inspect declared canvas/layer/mask dimensions and decoded memory before each decode; cap total elements/depth/decoded bytes. The upstream parser documents incomplete text/effects and dangerous allocation possibilities in its [README](https://github.com/Agamnentzar/ag-psd/blob/master/README.md); use its safe/lazy facilities for the pinned version and still enforce our own per-bitmap limits.

- Preserve groups, names, offsets, order, visibility, opacity, raster layers, and normal blend mode.
- Convert horizontal, uniform-style text with a supported/mapped font, representable transform, direction, spacing, and text box into native editable text. Unsupported typography is not silently flattened if native conversion is feasible. Compare converted text against cached pixels in fixtures; warn for font substitution.
- Effects, masks, adjustments, smart objects, unusual blends, warped/vertical text, rich style runs and nonrepresentable groups need a faithful stored composite for the affected subtree. A raw layer bitmap without its effect/blend context is not automatically a faithful composite.
- If a faithful subtree composite exists, rasterize that subtree and report precisely what loses editability. If only a faithful full-document composite exists, offer a separately confirmed flattened import; still show that it is a flattened image, and never label it an editable-layer success. If no faithful fallback exists, issue a blocking report and permit cancellation only.
- Never claim ag-psd redraws unsupported Photoshop effects. It reads stored imagery; fidelity must be checked against fixtures.

**ORA:** use .NET `ZipArchive` plus a hardened XML reader. Require valid `mimetype`/`stack.xml`; read image entries only from allowlisted archive-relative paths. Preserve layer tree, paint order, offsets, opacity and visibility. Accept supported normal compositing only; report unsupported blend modes/masks. Use provided faithful merged image as an explicitly confirmed flattened fallback when necessary. Raster ORA text remains raster, with no OCR/editable-text claim.

**SVG:** use hardened XML parsing and a strict typed allowlist that reconstructs a clean SVG. Allow basic shapes/paths/groups/text, transforms, viewBox, bounded fills/strokes and explicitly supported internal definitions. Reject DTD/entities, scripts, event attributes, `foreignObject`, animation, CSS imports/stylesheets, links, external URLs, external fonts, external images and unknown namespaces. Initially reject filters/masks rather than pretending they work. Resolve allowed internal `#id` references only after checking existence and acyclicity; prefix IDs per generated asset. Embedded raster data URIs may be accepted only after MIME/signature validation, byte/dimension limits and normalization into owned assets; otherwise reject them explicitly. An SVG sanitizer is not a regex replacement.

Convert a whole input to native simple shapes/text only if every relevant property is representable and the fixture comparison passes; otherwise keep the entire sanitized vector as one bounded SVG asset. Do not partially duplicate converted shapes plus an original SVG. An unsupported unsafe feature is a blocking import, not a warning with the dangerous feature retained.

For SVG text specifically, map only configured fonts and convert it to native text when the whole design is natively representable. A bounded SVG fallback containing live text is not supported in Phase 1 because image-resource font loading can differ from the inline renderer. If native conversion is impossible, require the user to outline text in the source SVG or upload a raster version; block that import with this explanation. Outlined paths remain valid bounded vector content. Do not introduce a second font/text renderer to repair this edge case.

**PNG/JPEG:** new-document import uses normalized image dimensions at 96 px/inch, with the image as the background or one image element selected explicitly in the import flow. In-editor upload adds an image element without changing page dimensions. Re-encoding may change metadata/color appearance; record RGB-only limitations.

### 9.4 Untrusted-input checks

Reject traversal (including backslashes, drive paths, NUL, symlinks), encrypted archives, duplicate archive paths, nested archives, oversized entry counts, excessive ratio/expanded bytes, huge image/mask dimensions, XML entities, corrupted streams and unsupported signatures before expensive decode where possible. Count bytes while actually decompressing; archive metadata is not proof of size. XLSX goes through the same ZIP limits with a narrower allowlist.

Keep source uploads out of renderer URLs. Cap per-user concurrent imports and global decoder subprocesses to one initially. Imports and batches share a global expensive-work semaphore of one; serve queued jobs in creation-time order, with durable heartbeat while an active job runs. No starvation by repeatedly prioritizing the same job type. API asset normalization also obtains this bounded decoder slot and returns a retryable `429 decoder_busy` after a short bounded wait, rather than spawning unlimited processes.

For this single-host Phase 1 semaphore, use one documented PostgreSQL session-level advisory lock key on a dedicated connection held for the expensive operation/job; release it in `finally` and on shutdown. Claim the next queued job only after acquiring it. This is a session lock, not a long-running DB transaction; normal job claims/heartbeats remain separate short transactions. On losing this connection, immediately cancel/kill the active subprocess/browser operation, and still apply per-job lease fencing. All API decoder paths participate in the same lock. In-process semaphores alone are insufficient when testing two workers. Version 1 validates global batch/item concurrency and per-user active-batch values as 1; changing those values requires the benchmark-backed scheduler/slot upgrade recorded in an ADR, rather than pretending the fixed partial unique index/advisory slot supports arbitrary concurrency.

Required fixtures: layered PSD including editable Farsi/English simple text, normal ORA stack, supported SVG shapes/text, clean raster, every reported degradation, corrupted files, traversal ZIP, high-expansion ZIP, huge declared bitmap, malicious SVG/XXE, external references, and cancellation/expiry. Use redistributable licensed fixtures or generated fixtures, not private customer designs.

## 10. Dataset schema, CSV/XLSX, grid, and mapping

### 10.1 Canonical dataset revision

```ts
type DatasetDataV1 = {
  schemaVersion: 1;
  columns: { id: string; header: string }[];
  rows: string[][];
};
```

All rows have exactly `columns.length` cells; all values are strings. Each column has a stable UUID. Editing a header preserves its ID; deleting/recreating a column creates a new ID. Row indices are zero-based in persisted JSON/API and immutable within that revision; the UI/report displays index+1 and CSV/XLSX diagnostics additionally show the original file row number. Direct entry supports zero rows while editing, but generation requires at least one selected nonempty row.

The grid supports add/remove/rename columns, add/remove rows, individual editing, rectangular tab/newline paste, keyboard cell navigation, and undo of the current unsaved edit session. Paste expands the draft within limits; if it would exceed a bound, reject the complete paste with an actionable message rather than truncate silently. Implement CSV-aware clipboard parsing for quoted tabs/newlines where present; single-cell multiline editing must not accidentally create rows. Virtualize rows, retain headers, and validate without rendering all 50,000 cells at once. Dataset editing state is separate from document undo.

Persist datasets with append-only revisions, aggregate ETags, clientSaveId deduplication and conflict behavior identical to documents. Dataset edits use explicit Save plus the same debounced autosave; show durability state. Navigation/generation flushes the save. Existing batches never read a mutable grid draft.

### 10.2 Header and value normalization

- Compare headers using Unicode NFC, trim surrounding whitespace, then invariant case folding. Do not fold Persian/Arabic characters or digits. Preserve the original display header except removal of a leading UTF-8 BOM on the first header.
- Empty/duplicate normalized headers block dataset commit. Show the exact columns and let the user rename them in the draft; never silently overwrite one.
- Do not trim cell values, coerce identifiers to numbers, normalize digit scripts, or replace line endings inside cells except canonical `\n` for actual line breaks.
- In imported tabular files, trim trailing entirely empty rows and trailing entirely empty columns outside the header-defined extent. Internal entirely empty rows remain visible and invalid for generation until removed or excluded. Direct entry never silently deletes a row.
- Rows with more cells than headers are errors; shorter CSV rows receive explicit empty cells and a warning. All import corrections are visible in the preview/report.

### 10.3 CSV

Use CsvHelper configured for RFC-4180-style quoting and invariant parsing, with no numeric inference. Accept UTF-8 with or without BOM; reject invalid UTF-8 and ask the user to save as UTF-8 rather than guessing legacy encodings. Inspect comma/tab/semicolon candidates using a bounded quote-aware sample; choose only an unambiguous consistent count and otherwise require the user to choose. First record is the header. Support CRLF/LF, quoted separators/newlines, quotes, Unicode and empty cells.

Template export uses UTF-8 BOM and comma separator, one header per document variable key in definition order, including currently unused definitions; no sample recipient rows. Return a Farsi-friendly file name through safe Content-Disposition. For a document with zero variable definitions, offer direct dataset creation and explain that there is no meaningful variable template; do not emit a broken empty CSV/XLSX.

Spreadsheet-safe CSV escaping applies to exported string cells/headers whose first non-whitespace character is `=`, `+`, `-`, `@`, or dangerous control prefixes: prefix an apostrophe and quote according to CSV rules. Do not remove this prefix on arbitrary reimport, because that would ambiguously corrupt literal apostrophes. Valid variable keys cannot need this escaping, so empty variable templates retain exact header round-trip. Phase 1 exports blank templates, not full user dataset contents; keep any shared future writer safe by default.

### 10.4 XLSX

Use the Open XML SDK with forward-only worksheet reading and bounded ZIP/XML validation before parsing. Accept `.xlsx` only, reject `.xls`, `.xlsm`, encrypted workbooks, macro parts, embedded objects, external links and external relationships. Never evaluate formulas. Collect worksheet names first; multiple worksheets require explicit selection (including a warning for hidden sheets). Single visible worksheet can be preselected. First nonempty selected row is the header, and the preview identifies its file row number.

- Shared/inline string cells are preserved exactly, including `00123`.
- Numeric cells with general/simple numeric formats become invariant non-scientific text within Excel's stored precision. A simple all-zero integer format such as `00000` may render the corresponding zero-padded text; validate that exact supported subset. General numeric `123` cannot recover an original `00123`: show a warning, never invent digits.
- Dates/complex number formats, errors and booleans are explicitly reported; support booleans as `TRUE`/`FALSE`. For date/complex numeric formatting, offer the raw stored scalar with a warning requiring acknowledgement, or let the user correct the draft. Do not guess Persian/Excel dates or locale formats.
- Formula cells are blocking errors in the initial implementation, even if a cached value is present. The source plan permits reporting unsupported cells; this choice avoids stale-value ambiguity. Tell the user to paste values and reupload. No formula execution, recalculation, macros or network resolution.
- Bounded merged cells affecting the header/data region are reported as unsupported and block commit. Ignore purely formatting rows/columns, but cap dimensions and scanned cells independently of the workbook's declared used range.
- Write templates with explicit string cell types and header keys, no formulas/macros, no data rows, RTL worksheet presentation permitted. No styling requirements are imposed here.

### 10.5 Import session API behavior

1. Upload through `POST /dataset-imports`; enforce 10 MiB, quota, bounded parser concurrency, and total processing deadline (10 seconds for inspection/selection).
2. Return worksheet/delimiter choices and a bounded sample. Parsing is server-side; frontend preview is not authoritative.
3. Submit selected worksheet/delimiter to `/dataset-imports/{id}/parse`; materialize at most 500 rows/100 columns/8 MiB, returning normalized draft plus diagnostics. Files above limits fail before whole-workbook loading; never import the first 500 rows silently.
4. User fixes headers/values in the draft; commit creates a dataset or appends to an explicitly chosen existing dataset with If-Match. Replacement is explicit. New-column IDs are generated; when replacing an existing dataset, propose header matches and require acknowledgement before preserving column IDs.
5. Repeat commit with the same import ID returns the original result. Expire staging after 24 hours. Cancel leaves any existing dataset untouched.

If the server-side bounded XLSX parser cannot meet the processing deadline/memory cap, move this parse action into the existing worker lease mechanism before considering another service. Do not run arbitrarily long uploads on API threads or return an invented successful preview.

### 10.6 Mapping and validation

Generation setup stores an unsent draft containing documentRevisionId, datasetRevisionId, selected row indices, mapping/default-only choices, format/DPI/JPEG background, and optional filename column. It is not a new database entity. Route reload can reconstruct saved batch settings, but unsent private drafts are not persisted in localStorage.

Auto-suggest mappings by exact normalized variable key/header first, then label/header only when unique. Suggestions require visible confirmation; no fuzzy matching. Persist the confirmed mapping only inside a created Batch snapshot. Changing to a dataset with different column IDs invalidates old bindings. Changing revision preserves valid IDs but always revalidates required values and removed columns.

`POST /generation/validate` validates the entire selected row set and returns `canGenerate`, counts, errors/warnings, and at most 200 diagnostic entries with `diagnosticsTruncated` plus aggregate counts by code. Stable codes include `missing_required_value`, `unmapped_variable`, `unknown_column`, `empty_row`, `value_too_long`, `invalid_output_dimensions`, and `missing_asset`. Indicate variable ID, column ID and zero-based row index where applicable. No raw values in logs.

This endpoint checks ownership, saved schemas/assets, mapping, scalar values, selected indices and output bounds for all rows; it does not synchronously render 500 previews in the API. Return `layoutValidation: 'previewed_rows_only'` and the warning `text_clipping_possible` when clip-mode text exists. The browser measures the rows actually previewed; final worker rendering measures each produced row and can still report layout-specific failure/warning. Do not claim unpreviewed typography has been verified. Record bounded `warningCodes` on BatchItem and include row-level clipping warnings in the manifest without recipient text.

Blocking errors prevent submission. Warnings include unused columns, default substitutions and clip-overflow; show them and require acknowledgement when generating. Server repeats authoritative validation at batch creation; a previously successful validation result is not a bypass token. Preview offers first/previous/next and direct selection among selected rows, preserves original row numbers, and uses exactly the shared renderer, variable resolution and font manifest. Preview is free and does not create jobs or files.

## 11. Durable batch execution and ZIP correctness

### 11.1 Submission and immutable snapshot

`POST /batches` requires an `Idempotency-Key` UUID and a body containing explicit documentRevisionId, datasetRevisionId, unique selected row indices, mapping/default-only choices, warning acknowledgement IDs, and output options. Omitted row selection means all rows only when the request explicitly sets `rowSelection: {kind:'all'}`; do not infer from an empty array. Empty selection is invalid.

Use this exact request shape for both validation and creation (all fields shown are required; nullable fields must be explicit):

```ts
type GenerationRequestV1 = {
  documentRevisionId: string;
  datasetRevisionId: string;
  rowSelection: { kind: 'all' } | { kind: 'indices'; indices: number[] };
  bindings: (
    | { variableId: string; source: 'column'; columnId: string }
    | { variableId: string; source: 'default' }
  )[];
  output: {
    format: 'pdf' | 'png' | 'jpeg';
    dpi: number | null; // null for PDF; allowed explicit value for raster
    jpegBackground: string | null; // explicit solid color for JPEG, null otherwise
    filenameColumnId: string | null;
  };
  acknowledgedWarningCodes: string[];
};
```

Snapshot JPEG quality from config; it is not an end-user control initially. Reject unknown fields, duplicate bindings, invalid null/format combinations and out-of-revision column/variable IDs. Scope bindings to variables referenced in the design; unused definitions do not require recipient values. Validation may be called with empty acknowledgements to discover warnings; creation requires acknowledgement of the reported warning codes. Store the effective options and acknowledged codes in the Batch.

Server validates ownership, active roots, revisions belonging to those roots, schema/asset/font compatibility, all selected rows, allowed options, active-job limit, queue capacity, storage reservation and worker renderer compatibility. Snapshot resolved defaults/config values and original titles. Persist Batch, all BatchItems, revision pins, reservation and BatchSubmission in one transaction; only then return `202` and a Location.

Canonicalize the structurally valid submitted request by stable property ordering, sorted bindings/warning codes and sorted unique row indices. Include all explicit user options; keep `all` distinct from an explicit index list. Check an existing owner's key before fresh admission checks or resolving changed config defaults. Repeating a key with the same canonical request returns that existing batch (`200`), including after completion or a lost response; its stored effective options remain authoritative. Same key with different request returns `409 idempotency_key_reused`. Under concurrent duplicate requests use the unique constraint and read the winner after rollback. Lock the user's row for active/quota checks; check deduplication before rejecting an existing active batch. A rerun always uses a fresh key.

### 11.2 Batch and item state machines

Batch transitions:

```text
queued -> running -> completed | partially_completed | failed | canceled
queued -> canceled
running --expired lease--> running with a new lease token (bounded recovery)
```

Terminal states never return to queued. HTTP polling does not change state. Cancellation is a request timestamp while running, not a fictitious terminal state before the worker stops. Item flow: `pending -> running -> succeeded/failed`; transient retries can return running to pending; cancellation turns remaining pending/running items into canceled after the lease holder stops their work.

- `completed`: all items succeeded and a nonexpired published artifact initially exists.
- `partially_completed`: at least one succeeded and at least one failed, no requested cancellation, ZIP publication succeeded.
- `failed`: no successes, or fatal shared-resource/publication failure prevents delivering a valid ZIP even if intermediate files exist.
- `canceled`: queued cancellation or cooperative interruption. If prior rows succeeded, publish a ZIP of them plus manifest when possible, but retain canceled status. If cancellation occurs after the final successful publication transaction, it is too late: return existing terminal status.

For terminal processing, `requested = succeeded + failed + canceled`; for active processing also include pending/running. Expose all five item counts, `processed = succeeded + failed + canceled`, and compute progress using requested count. Never present failed rows as completed documents. A fatal job/publication failure can leave succeeded item metadata without an artifact; the UI must say no download is available rather than promising one.

### 11.3 Claim, heartbeat and stale-worker fencing

1. In a short DB transaction select the oldest eligible job using `FOR UPDATE SKIP LOCKED`, verify admission limits, set a new lease token/owner/expiry using database `now()`, increment acquisition count and change queued to running. Commit before rendering; never hold a transaction open across browser/file work.
2. Heartbeat every 10 seconds, updating only `WHERE id=@id AND lease_token=@token AND status='running'`. Extend to database now+60 seconds. If no row updated or DB remains unreachable beyond the lease, stop rendering and do not publish.
3. Every item transition, progress update, reservation change and terminal publication verifies the current batch lease token. A stale worker cannot mark completion after another worker recovers the job.
4. Write only to a lease-token-specific directory. Never allow two leases to overwrite the same temporary filename.
5. Expired lease recovery is eligible after database lease expiry. Read succeeded-item metadata and reuse only outputs with correct size/checksum in retained scratch; reset abandoned running items to pending. If an intermediate succeeded output is missing, re-render that row under the new lease and reconcile its status without double counting.
6. After three lease acquisitions, terminate with `worker_recovery_exhausted`, mark unfinished items failed/canceled as appropriate, release reservations, and retain safe diagnostic metadata. Repeated crashes must not produce endless queued work.

Use affected-row checks everywhere rather than an in-memory ownership assumption. Reconciliation queries compute counts from items before a terminal transition. Record a conditional update failure as lease loss, not as a generic retryable render error.

### 11.4 Per-item processing and retries

- Load the immutable snapshots and authorized assets once, validate manifest/release compatibility, resolve the row's values, and render using the section 6 harness.
- Initial item concurrency is 1. Bound all caches to this job and release image/browser resources after each item/batch. Do not launch one browser for every row or one unbounded Task.WhenAll for the dataset.
- Retry transient browser crashes/timeouts and transient filesystem/DB failures at most 3 item attempts total with 1-second then 3-second backoff (heartbeat continues). Invalid schema, missing required data, bad assets, oversized outputs, unsupported glyphs and overflow=error are permanent item errors. A shared missing font/renderer/asset detected before any row is a fatal batch error.
- On success write the item to attempt scratch, verify size/checksum, atomically promote its scratch file, then mark succeeded with the lease fence. Attempt count/retries never create extra BatchItems or affect requested count.
- Poll cancel between items and during long bounded operations through cancellation tokens. Allow the current render to finish or interrupt at its deadline; do not start another row. Cancellation should be observed within 5 seconds outside an active native operation, and within the 30-second render deadline during one. Document actual measured behavior.
- Refresh the UI by polling every 2 seconds while visible/running, 10 seconds while hidden; use backoff up to 30 seconds on network failure and stop for terminal jobs. Polling failures are not job failures. A worker health warning indicates stalled processing without changing durable status.

### 11.5 Filenames, manifest and publication

Default filename is `row_0001.ext` using the original dataset row index+1, with padding of at least four digits. Optional naming uses the explicitly selected column value, sanitized as follows: Unicode NFC, remove control and bidi-override characters, replace path separators/Windows forbidden characters, trim trailing spaces/dots, reject reserved device names, and cap the base to 80 characters. Empty/unsafe names fall back to row name. Always append `__row_0001` when a column-based name is used, so duplicates/case-insensitive collisions remain unique. Extension comes only from the chosen output format. No user subdirectories.

Create ZIP with .NET `ZipArchive` and streaming file entries, not all files in memory. Entries use those safe unique names and a reserved `_docresa_manifest.json` name that output filenames cannot collide with. Manifest version 1 includes batch ID, revision IDs, format, renderer/font release IDs, requested/succeeded/failed/canceled counts, generation/expiry timestamps, successful row-index-to-filename entries, bounded row warning codes, and failed/canceled row indices+machine codes. Do not include datasets, recipient values, email addresses, absolute paths or exception text. Row indices are zero-based in the machine manifest; include `rowIndexBase: 0`.

Assemble to a private `.partial` file and enforce actual written ZIP/scratch bytes. Check that entries match succeeded items, test central-directory readability, hash/flush and atomically move to a lease-specific final key on the same volume. In a fenced DB transaction create Artifact and mark terminal status/counts/reservation accounting. Only metadata publication makes the ZIP downloadable. A crash between rename and commit leaves an orphan, never an exposed half ZIP. Cleanup never removes an unexpired lease's scratch or a referenced artifact.

No successful rows means no artifact; a failure manifest alone is not a successful ZIP. If finalization fails, retry boundedly while holding a valid lease, then mark failed with `artifact_publish_failed`. Download uses an authenticated ownership-checked API stream, `Content-Disposition: attachment`, no-store, ZIP content type, Content-Length and no public storage URL. During an already-open stream cleanup may defer file deletion/retry; a new request after expiry always fails. Do not prolong retention just because a user visited the job.

### 11.6 Explicit reuse/rerun

The batch detail action `تولید دوباره` opens generation setup populated with the original immutable revisions, row selection, mapping and options; it does not submit immediately. Show when current design/dataset revisions differ. The user can keep retained snapshots or explicitly switch to current revisions, then revalidate. Expired ZIPs require a new batch, not a download endpoint that secretly regenerates. If old snapshots or renderer versions are unavailable, explain that the user must use current compatible revisions; never claim bit-identical reproduction after a renderer upgrade.

## 12. HTTP API and error contracts

### 12.1 Common conventions

- Base `/api/v1`; UUID route IDs; JSON camelCase; UTF-8. Controller DTOs are explicit and validated. `application/problem+json` follows Problem Details with additional `code`, `traceId`, optional `fieldErrors`, row/column/variable locations and retryAfterSeconds. Never return parser/browser stack traces.
- Codes: `400` malformed request, `401` auth, `403` CSRF/policy, `404` absent/not-owned, `409` business conflict, `410` expired, `412` stale ETag, `413` body/expanded size, `415` unsupported media/signature, `422` semantic validation, `428` missing concurrency precondition, `429` limits, `503` dependency/storage unavailable. Map exceptions centrally; do not return `200 {success:false}`.
- Lists: `?limit=20&cursor=...`, maximum 100. Cursor encodes stable `(updatedAt,id)` sorting descending; include nextCursor. Support title/name search up to 100 characters using parameterized queries and a simple contains match; no full-text engine.
- Uploads use multipart streams with per-route request limits and reverse-proxy limits. Apply the limit before buffering; total multipart request cap includes a small bounded overhead. JSON limits apply separately. Configure proxy upload timeouts consistently.
- Downloads/asset reads never return a storage key. Images/SVG use `nosniff`; sanitized SVG is served only as an image content type with restrictive sandbox CSP, never as inline application HTML. Frontend uses an image resource, not unsafe raw markup injection.
- `GET /capabilities` and auth bootstrap are no-store. OpenAPI is available in Development/private tooling; do not expose production interactive tooling anonymously.

### 12.2 Endpoint inventory

Implement these endpoints only when their milestone needs them. All following paths are relative to `/api/v1`.

**Bootstrap/auth/account**

- `GET /capabilities`; `GET /auth/csrf`; `GET /auth/me`.
- `POST /auth/register`, `/auth/login`, `/auth/logout`.
- `POST /auth/confirmation/request`; `POST /auth/confirmation/complete`.
- `POST /auth/password/forgot`; `POST /auth/password/reset`.
- `PATCH /account` (display name); `POST /account/password/change`; `DELETE /account` (password confirmation body).
- Disabled confirmation/recovery routes return a documented Farsi capability-disabled error, not a fake email success. Enumeration-safe behavior still applies when enabled.

**Documents**

- `GET /documents`; `POST /documents` with title and validated blank page preset/custom dimensions; creates initial empty revision.
- `GET /documents/{id}` includes metadata, current design/revision and ETag.
- `GET /documents/{id}/revisions/{revisionId}` for owned retained revision access, used by preview/rerun.
- `POST /documents/{id}/revisions` with `{clientSaveId,design}`, If-Match, returns `{documentId,revisionId,revisionNumber,etag,savedAt}`.
- `PATCH /documents/{id}` rename with If-Match.
- `POST /documents/{id}/duplicate` with explicit sourceRevisionId/title; copies JSON, references same owned assets, regenerates document/revision IDs. It can copy a retained snapshot of a soft-deleted source through this explicit endpoint; it cannot reactivate the deleted root silently.
- `DELETE /documents/{id}` with If-Match; soft delete, `204`.

**Assets and design imports**

- `POST /assets` raster/SVG upload; returns validated asset metadata; no remote URL import.
- `GET /assets/{id}/content` owned ready asset stream; `GET /assets/{id}` metadata; `DELETE /assets/{id}` only if unreferenced.
- `POST /design-imports`; `GET /design-imports/{id}` status/report/sanitized draft preview references.
- `GET /design-imports/{id}/assets/{assetId}/content` owned staged normalized preview only; no raw source endpoint.
- `POST /design-imports/{id}/commit` with expected import version and acknowledged warning IDs; `POST /design-imports/{id}/cancel` idempotent.

**Datasets and import sessions**

- `GET /datasets`; `POST /datasets` creates empty draft revision with at least one defined column, or columns from a selected document's variable keys.
- `GET /datasets/{id}`; `GET /datasets/{id}/revisions/{revisionId}`.
- `POST /datasets/{id}/revisions` with `{clientSaveId,data}` and If-Match; `PATCH /datasets/{id}` rename; `DELETE /datasets/{id}` with If-Match.
- `POST /datasets/{id}/duplicate` with sourceRevisionId/name, including explicit duplication of retained deleted-source snapshots for reruns.
- `GET /documents/{id}/data-template?revisionId=...&format=csv|xlsx` streams blank template.
- `POST /dataset-imports`; `GET /dataset-imports/{id}`; `POST /dataset-imports/{id}/parse`; `POST /dataset-imports/{id}/commit`; `POST /dataset-imports/{id}/cancel`.

**Generation/batches**

- `POST /generation/validate` with snapshot selection/mapping/options, returns bounded diagnostics.
- `POST /batches` with Idempotency-Key as specified in section 11.
- `GET /batches` paginated, optional status/document/dataset filters.
- `GET /batches/{id}` returns status/counts/cancelRequested, safe input snapshot metadata and options, error code, artifact availability/expiry and rerun capability. No private filesystem paths.
- `GET /batches/{id}/items?status=failed&cursor=...` paginated row diagnostics; owned access only.
- `POST /batches/{id}/cancel` idempotent; queued cancellation completes atomically, running returns `202`, terminal returns current state with `200`.
- `GET /batches/{id}/artifact` streams ZIP or returns explicit not-ready/expired/not-available error. A canceled job can have a downloadable partial artifact.

**Health (outside domain prefix)**

- `/health/live`: process liveness, no secrets/dependency details.
- `/health/ready`: DB connectivity, schema compatibility, writable/private storage, minimum disk, renderer/font assets, recent worker heartbeat when generation is enabled. Restrict diagnostic detail to internal callers. Expose only ready/unready externally.

### 12.3 OpenAPI and generated client

Generate a deterministic OpenAPI JSON file from a built API without production credentials, commit the snapshot and generated TypeScript client/types, and verify regeneration produces no diff. Use `openapi-typescript` plus `openapi-fetch`; keep CSRF/credential/error handling in one wrapper. No handcrafted duplicate DTO files in feature folders. Binary/multipart endpoints may have thin typed wrappers, tested against OpenAPI examples.

API changes update DTOs, examples, OpenAPI, generated client, validators and tests in the same milestone. Document schema generation is separate from REST DTO generation; both share the same design payload type contract through schema fixtures.

## 13. Frontend views and design handoff

The complete agent-ready view/state contract lives in [Docresa_Phase_1_Frontend_Brief.md](Docresa_Phase_1_Frontend_Brief.md). Treat it as part of this specification. It defines contents, relationships, navigation, actions, and states; the HTML mockups determine appearance.

Routes are fixed so links/auth/tests agree:

- `/`: minimal landing with `شروع طراحی` action.
- `/login`, `/signup`, `/forgot-password`, `/reset-password`, `/confirm-email`.
- `/workspace`: personal document workspace, entry to datasets/batches/account.
- `/workspace/documents/new`: blank-document setup; `/workspace/imports/new` and `/workspace/imports/[importId]`: source upload/review.
- `/workspace/documents/[documentId]/edit`: editor.
- `/workspace/datasets`, `/workspace/datasets/new`, `/workspace/datasets/[datasetId]`.
- `/workspace/documents/[documentId]/generate`: dataset selection, mapping, validation, preview and explicit submission; revision selections use validated query parameters or fetched batch settings.
- `/workspace/batches`, `/workspace/batches/[batchId]`.
- `/workspace/account`; `/privacy`, `/acceptable-use` for the notices required before external testing.

Transient dialogs/steps need not have extra routes; preserve browser back behavior and dirty-state warnings. Do not add a marketing site, public gallery, admin route, billing screen, recipient view, or arbitrary settings page. The mockup generator may choose how functional regions are arranged; neither the frontend brief nor this implementation plan prescribes UI positions, dimensions, colors, spacing, visual motifs or typography.

Implementation must adapt approved HTML into reusable React components without losing required actions/states or introducing mocked backend behavior. If a mockup omits a required state/action, add that functionality while following its existing visual vocabulary; do not silently remove the feature. A view with a working button but no connected API is not complete.

## 14. Operations, deployment, and manual CI

### 14.1 Local and deployment contracts

Create root commands as Node `.mjs` scripts with argument arrays so PowerShell and Linux use the same command names. Do not depend on Bash-only variable syntax, global EF tools, or unpinned `npx latest`. Pin the .NET SDK in `global.json`, NuGet versions centrally and in restore lockfiles, Node version in `.node-version`, pnpm in `packageManager`, all frontend dependencies in `pnpm-lock.yaml`, and browser downloads through the installed Playwright version. Pin Docker base tags/digests and document controlled updates.

Required operator/developer commands (create them in 1A, extend as features land):

```text
pnpm install --frozen-lockfile
pnpm infra:up                 # local PostgreSQL only
pnpm db:migrate              # explicit development migration command
pnpm dev                     # web + API + worker, one origin through web rewrite
pnpm check                   # format/lint/typecheck/build/unit checks
pnpm test:integration        # real isolated PostgreSQL database + storage root
pnpm test:rendering          # pinned Chromium + checked-in rendering fixtures
pnpm test:e2e                # real complete test stack and synthetic accounts
pnpm contract:generate       # schema TS + OpenAPI + API client
pnpm contract:check          # regeneration must not change tracked contract files
pnpm verify                  # complete non-benchmark release verification
pnpm benchmark:render        # explicit 1/100/500 benchmark suite
```

The commands are required deliverables, not commands already available in this planning-only repository. `README.md` must state prerequisites, exact local configuration filenames, first-run schema setup, browser installation, ports, seed/test data, cleanup and troubleshooting. Local database port binds loopback. No hardcoded production credentials or auto-created administrator. Development seed uses synthetic fixtures and an explicit command.

Deployment Compose includes TLS proxy, web, API, worker, PostgreSQL and persistent volumes for DB, private storage, Data Protection keys and temporary work. Build renderer/harness before the worker image and copy exactly the same manifest/version used by web. Ship only runtime assets in production. No Node package downloads or browser installation on the first job.

Use non-root images, bounded CPU/memory/pids, read-only root filesystems where practical, explicit writable scratch volumes, and supported Chromium sandbox settings verified at 1B. A native-decoder process has a 512-MiB measured ceiling in the production isolation configuration; enforce native memory, not only JavaScript heap. Verify the mechanism on the target Linux host and fail the 1E release gate if it is ineffective. Do not grant Docker socket access or make the worker privileged to solve isolation. Development on Windows may use containers for the import/render verification path when OS-level isolation differs.

Run migrations as an explicit one-shot deployment step with a migration-only credential; API/worker runtime credentials cannot alter schema. Do not call automatic `Database.Migrate()` on every service startup. Ready check fails on incompatible migration/schema version. Keep backward-compatible migrations for routine upgrades; destructive migration requires backup and explicit approval. The runbook must specify rollback compatibility—restoring an old image against a newer incompatible schema is not a rollback plan.

Renderer upgrades use a drain policy: set both admission flags false in private config and restart API with the same old release, let the old worker finish all admitted jobs/imports, verify no active leases, then deploy the new images/schema/manifests and re-enable admission. The UI gets these admission flags through capabilities and explains temporary unavailability without losing drafts. If a job cannot drain, explicitly cancel it and wait/fence its lease before upgrade. Keep old font files while referenced by retained snapshots; only the installed renderer release is runnable in Phase 1. Historical reruns may require switching to the current renderer with visible revalidation. Do not silently process an admitted old-release batch under new renderer code.

### 14.2 Manual-only CI

Create a GitHub Actions workflow only with `workflow_dispatch`. Do not add `push`, `pull_request`, `pull_request_target`, `schedule`, `workflow_run`, `repository_dispatch`, auto-deploy hooks, or a caller that indirectly triggers verification on pushes. No required PR status gate that can only be satisfied by an automatic event. Manual runs can select a ref using GitHub's normal run UI. GitHub documents this behavior in [Manually running a workflow](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/manually-run-a-workflow).

Minimum event/permission contract:

```yaml
name: Verify Docresa manually
on:
  workflow_dispatch:
    inputs:
      run_benchmarks:
        description: Run the explicit maximum-size renderer benchmarks
        type: boolean
        default: false
permissions:
  contents: read
```

In this workflow, create jobs that install locked dependencies, build web/backend/renderer, verify generated contracts, run unit+PostgreSQL integration+rendering+E2E checks, and upload synthetic failure artifacts. Run optional benchmark work only when the manual boolean input is true; ordinary checks must not quietly skip functionality. Pin action versions to reviewed commit SHAs. Use ephemeral test config, dedicated test DB/storage, and generated test-only credentials. Redact logs, never upload real datasets/designs/token-bearing traces. No production deployment job is part of Phase 1 CI.

Set a bounded timeout (45 minutes for ordinary verification; up to 180 for the separately selected benchmark job). Do not cancel a user's active manual run automatically merely because another ref is pushed. Record how to run from Actions or `gh workflow run verify.yml --ref <branch>`; actual run is possible only after the workflow exists on the appropriate repository/default branch. If GitHub hosting is not yet configured, deliver and locally validate the workflow and document that a remote run remains pending.

Add a repository check that parses workflow YAML and asserts the event keys are exactly `workflow_dispatch`. This protects the user's explicit scheduling requirement; it does not run automatically on a push. Avoid YAML parsers that misinterpret `on` as a boolean without accounting for their schema.

### 14.3 Logs, health and operator procedures

Use built-in structured JSON logging with correlation IDs and safe machine codes. Record request duration/status, job IDs, lease changes, item counts, queue depth, render/import durations, cleanup counts, worker heartbeat and storage errors. Do not log passwords, cookies, reset/confirmation tokens, full filenames derived from row data, document JSON, cell values, SQL parameter contents or raw parser messages. Sanitize exception messages before including them in product-visible diagnostics. Disable EF sensitive-data logging.

Expose internal metrics through existing .NET Meter instruments and a restricted scrape/export path only if deployed tooling consumes it; no metrics dashboard/admin frontend requirement. Required measurements can initially be collected through structured logs, safe DB queries and health endpoints. Alert/runbook conditions: heartbeat older than 30 seconds, lease recovery exhausted, sustained queue age over 10 minutes, less than minimum free disk, repeated finalization/cleanup failures, DB unready. A 30-second stale heartbeat is an availability warning; recovery still waits the full lease expiry.

Create runbooks for configuration validation/restart, disabled registration, stuck-job inspection, safe cancellation/recovery, expired-file cleanup, quota reconciliation, font/renderer upgrades, SMTP failure, migration/rollback, backup/restore, account purge and low disk. Operational procedures use files, restricted process commands and read-only SQL; no web admin endpoints. A runbook must never advise editing immutable revisions, directly marking a job completed, or moving an unverified file into a public directory.

### 14.4 Retention, cleanup, backups and external testing

- Worker cleanup every 15 minutes uses DB/advisory locking so only one cleanup pass runs. It expires imports/artifacts, removes old orphan scratch safely, releases abandoned reservations, prunes eligible revisions and then unreferenced assets, and processes account purges. Mark metadata expired/deletion-pending before removing files. Deletion failures remain retryable.
- Skip active lease scratch. For orphan files require age greater than the applicable lease/import grace and no DB reference. Resolve/check absolute paths beneath the configured storage root before recursive removal; never build deletion commands from uploaded names.
- Persist short cleanup progress and counts; idempotent reruns are safe. Reconcile quota from authoritative metadata and reservations while holding the user quota lock. Do not delete a still-valid referenced file merely to make counters match.
- Initial backup target: nightly, RPO 24 hours, RTO 4 hours, 14-day backup retention. Store backups off-host with access controls and established encryption supplied by the backup/storage system; secrets remain outside source control. These are operating targets requiring a restore drill, not uptime promises.
- For a consistent simple Phase 1 backup, use a maintenance window: proxy serves maintenance response, stop API writes/worker/cleanup, wait for active bounded operations or fence them, then back up PostgreSQL, private assets/artifacts, key ring, manifests and required private config using restricted tooling. Resume and verify readiness. Document downtime rather than pretending unsynchronized DB/filesystem backups are consistent.
- Restore into an isolated fresh environment; run migrations as appropriate, reconcile file references/checksums, authenticate a test account, reopen a document/dataset and generate/download a new batch. Record timings and an actual backup identifier in the drill report. Expired artifacts need not become available again after restore.
- Before external testing, provide Farsi privacy/acceptable-use notices with accurate retention, account email, backup lag, and deletion limitations. Configure HTTPS, SMTP confirmation/recovery, resource limits, least-privilege credentials and a real contact route/address supplied through config. Do not invent legal/operator details.

## 15. Verification contracts

### 15.1 Test tools and fixtures

Backend: xUnit plus ASP.NET integration hosting against a real isolated PostgreSQL 17 database; no EF InMemory replacement for database behavior. TypeScript: Vitest for schema/renderer/editor command tests. Browser: Playwright for the real web/API stack, with pinned Chromium for rendering goldens and an additional supported browser for bidi/preview smoke checks. PDF checks use a pinned inspection/rasterization tool in the verification image (for example Poppler); document its redistribution/license obligations. Do not add a library merely to write one assertion if a current tool already does it.

Use deterministic synthetic accounts/designs/datasets. Every integration test gets a unique database/schema and temporary storage root. Test cleanup first verifies that the target is the dedicated test resource; never infer a production deletion target from a connection-string fallback. A test process refuses to run destructive reset commands against an unmarked database. Tests must not need production SMTP or real user content.

### 15.2 Required unit/contract coverage

- JSON Schema valid/invalid corpus passes in TS and C#; unknown fields/versions rejected.
- Unit conversion, affine composition/inverse/group/ungroup, paint order, center rotation, zoom-aware snapping, lock/visibility inheritance and property changes.
- Literal/variable segments, ID renaming/deletion, defaults/whitespace required rules, Unicode preservation, no recursive substitution, braces/HTML-looking values treated as text.
- Dataset header normalization, duplicate/empty headers, identifiers/leading zeros, rectangular paste, limits, selected-row indices, formula rejection and CSV export injection handling.
- Filename control characters, traversal, reserved names, Unicode, empty/colliding values and forced extensions.
- Batch/item state transitions, counts, retries, cancellation precedence and payload canonicalization.
- Farsi message-key coverage, API Problem Details examples, generated contract reproducibility, and manual-only CI triggers.

### 15.3 Required integration/security scenarios

1. Two users: attempts to access/mutate/copy another user's documents, revision IDs, assets, staged import assets, datasets, mappings, batch status/items and ZIPs all fail without leakage. Mix owned roots with foreign revision/asset IDs to test composite ownership boundaries.
2. Missing/bad CSRF on every mutation class; unauthenticated API returns JSON 401; session/password reset/restart key persistence; account-confirmation and enumeration-safe errors.
3. Simultaneous saves and lost-save responses: exactly one revision for a clientSaveId; stale ETag produces conflict; edits during a save remain dirty; rename/save serialization and two-tab conflict are visible.
4. Concurrent batch submissions with same key, different payload reuse, different keys under the active quota, queue full, stale revision IDs and changed config defaults. Exactly one admitted batch and reservation where required.
5. Two worker instances race a claim; expired lease is recovered; old worker cannot commit an item or artifact. Stop worker after item render before DB update, after DB success before ZIP, and after ZIP rename before publication. Resume without duplicate entries/count inflation.
6. Permanent row failure among successes; all fail; timeout/browser crash retry; canceled queued/running/last-item jobs; cancellation during finalization; disk full/artifact size cap/DB outage. Verify status, counts, manifest, reservation release and no half download.
7. Delete document/dataset/asset while active and after completion; delete account while rendering; expire ZIP during access; rerun retained snapshots; cleanup restart/orphan recovery. No dangling references, cross-owner quota effects or active-file deletion.
8. File signature spoofing, huge dimensions, ZIP traversal/bomb/duplicate paths, XML entities, SVG script/event/external reference, bad font reference, CSV injection and formula/macro workbooks. Verify browser/subprocess attempts cannot fetch an external canary URL.
9. Storage root traversal, restrictive static routing, no token/content leakage in logs, no production OpenAPI exposure, rate limits and startup validation of bad/mismatched config.

### 15.4 Required E2E journeys

- Landing action → signup/login → workspace; logout and returnTo safety; recovery when enabled.
- Blank bilingual design → all element types/variables/group editing → save/reopen → undo/redo → dataset direct entry → mapping → row preview → batch → ZIP verification.
- Editable layered PSD → import report acceptance → edit native text/layer → save/reopen → dataset CSV/XLSX → generated outputs. ORA/SVG/raster each have an independent import smoke journey.
- Multiple worksheets, invalid headers, missing required cells, leading-zero identifiers, clipboard paste, correction and successful retry without losing valid input.
- Reuse one design with two independent datasets; reopen generation after a design variable rename; rerun expired-artifact settings as an explicit new batch.
- Conflict/network/auth-expiry recovery, partial ZIP/canceled ZIP display, small-device workspace navigation, keyboard-only essential controls and Farsi screen-reader status/error summaries.

In 1G generate at least 100 distinct outputs for each PDF/PNG/JPEG, inspect ZIP names/counts/manifest and compare selected first/middle/last rows against their input and renderer fixtures. In 1H rerun the maximum 500-row benchmark and single maximum-size output test. A single repeated document copied 100 times does not satisfy personalization.

## 16. Milestone work breakdown for Luna

Task IDs are stable references for progress and review. Complete tasks in order within dependency constraints. Do not interpret a list as permission to skip a blocked prerequisite. A milestone report must link actual files/artifacts and exact commands/results; do not replace a failed integration test with a mock.

### 1A — Reproducible foundation

**Prerequisites:** authorization to implement milestone 1A; read source plan/specification; inspect working tree.

1. **A01:** Create `README.md`, `docs/PROGRESS.md`, `docs/DECISIONS.md`; record fixed scope, user overrides and the repository's actual starting state.
2. **A02:** Resolve supported exact SDK/runtime/tool/package versions, licenses and patch advisories; create pin/lock files and document prerequisites.
3. **A03:** Scaffold the web/API/Core/Infrastructure/Worker/test projects and references. No feature placeholder services or future-phase modules.
4. **A04:** Implement validated file configuration, capabilities contract and fake-free Development/private profile. Build invalid-config tests.
5. **A05:** Add PostgreSQL connection/EF context and an initial migration containing only presently needed foundation/Identity objects and WorkerHeartbeat; subsequent entities get feature migrations. Ensure an empty DB can migrate explicitly and the worker writes a real heartbeat. Add renderer/font/batch-specific readiness probes in their owning milestones rather than faking ready for unimplemented features.
6. **A06:** Add filesystem store skeleton with tested containment/atomic promote and isolated temp root; readiness includes storage checks.
7. **A07:** Add JSON Schema v1, generated TS types and valid/invalid bilingual fixture corpus. Implement C# and TS validation adapters with shared corpus.
8. **A08:** Establish `/api/v1`, Problem Details, no-store behavior, correlation IDs, OpenAPI export and generated client workflow.
9. **A09:** Configure single-origin local proxy, Compose PostgreSQL and full-service build skeleton; make web show a real API connectivity result in a development-only check, not a fabricated product screen.
10. **A10:** Create cross-platform scripts and locked install/build/lint/test/contract commands. API/worker startup must not require global tool installation.
11. **A11:** Create manual-only workflow and its trigger assertion. Validate workflow locally; run manually if hosting is available, otherwise record that external check as pending.
12. **A12:** Demonstrate clean checkout install → DB start → explicit migration → web/API/worker startup → health → unit/contract/integration check. Record commands, versions and output.

**Gate:** reproducible clean start, migration, real API/web communication, schema fixture agreement, valid configuration/health, passing local verification, manual workflow configuration. No remote-CI success claim without an actual run. Report and stop before 1B.

### 1B — Rendering and editor-interaction feasibility

**Dependency:** 1A accepted; no full editor implementation yet.

1. **B01:** Add exact document font files/manifests/licenses; establish supported weights/coverage and reference layouts.
2. **B02:** Implement the shared inline SVG/foreignObject renderer and isolated local harness with owned-asset resolver.
3. **B03:** Implement real worker-side PDF/PNG/JPEG capture and dimension inspection; no queue/UI required for the spike.
4. **B04:** Implement readiness/timeout/network isolation checks and a bounded file-output path.
5. **B05:** Build all section 6.3 fixtures and compare complete/text-region outputs, physical PDF sizes, transparency and selectable text.
6. **B06:** Build a minimal Moveable/Selecto interaction sandbox using our matrix tree; verify nested groups, ungroup, zoom, RTL isolation and React compatibility. It is experimental, not the production editor.
7. **B07:** Execute 1/100/500 per-format benchmarks, maximum-pixel test and concurrent API probe. Capture process-tree memory, not just .NET heap.
8. **B08:** Record ADR, actual tolerances, supported runtime/isolation, budgets, limitations and passing reference artifacts. Remove rejected experiments and retain useful fixtures/harness.

**Gate:** all output formats and mixed-language fixtures pass; measured budgets and library decision accepted. If blocked, stop and present evidence/alternative experiment before building 1D. Report and stop before 1C.

### 1C — Accounts, private resources and workspace

1. **C01:** Add Identity cookie auth, CSRF bootstrap, rate limiting, returnTo validation and private-mode/public-mode configuration checks.
2. **C02:** Implement account confirmation/recovery behind working SMTP configuration and Development sink; do not postpone the public-beta gate to a fake form.
3. **C03:** Add Document/Revision/Asset/reference/quota entities and constraints; explicit migrations. Implement ownership-scoped application services.
4. **C04:** Implement document create/list/read/rename/duplicate/soft-delete and concurrency/clientSaveId contract tests.
5. **C05:** Implement raster upload through the isolated image-normalization process contract, safe asset streaming and quota reservations. Also implement the strict asset-only SVG sanitizer from section 9 now so editor SVG assets are safe in 1D; accept the supported path/shape subset and reject live-text assets. Native SVG design/text conversion is added in 1E, reusing this sanitizer. No raw file-serving shortcut.
6. **C06:** Implement the minimal landing action, Farsi auth views, real workspace, new-document setup and account controls using the HTML handoff when available.
7. **C07:** Add a minimal document persistence client; editor richness waits for 1D. Wire real save states and unload protection.
8. **C08:** Implement real account/profile/password/deletion behavior plus basic deferred purge/orphan cleanup now; 1G expands it for batch pins/cancellation. Do not show a deletion success without actually disabling access and scheduling a runnable purge.
9. **C09:** Demonstrate cross-account denial for every newly available object/asset/revision path; recovery/logout/restart tests and document lifecycle.

**Gate:** two-account isolation, usable landing/auth/workspace, create/save/reopen/duplicate/delete, safe assets, no lost-response duplicate revisions, configured account recovery. Private recovery-disabled limitation must be explicit. Report and stop before 1D.

### 1D — Complete professional editor

1. **D01:** Build typed editor/session state and transaction history; keep renderer DOM and controls separate.
2. **D02:** Add text/image/rectangle/ellipse/line/SVG/group render paths and contextual properties with server-valid schema output.
3. **D03:** Add selection/multi-selection, manipulation adapter, numeric transforms and zoom/pan; unit test matrices before wiring pointer operations.
4. **D04:** Add layers/order/names/visibility/locking, group/ungroup with appearance rules, duplicate and deletion.
5. **D05:** Add page/selection alignment, distribution, guides and deterministic zoom-aware snapping.
6. **D06:** Implement plain-text/IME-safe editing, curated document fonts, text direction/wrapping/overflow and multiple structured variable tokens.
7. **D07:** Implement variable CRUD, token insertion/deletion, sample-value preview and Farsi message coverage.
8. **D08:** Wire serialized autosave, manual flush, network retry, lost-response deduplication, conflict/save-as-copy and session-expiry recovery.
9. **D09:** Add scoped shortcuts/help and non-drag alternatives; verify keyboard focus across tools, layers and properties.
10. **D10:** Execute bilingual scratch-design journey, save/reopen schema equivalence, undo/redo transaction cases and 100-element responsiveness measurement.

**Gate:** all source editor requirements usable with real persistence/shared renderer; mixed-language content survives save/reopen; conflict/IME/undo behavior tested; compare with approved mockup without prescribing a new visual design. Report and stop before 1E.

### 1E — Design imports

1. **E01:** Add durable DesignImport/session/report entities/endpoints with lease fencing, versioned commit and expiry.
2. **E02:** Extend the existing isolated design-importer CLI with safe two-pass ag-psd decoding and native-text conversion. Verify memory/time isolation and license/image build.
3. **E03:** Implement ORA ZIP/XML and bounded normalized raster layers/groups. Validate layer order against actual fixtures.
4. **E04:** Reuse the asset sanitizer from C05; add whole-document native SVG conversion or bounded vector fallback, the font-dependent-text policy, and raster document import. Do not create a second SVG security policy/parser.
5. **E05:** Add faithful-fallback detection/report codes; block unsupported content with no faithful fallback. Require explicit warning/flattened acknowledgement.
6. **E06:** Implement upload/progress/review/cancel/commit UI, private normalized preview reads and atomic new-document creation.
7. **E07:** Run malformed/security fixture suite plus PSD/ORA editable-layer and render-fidelity journeys. Test interruption, cancellation, staged-file cleanup and duplicate commit.
8. **E08:** Publish `docs/imports/SUPPORT.md` with actual supported examples, unsupported features, error meanings and fidelity evidence.

**Gate:** supported PSD text/raster and ORA raster layers remain editable; degraded features are acknowledged; SVG/raster render safely; malicious/oversized inputs fail within bounds; no silently flattened successful editable import. Report and stop before 1F.

### 1F — Independent datasets and mapping

1. **F01:** Add Dataset/Revision/DatasetImport models/migrations, ownership, ETags and clientSaveId behavior.
2. **F02:** Implement canonical table normalization/validation, blank CSV/XLSX templates and bounded parser inspection/selection/commit.
3. **F03:** Implement Farsi dataset list/create/editor, row virtualization, row/column actions, paste/keyboard/undo, save/conflict/recovery.
4. **F04:** Implement CSV delimiter/UTF-8 behavior and XLSX worksheet/string/numeric/formula/report policy with fixtures.
5. **F05:** Implement generation setup draft, mapping suggestions/confirmation/default-only, selected rows and authoritative validation API.
6. **F06:** Connect selected-row preview to the shared renderer and exact saved revisions. Explain blocking errors/default/clip warnings.
7. **F07:** Demonstrate template round-trip, Persian and zero-prefixed IDs, quoted/newline CSV, multi-sheet XLSX, correction paths and one design with two datasets.

**Gate:** independent reusable datasets, deterministic text preservation, explicit mapping/diagnostics, multiple row previews and conflict-safe save. There is no fake generation button pretending to create jobs before 1G. Report and stop before 1G.

### 1G — Durable generation, delivery and retention

1. **G01:** Add Batch/BatchSubmission/BatchItem/Artifact entities, constraints and lease fields/indexes; extend the existing worker heartbeat with generation health (do not recreate it). Use explicit migrations.
2. **G02:** Implement atomic submission validation/idempotency/admission/reservation and immutable snapshot access.
3. **G03:** Extend the import worker's established claim/heartbeat/fence machinery with batch-specific claim/recovery queries, release compatibility and bounded per-item rendering/retry. Reuse tested lease helpers without turning the two real job types into a speculative generic workflow engine.
4. **G04:** Implement safe filenames, streaming ZIP/manifest, size checks, lease-fenced atomic publication and authenticated download.
5. **G05:** Implement queued/running cancellation, partial/all-failed behavior, polling/status/items UI, expiry and explicit rerun setup.
6. **G06:** Implement cleanup/pruning/quota reconciliation and deferred account/resource purge without breaking pins.
7. **G07:** Run 100 distinct personalized rows per format and inspect actual contents; test duplicate submit, competing workers, every publication crash point, cross-user ZIP denial, partial errors and cancellation.
8. **G08:** Run configured 500-row/near-maximum-pixel/resource cap benchmarks; record API responsiveness and no unbounded memory growth.

**Gate:** durable complete/partial/canceled jobs reconcile counts and ZIPs, worker restart recovers, expired files are removed safely, no empty success artifacts, reruns are explicit. Report and stop before 1H.

### 1H — Release candidate hardening

1. **H01:** Execute full E2E/security/contract suites against a clean production-like Compose environment, including SMTP-enabled recovery and account deletion.
2. **H02:** Review every Farsi view/state against the separate brief and approved mockups; verify keyboard/IME/small-device non-editor flows, bidi, focus and meaningful failure recovery.
3. **H03:** Recheck rendering references/import fidelity and maximum resource budgets after all features are integrated; freeze actual supported limitations.
4. **H04:** Complete image/host hardening, explicit migrations, capabilities/config validation, logs/health/readiness, least privilege and secret/key persistence.
5. **H05:** Complete operations/retention/backup runbooks and perform an actual isolated restore drill within the recorded RTO target.
6. **H06:** Manually dispatch final verification if hosting is available; otherwise clearly report the unexecuted remote check. Confirm there are no push/PR/scheduled triggers.
7. **H07:** Provide configured Farsi privacy/acceptable-use notices and valid operational contact information before inviting external testers.
8. **H08:** Resolve critical/high defects and record medium/low limitations with reproducible cases. Produce the release checklist with evidence and request Phase 1 acceptance.

**Gate:** every requirement below has evidence; private beta/core release can be reviewed. No commercial launch or Phase 2 scaffolding.

## 17. Traceability and final acceptance

Use this list in `docs/PROGRESS.md`; each checked item must link a test/report or actual verification artifact.

- [ ] Source sections 1–3: full reusable design → independent data → private ZIP journey; later phases absent.
- [ ] Source section 4: independently runnable Next/API/Worker/PostgreSQL, one origin, generated contract, private storage.
- [ ] Source section 5: immutable revisions, stable variables, correct ownership/FKs, bounded single-page schema and pinned deletion.
- [ ] Source section 6: measured renderer spike, bilingual fidelity, fonts, exact dimensions, three formats, network isolation and budgets.
- [ ] Source section 7: all editing interactions, undo/redo, grouping/transforms, save conflict/recovery, accessible keyboard behavior.
- [ ] Source section 8: PSD/ORA/SVG/raster imports, actual editability, compatibility reports and untrusted-input limits.
- [ ] Source section 9: direct grid/paste, CSV/XLSX templates/import, preserved strings, mapping, diagnostics and row previews.
- [ ] Source section 10: authoritative durable submission, lease fencing, retries, cancellation, progress, partial manifest, atomic ZIP, expiry, explicit rerun.
- [ ] Source section 11: consistent API errors, pagination, auth, concurrency and generated client.
- [ ] Source section 12: secrets, CSRF, ownership, resource limits, health/logs, cleanup, account deletion, backup/restore and notices.
- [ ] Source sections 13–14: all milestone gates and real tests executed/documented; remaining external checks identified honestly.
- [ ] User requirement: product chrome and account emails are Farsi; editor/documents/datasets support Farsi+English without coordinate mirroring or data rewriting.
- [ ] User requirement: root landing contains the required start action and auth-aware navigation; no unrequested landing design/content scope.
- [ ] User requirement: no admin panel or operational-settings API; all operational behavior comes from validated config files.
- [ ] User requirement: CI has only manual workflow_dispatch, with no indirect automatic trigger.
- [ ] User requirement: frontend view/state brief and HTML mockups determine implementation together; no positions/sizes/colors/visual design imposed by this specification.

### 17.1 Required milestone handoff format

Update progress with: approved milestone and task IDs; completed real behavior; changed modules; migration IDs; configuration/contract changes; exact commands and exit/results; manual checks and artifact paths; measured resource/fidelity results; deviations and reason; blockers/known limitations; next milestone recommendation. Do not mark a task complete if it still depends on a mock service, an unexecuted command or unmeasured performance claim.

### 17.2 Decisions intentionally awaiting evidence

These are the remaining genuine unknowns, each with a responsible gate and a prescribed response:

- **Renderer/text/PDF and interaction compatibility — 1B:** selected baseline must pass; stop and propose a minimal replacement experiment if it fails.
- **Exact throughput/memory/diff tolerances — 1B, repeated 1G/1H:** measure on the reference host; explicitly document/approve changed budgets rather than hiding failures.
- **PSD/ORA fidelity and decoder isolation — 1E:** implement the support subset specified here, prove each conversion/fallback and reject unsupported unsafe cases. Do not promise general Photoshop compatibility.
- **Deployment-specific domain, SMTP credentials/contact, backup destination — 1H:** templates and validated private config are implemented in advance; actual private values must come from the operator. They are not guessed or committed.
- **HTML visual mockups — before implementing each frontend milestone:** the standalone brief is ready for the design agent. Component appearance follows the supplied HTML. Missing HTML blocks only appearance-dependent implementation/review; schema, API, renderer and domain tests can proceed within the approved milestone.

No other product/architecture choice is left for Luna to invent implicitly. For a newly discovered ambiguity, prefer a small reversible implementation consistent with these contracts, document the choice, and preserve all stated acceptance behavior. Material scope changes, destructive operations, paid dependencies and failed feasibility gates require escalation under the source plan.


