# Docresa decision log

## DEC-0014 — Structured filename templates

- Date: 2026-12-30
- Status: active
- Source: [S0064](tracking/sessions/S0064.md)
- Decision: Store filename templates as literal text and document variable IDs in the batch output snapshot. Resolve variables through the same bindings used for rendering. Continue accepting the older filename column option for existing batches.
- Reason: Stable IDs preserve variable references across labels and allow reruns to reproduce the chosen filenames.
- Consequences: The API validates template length and referenced IDs. Output names retain the row suffix for uniqueness.

## DEC-0013 — Use existing WSL for Windows development imports

- Date: 2026-12-27
- Status: active
- Source: User authorized use of the existing Ubuntu 24 WSL installation in [S0019](tracking/sessions/S0019.md).
- Decision: Keep the Windows development web, API, Worker and database. Run bounded importer subprocesses in the configured Ubuntu WSL distribution using `prlimit` and `timeout`.
- Reason: This preserves the Linux resource limits without installing system-wide virtualization software.
- Consequences: WSL uses the local user's access to mounted drives and network. Use trusted test inputs locally. Production remains on Linux containers.
- Verification: [S0019](tracking/sessions/S0019.md) records CLI and real API/Worker import checks.

## DEC-0012 — Portable Windows development tools

- Date: 2026-12-27
- Status: active
- Source: Local setup request in [S0018](tracking/sessions/S0018.md).
- Decision: Support a portable Windows toolchain and loopback PostgreSQL for local development under the ignored `.local` directory.
- Reason: The machine lacked Docker and the pinned SDK. Portable tools allow local startup without system-wide installation.
- Consequences: Production Compose remains the deployment path. Local Poppler and Chromium are installed separately, and Windows raster parity needs review under ISS-0006.
- Affected files: `scripts/bootstrap-local-windows.ps1`, `scripts/local-windows.ps1`, `docs/runbooks/LOCAL-WINDOWS.md`.
- Verification: [S0018-C01](tracking/sessions/S0018.md#s0018-c01), [S0018-C02](tracking/sessions/S0018.md#s0018-c02), [S0018-C03](tracking/sessions/S0018.md#s0018-c03).

Read fixed product/technical choices in the [implementation specification](plans/Docresa_Phase_1_Implementation_Plan.md). This log records later consequential choices and deviations; it does not reopen fixed choices or replace feasibility evidence.

## DEC-0001 — Repository-local development tracking

- Date: 2026-12-21
- Status: active
- Source: User request to implement document-based development tracking and initiation/continuation prompts.
- Decision: Markdown milestone records, session evidence, issue/decision registers, repository-wide AGENTS instructions, and a dependency-free Node consistency checker.
- Reason: Luna can recover scope and exact next actions from the repository without relying on a previous chat or external service.
- Consequences: The implementation plan defines requirements; milestone files define execution state; session records supply evidence; the progress file summarizes current work. Only actual user messages grant implementation/gate authority.
- Evidence: [Tracking setup session](tracking/sessions/S0001.md).

## DEC-0002 — Refine direction A

- Date: 2026-12-21
- Status: active for design refinement
- Source: [S0003](tracking/sessions/S0003.md), user selected the first board and requested a more complete editor.
- Decision: Continue with the light petrol-blue direction and expand the editor controls against V08.
- Reason: The initial comparison did not show enough editing tools or contextual properties.
- Consequences: Design examples remain within the Phase 1 contract. Final HTML approval and application milestone authorization remain separate.

## DEC-0003 — Product name and app mark

- Date: 2026-12-21
- Status: active
- Source: [S0004](tracking/sessions/S0004.md), user-provided name and icon.
- Decision: Use the Persian name داک‎‌رسا and the supplied folded-document mark, traced as SVG. Match its colors to the selected teal theme.
- Consequences: Design chrome and favicon use [logo.svg](ui_design/logo.svg). Historical direction samples have matching color variants. No application milestone is authorized.

## DEC-0004 — Lock the Phase 1 frontend design

- Date: 2026-12-21
- Status: active
- Source and approval: [S0005](tracking/sessions/S0005.md), explicit user instruction to lock the selected gallery for frontend implementation and update documentation only.
- Decision: Direction A (مسیر الف), including the [selected gallery](ui_design/selected.html), [editor](ui_design/editor.html), [logo](ui_design/logo.svg) and [shared design handoff](ui_design/README.md), is the approved visual reference.
- Reason: Preserve the selected minimal teal design and the editor structure refined during the design sessions.
- Consequences: Use the approved appearance when frontend work is authorized. Required behavior and scope remain governed by the Phase 1 brief and implementation specification. The historical B/C comparisons are excluded. Milestone 1A remains unauthorized and pending.

  Status note: this describes the authorization state when S0005 was recorded. The user's instruction to read and act on [INITIATE.md](prompts/INITIATE.md) subsequently authorized milestone 1A only; see [S0006](tracking/sessions/S0006.md). This does not alter the visual design decision or authorize a later milestone.


## DEC-0006 — Keep TypeScript within the OpenAPI generator peer range

- Date: 2026-12-21
- Status: active
- Source: A08 exact tool compatibility review in [S0007](tracking/sessions/S0007.md).
- Decision: Pin TypeScript 5.9.3 in the web and document-schema workspaces while using `openapi-typescript` 7.13.0.
- Reason: The generator declares a TypeScript `^5.x` peer range. TypeScript 6.0.3 was outside that declared range even though it was accepted by the Next/ESLint toolchain.
- Consequences: Regenerate and typecheck both document schema types and REST client types after the downgrade; keep exact package pins and the workspace lock in sync.
- Evidence: [S0007-C21](tracking/sessions/S0007.md#s0007-c21), locked install and successful generator/typecheck checks.

## DEC-0007 — Keep one shared inline SVG and foreignObject renderer

- Date: 2026-12-22
- Status: active
- Source: 1B/B05–B08 experiments and [S0013](tracking/sessions/S0013.md).
- Decision: Retain the schema-v1 TypeScript renderer that builds inline SVG with trusted foreignObject XHTML text. Use it for browser preview and worker PNG/JPEG/PDF capture, with exact local font manifests and fail-closed cmap coverage. Keep Moveable/Selecto as the isolated interaction experiment with document matrices as authority.
- Reason: Current hosted Chromium tests pass the bilingual output, exact dimensions, selectable PDF text, raster comparison, owned assets, nested transforms, missing-glyph rejection, and interaction matrix/selection behavior. The measured 1/100/500 output stays within the existing 2-GiB process-tree RSS limit on the tested 16-GiB runner.
- Consequences: No second renderer, host font fallback or external font/assets are introduced. Limits and known deviations are recorded in [ADR-001](rendering/ADR-001-renderer.md). The 1B gate accepted this decision with the measured 16-GiB-host and API endpoint limitations recorded in ADR-001; no claim is made that an 8-GiB host or future document/job endpoints were measured.
- Evidence: [S0013-C04](tracking/sessions/S0013.md#s0013-c04); final review and gate evidence are recorded in [S0013-C09](tracking/sessions/S0013.md#s0013-c09), [S0013-C12](tracking/sessions/S0013.md#s0013-c12), and [S0013-C13](tracking/sessions/S0013.md#s0013-c13).

## New decision format

## DEC-0008 — Store the document version on each immutable revision

- Date: 2026-12-22
- Status: active
- Source: C04 retry/idempotency contract in section 8.3, implemented in [S0014-C07](tracking/sessions/S0014.md#s0014-c07).
- Decision: Persist the aggregate document version that a revision created, alongside its revision number.
- Reason: A repeated `clientSaveId` must return the original revision and its original ETag even after a later save or metadata mutation advances the aggregate.
- Consequences: Add a positive `DocumentVersion` column/check constraint through an explicit EF migration. Existing revisions receive version 1; newly saved revisions record the incremented aggregate version.
- Verification: Pending hosted migration and C04 integration verification.

## DEC-0009 — Trust forwarded headers only from the fixed private proxy

- Date: 2026-12-26
- Status: active
- Source: 1H/H04 production Compose CSRF failure in [S0017-C184](tracking/sessions/S0017.md#s0017-c184).
- Problem: TLS terminates at Nginx, while the API receives HTTP. Antiforgery's secure-cookie check requires the API to use the original HTTPS scheme.
- Considered options: Trust forwarded headers from every container/network peer; set a fixed proxy IP on a configurable private Compose subnet and trust only that address.
- Decision: Set a fixed proxy address on the private Compose network, pass that address to the API, and process forwarded scheme/client address headers only from that known proxy.
- Reason: The API needs the original HTTPS scheme for secure antiforgery cookies while keeping forwarded-header trust narrow.
- Consequences: Deployment operators must choose an unused private subnet and keep `DOCRESA_TRUSTED_PROXY_ADDRESS` inside it. The production runbook documents both values.
- Affected files: `backend/src/Docresa.Api/Program.cs`, `compose.production.yaml`, `docs/runbooks/PRODUCTION.md`.
- Verification: Production-like Compose passed CSRF bootstrap and key reuse after API restart in [S0017-C187](tracking/sessions/S0017.md#s0017-c187).

## DEC-0010 — Exercise production SMTP through an isolated authenticated TLS sink

- Date: 2026-12-26
- Status: active
- Source: 1H/H01 requirement for SMTP-enabled recovery and account deletion E2E.
- Problem: Existing account lifecycle integration tests replace `IAccountEmailSender` with an in-memory capturing sender, so they do not verify the production `SmtpClient` TLS/authentication path.
- Decision: Add a CI-only SMTP sink using pinned `smtp-server@3.15.0` (MIT-0) and an ephemeral self-signed certificate. Configure the production Compose API with registration/confirmation/recovery enabled, trust the ephemeral relay certificate only in that test, and assert delivered confirmation/recovery links, password invalidation and account deletion.
- Reason: Verify the production email transport and the user-facing recovery flow without sending messages to a real relay or using production credentials.
- Consequences: The test relay, credentials, certificate and message storage are ephemeral and removed by the workflow cleanup. They are not part of production Compose or deployment config.
- Affected files: `scripts/ci-smtp.Dockerfile`, `scripts/ci-smtp-server.cjs`, `scripts/ci-smtp/package.json`, `scripts/ci-smtp/package-lock.json`, `scripts/verify-production-smtp-e2e.mjs`, `.github/workflows/verify.yml`.
- Verification: Production Compose authenticated SMTP confirmation/recovery, password reset, account deletion and access denial passed in [S0017-C190](tracking/sessions/S0017.md#s0017-c190).

## DEC-0011 — Make Chromium sandbox use configurable for isolated workers

- Date: 2026-12-26
- Status: active
- Source: 1H/H04 production Compose render verification in [S0017](tracking/sessions/S0017.md).
- Problem: The confined production Compose Worker claimed one render item and kept it running indefinitely with Chromium sandboxing enabled, while its generation readiness heartbeat remained healthy. Both PDF and PNG smoke outputs reproduced the stall.
- Decision: Keep Chromium sandboxing enabled by default and allow an explicit Worker-only `DOCRESA_CHROMIUM_SANDBOX=false` setting for container hosts where the sandbox cannot run. Use that setting in the isolated CI Compose smoke, where the Worker remains non-root, read-only, capability-dropped, resource-limited and network-isolated.
- Reason: Some container runtimes do not support Chromium's setuid sandbox even when the helper is installed. The Worker container still supplies separate process, filesystem, network and resource boundaries for the browser.
- Consequences: Production deployments should retain the default unless a real rendered batch proves sandbox startup is unsupported on that host. Any override requires rechecking an actual batch and documenting the host-specific reason.
- Affected files: `backend/src/Docresa.Worker/Program.cs`, `backend/src/Docresa.Worker/Rendering/WorkerRenderCapture.cs`, `compose.production.yaml`, `.github/workflows/verify.yml`, `docs/runbooks/PRODUCTION.md`.
- Verification: Pending a successful production Compose render and restore drill.

## DEC-0005 — Build JsonSchema.Net from MIT source

- Date: 2026-12-21
- Status: active
- Source: A02 license review in [S0006](tracking/sessions/S0006.md) and the user's standing Phase 1 authorization in [S0007](tracking/sessions/S0007.md).
- Decision: Build JsonSchema.Net 9.7.3 from the upstream source commit `80d9275053255c705878c3a31468433ee3dd9a43`, with its same-repository JsonPointer dependency, instead of consuming the prebuilt NuGet binary.
- Reason: The source repository is MIT-licensed. The prebuilt NuGet binary contains `OSMFEULA.txt` with a maintenance fee threshold for revenue-generating users, while the agreement says source-built binaries are excluded.
- Consequences: Pin the upstream source commit, document submodule initialization, build via project reference, and preserve upstream license notices. Do not add a prebuilt `JsonSchema.Net` NuGet reference.
- Evidence: [S0007-C09](tracking/sessions/S0007.md#s0007-c09), solution build and source ProjectReference verification.

## DEC-0012 — Use a professional workspace for the editor

- Date: 2026-12-28
- Status: active
- Source: Explicit editor visual and interaction request in [S0024](tracking/sessions/S0024.md).
- Problem: The editor needs a compact workspace with direct manipulation and clear controls.
- Decision: Use a dark, fixed-viewport editor with independently scrolling panels, accessible icon controls, rulers, draggable guides and resize handles. Keep the existing document schema and persistence paths.
- Reason: The workspace supports precise editing while keeping the canvas visible. The requested editor direction supersedes the earlier editor mockup where they differ.
- Consequences: Other views retain the approved visual direction. The full H02 review remains open.
- Affected files: `apps/web/src/app/editor/`, `apps/web/src/app/workspace-client.tsx`, `apps/web/src/app/ui.css`.
- Verification: [S0024-C01](tracking/sessions/S0024.md#s0024-c01) and [S0024-C02](tracking/sessions/S0024.md#s0024-c02).

## DEC-0013 — Store styles on individual variable occurrences

- Date: 2026-12-28
- Status: active
- Source: Editor Modifications text editor card in [S0025](tracking/sessions/S0025.md).
- Problem: A variable can appear more than once in a text field with different formatting.
- Decision: Add optional color, font size and weight to each variable segment in the v1 document schema. Render these properties in the shared renderer and expose them in the editor.
- Reason: Each occurrence can inherit the surrounding text style or carry its own values while retaining the same variable binding.
- Consequences: Existing segments remain valid. Deploy the API, web and renderer together so every reader accepts the optional properties.
- Affected files: `packages/document-schema/v1/document.schema.json`, generated types, `packages/renderer/src/index.ts`, `apps/web/src/app/editor/rich-text-editor.tsx`.
- Verification: TypeScript checks recorded in [S0025-C14](tracking/sessions/S0025.md#s0025-c14). Browser interaction review remains part of H02.

## DEC-0014 — Share the application theme with the editor

- Date: 2026-12-28
- Status: active
- Source: App Modifications theme card in [S0035](tracking/sessions/S0035.md).
- Decision: Use a persisted light, dark or system preference for the application and editor. Place the selector in the application footer.
- Reason: A shared preference keeps the editing workspace consistent with the surrounding application and follows operating system changes when selected.
- Consequences: Document paper and element colors remain unchanged. The editor has no separate theme selector.
- Affected files: `apps/web/src/app/layout.tsx`, `theme-toggle.tsx`, `ui.css` and `editor/editor.module.css`.
- Verification: [S0035-C02](tracking/sessions/S0035.md#s0035-c02--shared-theme).

## DEC-0015 — Use a full-width workspace dashboard

- Date: 2026-12-30
- Status: active
- Source: User request in [S0042](tracking/sessions/S0042.md).
- Problem: The centered workspace frame limits the space available for document and dataset work.
- Decision: Use the full viewport width with a collapsible right navigation rail. Save the rail preference and default to icons on small screens.
- Reason: The workspace gains horizontal room while navigation remains available.
- Consequences: The shared workspace shell changes across workspace routes. The editor retains its separate layout.
- Affected files: `apps/web/src/app/components.tsx`, `apps/web/src/app/ui.css`.
- Verification: [S0042-C01](tracking/sessions/S0042.md#s0042-c01) and [S0042-C02](tracking/sessions/S0042.md#s0042-c02).

## DEC-0016 — Use a document gallery

- Date: 2026-12-30
- Status: active
- Source: User reference and request in [S0043](tracking/sessions/S0043.md).
- Decision: Show a blank A4 template tile and import action above a responsive gallery of saved documents. Render previews with the existing shared renderer.
- Reason: Visual previews help identify designs and leave room for a future template collection.
- Consequences: Visible previews request document details lazily. Existing search, pagination and document actions remain available.
- Affected files: `apps/web/src/app/workspace-client.tsx`, `document-thumbnail.tsx`, `ui.css`.
- Verification: [S0043-C02](tracking/sessions/S0043.md#s0043-c02).

## DEC-0017 — Remove guided certificate creation

- Date: 2026-12-30
- Status: active
- Source: Explicit user request in [S0050](tracking/sessions/S0050.md).
- Decision: Remove the first-certificate guide and its entry points. Keep the regular document editor and generation flows.
- Reason: The user wants the workspace free of the guided creation section and flow.
- Consequences: The former guide route returns 404. Imports continue to the editor or generation setup.
- Affected files: `workspace-client.tsx`, `design-import-page.tsx`, `dataset-import-page.tsx`, the removed guide route and component.
- Verification: [S0050-C01](tracking/sessions/S0050.md#s0050-c01) and [S0050-C02](tracking/sessions/S0050.md#s0050-c02).

## DEC-0018 — Bundle the editable template catalog

- Date: 2026-12-30
- Status: active
- Source: User request in [S0053](tracking/sessions/S0053.md).
- Decision: Bundle original document designs from `config/document-templates.json` into the API. Search and page the catalog on the server. Create a validated, independently owned document from the selected catalog ID in one transaction.
- Reason: The catalog stays separate from user documents and uses the existing revision, validation and quota rules.
- Consequences: Catalog changes require regenerating the JSON and rebuilding the API. The AI tile remains a static placeholder.
- Affected files: `config/document-templates.json`, `DocumentTemplateCatalog.cs`, `DocumentsController.cs`, `template-marketplace.tsx`.
- Verification: [S0053-C01](tracking/sessions/S0053.md#s0053-c01) and [S0053-C02](tracking/sessions/S0053.md#s0053-c02).

## DEC-0019 — Draw template artwork with editable shapes

- Date: 2026-12-30
- Status: active
- Source: User request in [S0054](tracking/sessions/S0054.md).
- Decision: Build ornamental artwork from existing document shapes and preserve shipped catalog IDs.
- Reason: Users can edit the artwork in the existing editor and copy templates without external image assets.
- Consequences: The generator produces larger designs. Rebuild the API after regenerating the embedded catalog.
- Affected files: `scripts/generate-document-templates.cjs`, `config/document-templates.json`.
- Verification: [S0054-C01](tracking/sessions/S0054.md#s0054-c01) and [S0054-C02](tracking/sessions/S0054.md#s0054-c02).

## DEC-0020 — Use a fullscreen generation wizard

- Date: 2026-12-30
- Status: active
- Source: User request in [S0055](tracking/sessions/S0055.md).
- Decision: Present document review, configuration and batch progress in a fullscreen flow. Reuse existing validation, revision and batch APIs.
- Reason: Keep the user's attention on the active generation steps while preserving server-side validation and idempotent submission.
- Consequences: Document selection opens the wizard. Editing remains available from the preview. Progress is refreshed by polling.
- Affected files: `generation-client.tsx`, `generation-wizard.tsx`, `generation-progress.tsx`.
- Verification: [S0055-C01](tracking/sessions/S0055.md#s0055-c01) and [S0055-C02](tracking/sessions/S0055.md#s0055-c02).

## DEC-0021 — Separate the wizard canvas and settings panel

- Date: 2026-12-30
- Status: active
- Source: User request in [S0060](tracking/sessions/S0060.md).
- Decision: Use a shared full-height preview workspace and independently scrolling settings panel for steps 2 and 3. Stack them on narrow screens.
- Reason: Keep the document visible while adjusting settings and keep navigation within reach.
- Consequences: The panel can overlap the preview area at constrained desktop widths. Touch devices expose the edit action without hover.
- Affected files: `generation-wizard.tsx`, `generation-client.tsx`, `ui.css`.
- Verification: [S0060-C01](tracking/sessions/S0060.md#s0060-c01).

Append the next unused decision ID for subsequent decisions. Include date, active/superseded status, originating task/session, problem, considered options when material, decision, reason, consequences, affected contracts/files, verification and approval evidence when required. Reference existing plan decisions rather than duplicating them. Supersede with a new entry and cross-link; do not erase history.

An agent can record a small reversible implementation choice within authorized scope. Material scope changes, paid dependencies, destructive actions and failed feasibility gates follow the source plan's approval rules. A self-authored decision entry does not supply that approval.
