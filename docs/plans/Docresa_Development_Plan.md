# Docresa — Development Plan

**Revision:** 2.0 — Clean-slate redesign | **Date:** December 21, 2026

## 1. Product vision

Docresa is a professional web application for designing reusable documents and generating personalized documents in bulk. A user designs or imports a document, defines variables, supplies tabular data, and downloads a ZIP containing individually rendered documents. Certificates, invitations, tickets and similar static documents are examples, not separate product modules.

The commercial objective is a low-maintenance, self-service product with prepaid pay-as-you-go credits. Development must prioritize a reliable core before monetization or distribution. This document supersedes the previous implementation plan; do not carry over its features or architecture implicitly.

## 2. Roadmap and scope boundaries

| Phase | Objective | Completion gate |
|---|---|---|
| 1 — Core | Accounts, workspace, editor, imports, datasets, batch rendering, ZIP | End-to-end core works reliably without payment or distribution |
| 2 — Monetization | Prepaid credits, purchase, pricing and consumption | Secure, auditable charging before commercial launch |
| 3 — Distribution | Hosted document links, then optional provider-based delivery | Separate approved plan and abuse/privacy review |
| Future | Template marketplace, RSVP and interactive documents | Separate product validation and planning |

Only Phase 1 is authorized by this plan. Later phases are roadmap items, not implementation specifications. Do not create placeholder wallets, delivery adapters, public recipient routes, marketplace tables, RSVP events, or speculative service abstractions.

## 3. Phase 1: user journey

1. Register or sign in and open a personal workspace.
2. Create a blank document or import an existing design.
3. Edit the document, add variables, and save it.
4. Create a reusable dataset, download an empty CSV/XLSX template, import populated data, or enter data directly in the application.
5. Map columns to variables, validate rows, and preview personalized documents.
6. Select an output format and start a batch.
7. Observe progress and download a ZIP of the generated files.
8. Reuse the design with another dataset or rerun a previous batch explicitly.

No payment, public document link, messaging, recipient response, or marketplace is part of Phase 1. Authenticated ZIP downloads are not public distribution links.

## 4. Technical architecture

### 4.1 Stack

- Frontend: Next.js, React, TypeScript; editor runs in the browser.
- Backend: C#, ASP.NET Core on a supported .NET LTS release; REST API.
- Database: PostgreSQL, EF Core and Npgsql migrations.
- Repository: one monorepo with independent frontend and backend applications. pnpm for frontend dependencies and dotnet CLI for .NET. No Nx/Turborepo requirement.
- Rendering: browser preview and authoritative server-side rendering; final technology selected through the mandatory early rendering spike (section 6).
- Storage: private filesystem on a persistent volume initially, behind a narrow storage interface. PostgreSQL stores metadata, not large output blobs.
- Batch processing: one separate .NET worker process using durable PostgreSQL jobs. No Redis, broker, Kubernetes, or distributed rendering cluster required.
- API contract: OpenAPI with generated TypeScript client/types where practical; version the document JSON schema explicitly.

These are independently runnable components within one repository, not a requirement to adopt a monolithic deployment or microservice architecture.

```text
docresa/
  apps/web/                    # Next.js
  backend/Docresa.sln
  backend/src/Docresa.Api/
  backend/src/Docresa.Core/    # domain and application logic
  backend/src/Docresa.Infrastructure/
  backend/src/Docresa.Worker/
  backend/tests/
  packages/document-schema/   # versioned schema and fixtures
  packages/renderer/          # if shared browser renderer selected
  tests/e2e/
  infra/                       # local compose, deployment configuration
  docs/                        # decisions, progress, operations
```

Keep boundaries pragmatic. Add projects or packages only for real responsibilities. Use a single public origin with reverse-proxied `/api` initially to simplify authentication and deployment. The API and worker can run independently. Provide Docker Compose for local PostgreSQL and application services; support ordinary local development without containers for the web and .NET processes.

### 4.2 Responsibilities

Web: account UI, workspace, editor, data grid, preview, job progress and downloads. API: authentication, authorization, persistence, validation, imports, job creation and download authorization. Worker: snapshot loading, variable substitution, rendering, ZIP assembly, job state updates and cleanup. Database: ownership, metadata, revisions and durable job state. Storage: private uploaded assets and generated artifacts.

## 5. Core domain model

Use UUID identifiers, UTC timestamps, explicit ownership, foreign keys and database constraints. Avoid premature generic entity systems.

| Entity | Essential fields / purpose |
|---|---|
| User | Identity, email, password hash via ASP.NET Identity, account state |
| Document | Owner, title, current revision, timestamps |
| DocumentRevision | Document ID, revision number, schema version, immutable design JSON |
| Asset | Owner, storage key, media type, size, hash, dimensions where relevant |
| Dataset | Owner, optional source document, name, column definitions, current data revision |
| DatasetRevision | Immutable normalized rows and columns; bounded JSONB is acceptable initially |
| Batch | Owner, document revision, dataset revision, mapping, output options, requested count, status, counts, idempotency key, timestamps |
| BatchItem | Batch ID, row index, safe output name, status, error code |
| Artifact | Batch ID, private ZIP storage key, size, checksum, expiration |

A personal workspace is a user-scoped view, not a team/organization system. Datasets remain independent of documents; a mapping binds columns to variable IDs. Revisions used by active batches must remain immutable and accessible until processing and retention requirements are satisfied. Deletion must not break running jobs. Define cascade and cleanup behavior explicitly.

### Document schema

Start with a single-page document: width, height, unit, background, ordered elements, variable definitions, schema version. Element common fields: stable ID, type, name, position, dimensions, rotation, opacity, visibility, lock state and parent/group relationship. Supported types: text, image, rectangle, ellipse, line, group and bounded SVG asset. Text fields include font reference, size, weight, color, alignment, direction, line height and wrapping. Variables have stable IDs, unique keys, display labels, optional default and required flag. Initial variables are text substitutions; preserve literal text and multiple tokens in one text element. Never evaluate variable values as code or HTML. Store design coordinates consistently and define conversion to physical print units and raster DPI.

## 6. Rendering strategy — mandatory early decision

The renderer is a Phase 1 deliverable, not a future feature. Recommended baseline: a shared deterministic TypeScript document-to-SVG renderer, used by the browser preview and by a trusted headless Chromium process on the server, orchestrated by the .NET worker (for example via Playwright for .NET). Editor interaction overlays must not be included in exports. Use local bundled renderer assets, not a public editor URL. Compare this approach with a canvas-based editor/export pipeline only if the baseline fails requirements. Do not build two production renderers.

Before committing, implement a small spike with representative documents containing mixed Persian/English text, Arabic shaping, bidi, multiline text, embedded fonts, transparency, images, rotated elements and variables. Test PDF, PNG and JPEG output; physical PDF page size, raster dimensions, clipping, font embedding or equivalent reliable appearance, and preview/export fidelity. Measure runtime and peak memory for 1, 100 and 500 rows on a documented reference machine. Record results and select the simplest passing approach in an architecture decision record. Do not claim performance or visual parity before measuring it.

Use identical font files, layout rules, schema, substitution rules and assets for preview and export. Start with a curated licensed font set; custom font uploads may be added within Phase 1 only after validation and security checks. Wait for fonts and images to load before capture. Keep PDF text selectable where the chosen pipeline supports it; document limitations. PNG supports transparency; JPEG uses an explicit background and quality. No arbitrary HTML, remote scripts or network access in render jobs. Disable external requests and run browser processes with appropriate isolation, resource limits and sandboxing.

## 7. Editor requirements

The editor must feel like a professional design tool without becoming a Photoshop replacement. Use a central canvas, concise toolbar, layer panel and contextual properties panel. Control visual density, hierarchy and spacing; avoid oversized cards, excessive decoration and cramped panels. UI visual details remain with the implementation agent, subject to usability review.

### Required interactions

- Create document with common presets or custom dimensions; zoom, pan, fit to view.
- Add text, images and basic shapes; select, multi-select, move, resize, rotate, duplicate and delete.
- Layer ordering, naming, visibility, locking, grouping and ungrouping.
- Numeric position/size controls, alignment, distribution, snapping and guides.
- Text styling, wrapping, direction and alignment; predictable handling of overflow.
- Undo/redo for editing operations; keyboard shortcuts with visible discoverability.
- Variable insertion into text, variable management and sample-value preview.
- Save and autosave with dirty/saving/saved/error states; prevent stale revisions from silently overwriting newer edits.
- Clear empty states, validation errors, upload progress and recovery from failed saves.

Keep selection state and editor interaction history separate from the persistent document schema. Use accessible controls, keyboard focus and appropriate contrast. Desktop editing is the initial priority; account/workspace screens should remain usable on smaller devices. Full mobile editing is not required.

### Localization

Support Persian and English document text, mixed-direction content and RTL layout where relevant. Recommended baseline: English/Persian UI dictionaries and direction-aware components from the start, with no domain-specific configuration system. UI direction must not mirror document coordinates. Verify Persian digits, punctuation, joining and font fallback. Full Arabic UI translation and multi-domain administration are not part of this phase.

## 8. Design import and asset management

| Format | Phase 1 support contract |
|---|---|
| PSD | Import dimensions, layer order, supported raster layers, groups and simple text when reliably extractable |
| ORA (OpenRaster) | Import canvas, raster layers, supported groups, offsets, visibility and opacity |
| SVG | Import sanitized vector assets; convert supported simple shapes/text when reliable; otherwise preserve as a bounded vector element |
| PNG/JPEG | Import as editable image elements or document background |

Evaluate a maintained PSD parser (e.g. ag-psd) and ORA ZIP/XML parsing with real fixtures. These are candidates, not verified dependencies. A PSD import must produce a native editable document, not merely a screenshot when supported layers are available. Unsupported effects, masks, blend modes, adjustment layers, smart objects or text features may be rasterized only when a faithful composite is available. Otherwise warn clearly and allow cancellation; never silently claim fidelity. ORA raster layers are not automatically editable text. SVG does not imply a complete vector path editor. Preserve source appearance where feasible and present an import report identifying degraded or skipped features.

Validate signatures, dimensions, compressed and expanded sizes, layer counts and file types. Prevent archive traversal, ZIP bombs, XML external entities, SVG scripts, external references and unsafe embedded content. Treat imports as untrusted data. Store assets privately and use ownership checks for every asset reference. No PSD export, advanced photo manipulation, or arbitrary third-party design format compatibility.

## 9. Datasets and variable mapping

Provide a grid with add/delete rows, paste from spreadsheets, column headers, editing, validation feedback and basic navigation. Export a blank UTF-8 CSV and XLSX with one header per variable. Import CSV and XLSX, select a worksheet when needed, preview headers and rows, and allow explicit mapping. Preserve text identifiers, leading zeros where represented as text, Unicode and empty values. Do not execute spreadsheet formulas or macros; use safe cached values or report unsupported cells. Escape formula-like values when exporting spreadsheet content.

Validate missing required values, duplicate headers, unmapped variables, row count and field length. Distinguish warnings from blocking errors. Report row and column locations. Allow the user to preview several rows before submission. Data values are text in the initial release; no expression language, relational data joins or conditional layouts. Use stable variable IDs so renaming a display label does not corrupt existing mappings. Save datasets independently and snapshot the selected revision when generating.

## 10. Batch generation and ZIP delivery

The API is the only authority for starting final generation. It validates ownership, document and dataset revisions, mappings, format, quotas and row count. It creates a durable batch and returns a job ID; repeated requests with the same idempotency key must not create duplicate jobs. No credit logic yet.

Worker flow:

1. Atomically claim a queued job using PostgreSQL locking (e.g. SKIP LOCKED) and a lease/heartbeat.
2. Load immutable revisions and validate asset availability.
3. Process rows with bounded concurrency; substitute variables and render each document.
4. Record item status and sanitized error codes; update counts and progress.
5. Assemble a ZIP using safe unique filenames, streaming files rather than retaining the entire batch in memory.
6. Publish the artifact atomically and mark the batch complete, partially complete, failed or canceled.
7. Remove temporary files and recover expired leases safely after worker interruption.

Statuses: queued, running, completed, partially_completed, failed, canceled. Support bounded retries for transient errors; do not endlessly retry invalid documents. Cancellation is cooperative between items. For partial success, ZIP includes successful files and a manifest of failed row indices and error codes; do not expose sensitive row data in logs. If no documents succeed, do not publish an empty success artifact. A rerun creates a new explicit batch. Ensure final counters reconcile with item statuses and artifacts.

Output formats: PDF, PNG, JPEG; one file per data row. Filename pattern defaults to a safe row index and may use a sanitized mapped value, with collision handling. Download only through authenticated ownership-checked routes; stream ZIP and show expiration. No recipient-facing hosting or permanent public URLs.

## 11. API surface

Use `/api/v1`, consistent validation responses (Problem Details), pagination where needed, and generated API documentation. Exact DTOs may evolve during implementation; avoid endpoints for future phases.

| Area | Operations |
|---|---|
| Auth | register, login, logout, current user; account recovery before public beta |
| Documents | list, create, read, save revision, rename, duplicate, delete |
| Assets/imports | upload, inspect/import design, authorized asset read, remove unused assets |
| Datasets | list, create, edit/save revision, import, template export, validate mapping, delete |
| Batches | create, list, read status, cancel, download ZIP |

Prefer polling for job status initially; no WebSocket infrastructure needed. Use optimistic concurrency for saves. Enforce request size limits and server-side validation independent of frontend checks.

## 12. Security, privacy and operations

Use ASP.NET Core Identity with secure HttpOnly cookies, HTTPS, CSRF protection for mutations, rate limits and account enumeration safeguards. Use same-origin routing; restrict CORS if deployment differs. Enforce object-level ownership on every request and worker asset lookup. Use parameterized database access, safe error responses, secrets outside source control and least-privilege database/storage permissions. Public account recovery requires a transactional email mechanism; this is distinct from batch distribution. For local/private testing, recovery can be disabled explicitly until configured.

Initial configurable guardrails (proposed, tune after benchmarks): 500 rows per batch, 50 MB design upload, 100 layers, 25 MB image upload, 25 megapixels per image/output, one active batch per user, bounded worker concurrency, 24-hour ZIP retention. Add aggregate storage and expanded archive limits; reject oversized requests before costly processing. These are safety defaults, not commercial tiers.

Collect structured logs, correlation IDs, job durations, failure counts, queue depth, worker health, storage usage and API latency. Provide health/readiness endpoints and an operator runbook. No elaborate admin dashboard required for the core; use restricted operational tools and documented commands. Never log passwords, raw datasets, document contents or tokens. Provide user deletion and retention behavior, cleanup jobs, database and storage backups, and a tested restore procedure. Establish basic acceptable-use and privacy notices before external testing. Distribution-specific moderation, reporting, sender verification and provider compliance are deferred to Phase 3.

## 13. Phase 1 implementation sequence

Each milestone must be independently demonstrable. Complete tests, documentation and acceptance criteria before advancing. A failed gate blocks the next milestone; do not hide gaps behind mock UI or TODOs.

### 1A — Foundation

Initialize monorepo, Next.js and .NET projects, PostgreSQL, migrations, local configuration, CI, lint/typecheck/build/test commands and health endpoints. Establish schema versioning and shared fixtures.

**Gate:** clean checkout can be started using documented commands; CI passes; API and web communicate; migration and health checks work.

### 1B — Rendering feasibility

Implement section 6 spike and benchmark. Select editor interaction library and renderer based on fidelity, performance, license and maintainability. Define supported schema and fixture outputs. Remove rejected experimental code.

**Gate:** Persian/English fixture previews and PDF/PNG/JPEG outputs pass visual and dimension checks; performance measured; decision documented. No full editor development until this gate passes.

### 1C — Accounts and workspace

Implement authentication, ownership, document CRUD, private asset storage, revision persistence and workspace UI. Establish save concurrency and deletion behavior.

**Gate:** two users cannot access each other's resources; a document can be created, saved, reopened, duplicated and deleted; unauthorized API tests pass.

### 1D — Professional editor

Implement canvas, supported elements, layers, properties, text, keyboard controls, undo/redo, snapping, grouping, variables, autosave and localization foundations. Connect actual persistence and renderer.

**Gate:** user can design a bilingual document from scratch, save/reopen without loss, undo/redo edits, insert variables and preview sample values. Review visual density and interaction quality manually.

### 1E — Imports

Implement PSD, ORA, SVG and raster import with validation and compatibility reports. Add real-world fixtures and malformed-file tests.

**Gate:** supported PSD text/raster layers and ORA raster layers can be edited after import; unsupported features are reported; malicious and oversized files are rejected; imported documents save and render correctly.

### 1F — Data workflow

Implement independent datasets, CSV/XLSX template export and import, grid, mapping, validation and row preview.

**Gate:** exported templates round-trip; Persian text, leading-zero identifiers, quoted CSV fields, missing values and mapping errors are handled correctly; one document works with multiple datasets.

### 1G — Batch engine and downloads

Implement durable jobs, immutable snapshots, worker, progress, retries, cancellation, ZIP and authorized download. Add retention and cleanup.

**Gate:** generate 100 distinct personalized documents in each supported format; verify filenames, row correspondence and ZIP contents; restart worker mid-job and recover; test partial failures, cancellation, duplicate submission and cross-user download denial. Run configured maximum-size benchmark and record resource usage.

### 1H — Hardening and release candidate

Complete end-to-end tests, accessibility and UX review, import security checks, performance profiling, deployment, backups and restore. Resolve critical/high severity defects and document remaining limitations.

**Gate:** Phase 1 acceptance checklist passes on a clean environment. Private beta/core release is approved. No commercial launch until Phase 2 is planned and completed.

## 14. Test strategy and acceptance checklist

- Unit: schema validation, variable substitution, mapping, filenames, state transitions and import normalization.
- Integration: PostgreSQL migrations, authentication/authorization, revisions, job claiming, retry/recovery, artifact cleanup and storage isolation.
- Rendering: golden fixtures for Persian/English, mixed bidi, font fallback, long text, clipping, transparency, rotation and physical page dimensions. Compare rasterized PDF and preview with documented tolerances; manually review text shaping.
- End-to-end: register → create/import → edit → save → dataset import → map → preview → batch → ZIP → reopen and reuse.
- Security: cross-account access, CSRF, malformed files, archive traversal, SVG injection, resource exhaustion and unsafe filenames.
- Performance: measure editor responsiveness on a representative document and batch throughput/memory for 1/100/500 rows; agree quantitative budgets after the spike and verify against them. No unbounded memory growth or event-loop blocking that prevents normal API use.
- Release: reproducible deployment, migrations, backup/restore, cleanup, actionable error messages, no fake functionality, no unresolved critical/high defects.

## 15. Future phases — intentionally open

### Phase 2 — Monetization

Prepaid pay-as-you-go credits, transparent purchase and usage history, pricing by final generated document, and reliable charging/refund behavior. Design and preview remain free. Before commercial launch, define reservation/settlement rules for partial failures and retries, payment provider requirements, fraud controls and accounting. Reuse authoritative batch counts and idempotent creation boundary. No financial schema or provider selection is authorized now.

### Phase 3 — Distribution

First introduce private/unlisted recipient document hosting and per-document links with an approved access, retention, revocation and pricing model. Then consider batch SMS, email and WhatsApp integrations as separate increments. Assess provider policies, consent, spam prevention, sender identity, privacy, abuse reporting, illegal content and threats, and proportionate enforcement that distinguishes lawful expression from violence. Define operational responsibilities and costs before implementation. RSVP and interaction are not prerequisites.

### Future extensions

Template marketplace, paid templates and commissions; RSVP, attendance tracking and other interactive documents. Each requires a separate scope, business case and implementation plan. No speculative scaffolding now.

## 16. AI implementation agent operating rules

- Read this plan before each session. Implement only the currently approved milestone. Do not automatically proceed to the next milestone.
- Maintain `docs/PROGRESS.md` with milestone, completed tasks, tests and exact results, blockers, next actions and known limitations. Maintain `docs/DECISIONS.md` for consequential technical choices.
- Begin each session by inspecting repository state, migrations, tests and progress; do not recreate working subsystems or overwrite unrelated changes.
- Use small coherent changes, real implementations, versioned migrations and reproducible commands. Do not claim tests passed unless actually executed. Do not introduce mock functionality as a completed feature.
- At each gate report changed modules, commands/results, manual verification steps, deviations and remaining risks. Stop and request approval before starting the next milestone.
- If a requirement is ambiguous, choose the smallest reversible implementation consistent with the plan and record it; ask before material scope changes, destructive operations or paid dependencies.
- Keep dependency count low, check licenses, pin versions and document setup. Never commit secrets. No premature abstractions for future phases.

## 17. Decisions requiring validation

The agreed stack, scope and phase boundaries are fixed for this plan. The exact renderer and editor library, import fidelity, supported font set, benchmark budgets, operational quotas and deployment environment require evidence during Phase 1. The proposed single-page schema, text-only variables, private filesystem storage, UI localization baseline and numeric limits are simplifying recommendations rather than previously confirmed detailed requirements. Validate them at the relevant milestone. No implementation or benchmark has been performed as part of authoring this plan.
