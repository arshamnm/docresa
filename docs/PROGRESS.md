# Docresa development progress

- Workflow state: in_progress
- Active milestone: 1H
- Next milestone: none
- Last session: [S0073](tracking/sessions/S0073.md)

## Current reality

[S0073](tracking/sessions/S0073.md) defaults new editor variables to required and preserves existing settings. Web and mocked Chromium checks passed. Continue the deferred H02 review.

[S0072](tracking/sessions/S0072.md) replaces the step 3 confirmation checkbox with a toggle button. Web and mocked Chromium checks passed. Continue the deferred H02 review.

[S0071](tracking/sessions/S0071.md) aligns step 3 variable connections into three columns with a narrow-panel layout. Web and mocked Chromium checks passed. Continue the deferred H02 review.

[S0070](tracking/sessions/S0070.md) moves dataset row selection to wizard step 2 and adds searchable selection, a paginated table and bulk controls. Web and mocked Chromium checks passed. Continue the deferred H02 review.

[S0069](tracking/sessions/S0069.md) adds confirmed dataset deletion to the list and editor, with autosave protection and version conflict handling. Focused web and Chromium checks passed. Continue the deferred H02 review.

[S0068](tracking/sessions/S0068.md) standardizes template and recent-document card dimensions and contains previews without cropping. Web, mixed-size gallery, marketplace and compact-layout checks passed. Continue the deferred H02 review.

[S0067](tracking/sessions/S0067.md) changes the recent-document menu to «ویرایش» and closes it on outside clicks, focus departure or Escape. Focused web and Chromium checks passed. Continue the deferred H02 review.

[S0066](tracking/sessions/S0066.md) aligns output titles on the right with their controls on the left. Web and Chromium checks passed, including the narrow DPI row. Continue the deferred H02 review.

[S0065](tracking/sessions/S0065.md) refines output controls with compact centered theme-colored groups, styled filename variables and a native JPEG color picker. Focused web and Chromium checks passed. Continue the deferred H02 review.

[S0064](tracking/sessions/S0064.md) adds segmented output formats and an editable filename template with variable chips. Focused web, Chromium and PostgreSQL integration checks passed. H02 remains in progress. Restart the local API to load the new contract, then continue the deferred H02 review.

[S0063](tracking/sessions/S0063.md) lightens the wizard canvas in light theme. Theme and workflow checks passed.

[S0062](tracking/sessions/S0062.md) fits rotated previews inside the visible canvas with space around them. Portrait and landscape bounds passed Chromium checks.

[S0061](tracking/sessions/S0061.md) widens the wizard panel, rotates previews and removes normal step 3 captions. Focused checks passed.

[S0060](tracking/sessions/S0060.md) places the wizard previews beside a full-height settings panel with bottom navigation. Desktop and narrow-screen Chromium checks passed.

[S0059](tracking/sessions/S0059.md) previews the longest selected row automatically. The four App Modifications changes have focused browser and web checks.

[S0058](tracking/sessions/S0058.md) adds a persistent configuration continuation action with validation.

[S0057](tracking/sessions/S0057.md) renames the final wizard step to «پردازش».

[S0056](tracking/sessions/S0056.md) updates the generation wizard's data step label.

[S0055](tracking/sessions/S0055.md) adds the fullscreen generation wizard and live batch progress view. Typecheck, lint and mocked Chromium workflow checks passed. Next, verify a real batch with the API and worker.

[S0054](tracking/sessions/S0054.md) adds illustrated, editable certificates, awards, invitations and tickets to the 29-design catalog. Focused schema and Chromium checks passed. Rebuild the API to load the updated catalog.

[S0053](tracking/sessions/S0053.md) adds the searchable, incrementally loaded template marketplace and validated document copies. Focused API, browser and web checks passed.

[S0052](tracking/sessions/S0052.md) adds a non-interactive AI creation tile beside the blank document tile. Browser and web checks passed.

[S0051](tracking/sessions/S0051.md) shortens and centers the empty documents message. Chromium and web checks passed.

[S0050](tracking/sessions/S0050.md) removes guided certificate creation and its workspace section. Browser and web checks passed.

[S0049](tracking/sessions/S0049.md) records the dashboard checkpoint and the instruction to commit each future requested change separately.

[S0048](tracking/sessions/S0048.md) reduces recent preview sizes. Chromium confirmed seven cards fit one row at 1366 × 768 without scrolling.

[S0047](tracking/sessions/S0047.md) removes preview gutters by matching each card preview to its document proportions. Chromium verified the rendered page edges.

[S0046](tracking/sessions/S0046.md) enlarges the blank template tile and centers the larger recent-document previews. Focused Chromium and web checks passed.

[S0045](tracking/sessions/S0045.md) compacts the documents gallery and moves search into the recent-documents heading row. Chromium confirmed one row fits at 1366 × 768.

[S0044](tracking/sessions/S0044.md) confines dashboard content scrolling to its pane. Chromium confirmed that the header, right navigation and footer stay in place on desktop and mobile.

[S0043](tracking/sessions/S0043.md) adds the blank A4 template tile and recent-document gallery with rendered previews. Focused Chromium and web checks passed. H02 remains in progress.

[S0042](tracking/sessions/S0042.md) makes the workspace full width and adds a collapsible right navigation rail. Focused Chromium, TypeScript and lint checks passed. H02 remains in progress.

[S0041](tracking/sessions/S0041.md) updates the editor toolbar to use preview and save icons and gives generation the wider primary treatment. Web checks passed. H02 remains in progress.

[S0040](tracking/sessions/S0040.md) committed QA-01 through QA-19 separately and moved them to Review. QA-20 remains Doing. Its study protocol, synthetic fixtures and archive checker are ready. H02 remains in progress.

Next, run the [participant study](qa/S0040/QA-20-study.md) with five beginners and five experienced users. Record observations and inspect outputs before moving QA-20 to Review. See ISS-0014.

[S0039](tracking/sessions/S0039.md) records the [local QA report](QA_REPORT.md). Immediate navigation can lose dataset edits and wide grids misalign headings and values. See ISS-0011 through ISS-0013. No application or gate state changed.

[S0038](tracking/sessions/S0038.md) adds the [Farsi end-user manual](USER_MANUAL.md). Application and milestone states are unchanged.

[S0037](tracking/sessions/S0037.md) corrects the worker’s variable-ID mapping. PDF, PNG and JPEG regression checks passed. The running local worker still needs a rebuild and restart.

[S0036](tracking/sessions/S0036.md) adds the editor preview modal with default values and key fallback. Web checks and focused Chromium verification passed. H02 remains in progress.

[S0035](tracking/sessions/S0035.md) implements the five App Modifications cards in separate commits. Focused web checks passed. The cards are ready for user review.

[S0035](tracking/sessions/S0035.md) leaves H02 in progress.

[S0034](tracking/sessions/S0034.md) corrects live resize previews to update element geometry without distorting text. Focused Chromium and web checks passed.

[S0033](tracking/sessions/S0033.md) centers the editor title and adds inline renaming. Browser checks used mocked API responses.

[S0032](tracking/sessions/S0032.md) adds Shift axis locking to element and spline drags. Focused Chromium checks, tests, typecheck and lint passed.

[S0031](tracking/sessions/S0031.md) adds mirrored spline tangents, visible point deletion and a horizontal two-point default. Spline resize bounds are hidden.

Four editor cards covering page clipping, triangles, borders and splines were handled individually. [S0030](tracking/sessions/S0030.md) records the checks. The broader H02 review remains open.

Four further editor cards were handled individually under H02. [S0026](tracking/sessions/S0026.md) records the SVG, layer and text editor corrections and focused checks. Interactive review remains open.

[S0027](tracking/sessions/S0027.md) keeps variable popup styles out of the text editor token appearance. Focused tests and typecheck passed.

[S0028](tracking/sessions/S0028.md) adds the rectangle radius control. Web typecheck passed.

[S0029](tracking/sessions/S0029.md) adds centered and proportional resize modifiers. Geometry tests, typecheck and lint passed.

The 14 editor modification cards were implemented in separate commits under H02. [S0025](tracking/sessions/S0025.md) records the changes and static checks. The broader interactive review remains open.

The editor workspace redesign and direct-manipulation controls passed focused browser and workspace checks in [S0024](tracking/sessions/S0024.md). H02 remains in progress for the broader review.

The five Docresa Trello interface issues were addressed individually under H02. [S0022](tracking/sessions/S0022.md) records the focused checks. [S0023](tracking/sessions/S0023.md) corrects the dataset name field styling. The full H02 review remains in progress.

Use `.\run-local.bat` from Windows PowerShell or Command Prompt. It prepares and starts the local services and stops the repository's PostgreSQL instance on Ctrl+C. [S0021](tracking/sessions/S0021.md) records readiness and shutdown checks. CMD may ask for Y to close the batch job after shutdown.

S0020 corrected the missing dataset import/template, editor-to-generation and batch submission/download UI paths. The headed local browser journey and default full Verify passed in [S0020-C04](tracking/sessions/S0020.md#s0020-c04) and [S0020-C05](tracking/sessions/S0020.md#s0020-c05). The focused visual comparison does not complete H02. Release acceptance remains pending.

The verified fixes were committed locally on `v0.9`. Automatic approval review blocked publication to `github.com/arshamnm/docresa` pending explicit destination authorization. See [S0020-C07](tracking/sessions/S0020.md#s0020-c07).

The local Windows services use Ubuntu-24.04 WSL for resource-limited imports. [S0019](tracking/sessions/S0019.md) passed six Linux importer tests, real raster upload and PSD/PNG Worker previews, and the default full local Verify. Start with `.\run-local.bat`.

Windows local setup uses portable pinned runtimes, PostgreSQL and Poppler under `.local`. [S0018](tracking/sessions/S0018.md) records startup and three-format browser export. The Windows raster golden comparison exceeded tolerance ([ISS-0006](tracking/ISSUES.md#iss-0006--windows-raster-comparison-exceeds-reference-tolerance)). WSL resolves local imports ([ISS-0007](tracking/ISSUES.md#iss-0007--native-windows-import-isolation-is-unavailable)). Production target-host and release reviews remain outstanding.

The user authorized continuing Phase 1 milestones 1A–1H, requested commits and pushes at appropriate checkpoints, and explicitly postponed reviews until after Phase 1 implementation. Milestones 1A–1C are accepted. 1D D01–D10 are verified and review-deferred; 1D-G05 remains blocked for the approved HTML comparison. 1E E01–E08 implementation tasks are verified and the milestone is review-deferred, not accepted. Hosted Verify [S0017-C105](tracking/sessions/S0017.md#s0017-c105) passed import worker, expired-lease recovery, ORA/PSD/PNG/SVG journeys, exact bounded raster pixel checks, cancellation and quota cleanup. 1E gate checks remain `not_run`; broad customer-file/multi-layer composited fidelity and forced live worker termination remain open for the deferred review. In 1F, F01–F07 are verified and the milestone is review-deferred with gate checks `not_run`. Full Verify [S0017-C120](tracking/sessions/S0017.md#s0017-c120) passed CSV/XLSX template round-trip, multi-dataset validation, saved-revision shared-renderer preview, 31 integration tests, 45 unit tests, web and renderer checks, workflow assertion and importer image smoke. In 1G, G01–G06 are verified through [S0017-C155](tracking/sessions/S0017.md#s0017-c155). G08 passed the serialized 500-row/near-pixel benchmark in [S0017-C160](tracking/sessions/S0017.md#s0017-c160): 500 unique outputs per format, max accepted/rejected pixel checks, peak RSS 1,295,388 KiB, scratch 7,687,553 bytes and API p95 3.21 ms. G07 is implementation-verified through [S0017-C166](tracking/sessions/S0017.md#s0017-c166); publication failures and worker interruption recovered without stale commits. The corrected benchmark and first/middle/last output inspection passed in [S0017-C164](tracking/sessions/S0017.md#s0017-c164). All 1G gate checks remain `not_run` for deferred review. 1H is active. Production-like Compose [S0017-C190](tracking/sessions/S0017.md#s0017-c190) passed full verification, distinct migration/runtime DB roles, in-container migration, API readiness, TLS proxy, Farsi routes, Worker generation health, CSRF bootstrap, authenticated SMTP confirmation/recovery, password reset, old-password rejection, authenticated account deletion and protected key persistence after API restart; [ISS-0004](tracking/ISSUES.md#iss-0004--production-csrf-bootstrap-fails-with-invalidoperationexception) is resolved. Runs [S0017-C191](tracking/sessions/S0017.md#s0017-c191) through [S0017-C194](tracking/sessions/S0017.md#s0017-c194) show the Worker accepted the production Compose PNG batch but kept its item running for 180 seconds with a healthy generation heartbeat, including when the isolated CI Worker had Chromium sandboxing disabled. Added scoped batch and Playwright stage logs, and failure cleanup now extracts those markers from five minutes of Worker logs. [S0017-C195](tracking/sessions/S0017.md#s0017-c195) stopped before this check because an integration test expected `running` but observed `canceled` and `partially_completed`; [S0017-C196](tracking/sessions/S0017.md#s0017-c196) through [S0017-C198](tracking/sessions/S0017.md#s0017-c198) again had no capture markers despite runtime settings being present. [S0017-C199](tracking/sessions/S0017.md#s0017-c199) corrected the deployed marker check for UTF-16LE .NET strings. [S0017-C200](tracking/sessions/S0017.md#s0017-c200) confirmed the diagnostic marker is present in the Worker DLL and the claimed item attempt is persisted, but stderr and Information-level stage traces are absent from collected logs; opt-in traces used warning-level Worker logger calls in [S0017-C201](tracking/sessions/S0017.md#s0017-c201), but those events also stayed absent; the `/tmp` diagnostic file was empty in [S0017-C202](tracking/sessions/S0017.md#s0017-c202) despite the persisted item attempt, [S0017-C203](tracking/sessions/S0017.md#s0017-c203) confirms `BeginItemAsync` returned but the trace stopped before the following capture marker; [S0017-C204](tracking/sessions/S0017.md#s0017-c204) confirms the capture call is entered, while the first internal render-capture marker is missing; [S0017-C205](tracking/sessions/S0017.md#s0017-c205) isolated the stall to `Playwright.CreateAsync()`. [S0017-C206](tracking/sessions/S0017.md#s0017-c206) found the packaged Playwright Node executable was missing `libatomic.so.1`; `libatomic1` is included in the Worker runtime image. [S0017-C207](tracking/sessions/S0017.md#s0017-c207) confirms production Compose rendered and downloaded the PNG ZIP; the source backup and restore stack succeeded, then the restore smoke hit a stale post-login CSRF token, corrected in [S0017-C208](tracking/sessions/S0017.md#s0017-c208). [S0017-C209](tracking/sessions/S0017.md#s0017-c209) confirms restored generation/download passed in 16s; final key persistence checks now target the restored stack. Target-host and real backup-destination evidence remain outstanding. H01 and H03 implementation evidence is complete. H04 has a completed synthetic rendered batch but still needs target-host evidence; H05's isolated restore and post-restore generation/download passed; [S0017-C213](tracking/sessions/S0017.md#s0017-c213) passed clean manual Verify, source and restored Compose PNG generation/download, a 17-second isolated restore, and restored Data Protection key persistence after API restart. Target-host and operator-provided off-host backup/contact settings remain outstanding. H07 has Farsi notice drafts but needs operator-supplied contact and real backup destination values. H02/H08 reviews remain deferred. All gate checks remain `not_run` pending remaining implementation evidence and the deferred review.

## Start and resume

Read the [tracking workflow](tracking/README.md). The standing user authorization through 1A–1H is recorded in [S0007](tracking/sessions/S0007.md#authorization). The current review-deferral instruction is recorded in [S0017](tracking/sessions/S0017.md#phase-1-review-deferral). During an already authorized milestone, use [CONTINUE.md](prompts/CONTINUE.md). Gate acceptance and successor authorization use [ACCEPT_AND_ADVANCE.md](prompts/ACCEPT_AND_ADVANCE.md).

## Milestone records

- [1A — Foundation](tracking/milestones/1A.md)
- [1B — Rendering feasibility](tracking/milestones/1B.md)
- [1C — Accounts and workspace](tracking/milestones/1C.md)
- [1D — Editor](tracking/milestones/1D.md)
- [1E — Imports](tracking/milestones/1E.md)
- [1F — Datasets and mapping](tracking/milestones/1F.md)
- [1G — Batches and downloads](tracking/milestones/1G.md)
- [1H — Release candidate](tracking/milestones/1H.md)

Task and gate statuses are authoritative in those records. This file is the current summary; do not maintain a second task checklist here.

## Evidence, blockers and limitations

- Session evidence: [S0017 — current import and phase continuation](tracking/sessions/S0017.md), with prior checks in [S0012](tracking/sessions/S0012.md), [S0010](tracking/sessions/S0010.md), [S0009](tracking/sessions/S0009.md), [S0008](tracking/sessions/S0008.md) and [S0007](tracking/sessions/S0007.md).
- Tracker validation checks document consistency only; it does not execute application tests, verify screenshots, or authenticate human approvals.
- Open defects/blockers: [issue register](tracking/ISSUES.md); ISS-0001 is resolved.
- Rendering, import fidelity, performance and deployment evidence remain subject to their milestone gate checks; deferred reviews remain due after 1H.
- Direction A (مسیر الف) is locked as the approved Phase 1 frontend visual design in [S0005](tracking/sessions/S0005.md). Use the [selected gallery](ui_design/selected.html), [editor](ui_design/editor.html) and [design handoff](ui_design/README.md) as implementation references.

## Exact next action

Continue the deferred H02 frontend review using the wizard changes verified in [S0070](tracking/sessions/S0070.md).

Continue the next authorized dashboard change. H02 remains in progress.

Review the smaller previews in the next authorized UI iteration.

Review the document preview edges in the next authorized UI iteration.

Review the document cards in the next authorized UI iteration.

Review the compact documents layout in the next authorized UI iteration.

Review the fixed dashboard shell and independent content scrolling in the next authorized UI iteration.

Review the document gallery and template tile in the next authorized UI iteration.

Review the full-width workspace and right navigation rail during the next authorized UI flow iteration. Continue the outstanding H02 review described below.

Review [QA findings 01–02](QA_REPORT.md#1-issues) first. For an authorized fix, reproduce immediate navigation in `apps/web/src/app/dataset-client.tsx` and wide-table scrolling in `apps/web/src/app/ui.css`, then retest against the report’s pass conditions.

Review the new editor preview modal. Finish H02's full Farsi view/state, keyboard, bidi and native IME review against `docs/plans/Docresa_Phase_1_Frontend_Brief.md` and `docs/ui_design/`. Use `.\run-local.bat` and `node scripts/smoke-release-ui.cjs` with the local browser cache. Obtain the actual target host, operational contact and off-host backup destination from the operator for H04/H07, then verify deployment, backup and notices there. Complete H08 and the deferred gate reports only after the required evidence exists.

## Phase 1 final acceptance

The section 17 checklist is prepared for review. Boxes remain unchecked until the complete requirement has been reviewed and accepted. Evidence below is partial where noted.

- [ ] Sections 1–3, reusable design through private ZIP and no later phases. [Local journey](tracking/sessions/S0020.md#s0020-c04), [1G](tracking/milestones/1G.md)
- [ ] Section 4, independently runnable services, one origin, contract and private storage. [Production-like verification](tracking/sessions/S0017.md#s0017-c213)
- [ ] Section 5, revisions, variables, ownership, bounds and pinned deletion. [1C](tracking/milestones/1C.md), [1G](tracking/milestones/1G.md)
- [ ] Section 6, rendering, bilingual fidelity, formats, isolation and budgets. [1B](tracking/milestones/1B.md), [H03](tracking/milestones/1H.md)
- [ ] Section 7, editor interactions, recovery and accessibility. [1D](tracking/milestones/1D.md), [focused review](tracking/sessions/S0020.md#s0020-c02)
- [ ] Section 8, editable imports, reports and untrusted-input limits. [1E](tracking/milestones/1E.md)
- [ ] Section 9, grid, templates, import, strings, mapping and previews. [1F](tracking/milestones/1F.md), [browser journey](tracking/sessions/S0020.md#s0020-c04)
- [ ] Section 10, durable submission, fencing, cancellation, ZIP, expiry and rerun. [1G](tracking/milestones/1G.md)
- [ ] Section 11, API errors, pagination, authentication, concurrency and generated client. [1H](tracking/milestones/1H.md), [Verify](tracking/sessions/S0020.md#s0020-c05)
- [ ] Section 12, security, limits, operations, deletion, backups and notices. [1H](tracking/milestones/1H.md) requires target-host and operator evidence.
- [ ] Sections 13–14, milestone gates and real checks. [Milestone records](tracking/README.md) include deferred gates.
- [ ] Farsi chrome and email, bilingual content without coordinate mirroring or rewriting. [1H](tracking/milestones/1H.md) requires full visual and IME review.
- [ ] Landing start action and authentication-aware navigation. [Focused review](tracking/sessions/S0020.md#s0020-c02)
- [ ] Config-only operations without admin panel. [1H](tracking/milestones/1H.md)
- [ ] Manual-only CI without indirect automatic triggers. [Verify](tracking/sessions/S0020.md#s0020-c05)
- [ ] Frontend brief and approved HTML together. [Focused review](tracking/sessions/S0020.md#s0020-c02) remains incomplete.
