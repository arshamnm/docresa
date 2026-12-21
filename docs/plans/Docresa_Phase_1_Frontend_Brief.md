# Docresa Phase 1 — frontend and HTML mockup brief

**Date:** 2026-12-21  
**Use:** Give this file to the agent producing HTML mockups. Give the same file, approved HTML, and [implementation specification](Docresa_Phase_1_Implementation_Plan.md) to Luna.  
**Scope:** Functional information architecture, view contents, relationships, interactions and states. This brief intentionally leaves appearance to the mockup agent.

**Approved visual reference:** Direction A (مسیر الف) is locked by the user in [S0005](../tracking/sessions/S0005.md). Use the [selected gallery](../ui_design/selected.html), [editor](../ui_design/editor.html) and [SVG logo](../ui_design/logo.svg) for appearance. The [design handoff](../ui_design/README.md) identifies shared styles and historical comparisons. This brief continues to govern required behavior and states. The design lock grants no authorization to start application work.

## 1. Product and design-agent instructions

Docresa is a Farsi web application for designing reusable single-page documents, defining text variables, supplying reusable tabular data, and generating a private ZIP containing one personalized PDF/PNG/JPEG per selected data row. Certificates, tickets and invitations are examples of documents, not different product modules.

Produce HTML mockups of the views and meaningful states described below. Use Farsi interface copy and believable synthetic bilingual document/data examples. Establish the visual design yourself. This brief does not prescribe positions, sizes, colors, fonts, spacing, decoration, themes, or how functional regions are arranged. Do not infer spatial placement from the order in which contents are listed here. Required document properties such as page dimensions, output DPI and document text styles are user-editable content, not instructions for the application's visual design.

Use stable view IDs from this file in your handoff. Include a route/view inventory, interaction/state notes, and files for important alternate states. The implementation agent must be able to distinguish a design example from a required behavior. Static HTML may use sample state data, but describe what each action is meant to do; the eventual application must connect real APIs.

Do not invent payments/credits, billing, public recipient views, distribution, teams, marketplace, RSVP, admin panels, arbitrary operational settings or extra landing-page sections. There are no public document links. Account recovery emails are allowed; batch document email delivery is not.

## 2. Global behavior

- Product UI is Farsi and RTL. Document text and table values may be Farsi, English or mixed. The editor's document coordinates do not mirror with the UI.
- No English UI toggle is required. Properly isolate email, passwords, URLs, identifiers and file extensions so mixed-direction strings remain readable.
- User-entered content is preserved, including English/Farsi digits and zero-prefixed identifiers. Numeric document controls accept Persian/Latin digits. Dates shown to users use the Persian calendar and Tehran time; expiration must also be understandable as remaining time.
- All protected views require login. On session expiry, preserve the current in-memory unsaved work while requesting sign-in again. Refreshing a tab can lose unsaved work, so show honest save/leave warnings.
- Workspace navigation connects documents, datasets, generation history and the user's account. An editor has a clear path back to the workspace with save protection. Browser Back must work sensibly through flows.
- Loading, empty, request failure, retry, no permission/not found, session expiry, unsaved changes, save failure/conflict and disabled actions with reasons are first-class states.
- Preserve input after validation/network errors. Explain problems in Farsi near their source and provide a focusable error summary when several fields fail.
- Controls have labels and keyboard access. Dragging has an alternative through actions/property controls. Status changes are understandable without color alone and announced without stealing focus. Respect text composition/IME, password managers and paste.
- Document editing prioritizes desktop. On smaller devices, account/workspace/data/status views remain usable; the full editor may explain its desktop requirement and provide a path back. Do not pretend unavailable editor interactions work.
- No mockup action should imply an immediate successful save/render/download before the real operation finishes.

## 3. Navigation and objects

The core objects are independent:

- **Document:** a reusable single-page design with immutable saved revisions and stable variable IDs.
- **Dataset:** a reusable table with columns/rows, saved independently from documents.
- **Mapping:** the explicit relation between this document's variables and this dataset's columns for a generation run.
- **Batch:** a submitted immutable document revision + dataset revision + row selection + mapping + format/options.
- **Artifact:** the private, expiring ZIP produced by a batch; it is not a publicly shareable page.

A document can use multiple datasets. A dataset can be reused with multiple documents. Saving a document or dataset does not retroactively alter an existing batch. Renaming a variable label or column header does not break a mapping whose stable IDs still exist.

The main journey is: landing → auth if needed → workspace → create/import → editor → generation setup → select/create/import dataset → map/validate/preview → submit → batch detail → ZIP. Datasets and generation history also have direct workspace navigation.

## 4. Views

### V01 — Landing

**Route:** `/`; public.

Only required product content: one action labeled `شروع طراحی`.

- Authenticated: opens `/workspace`.
- Unauthenticated: opens `/login?returnTo=%2Fworkspace`; signup preserves this destination.
- Auth state is checked before deciding the destination; show a pending action state if needed.

There is no existing landing design. Do not add a marketing hero, pricing, feature sections or testimonials to the Phase 1 scope.

### V02 — Login

**Route:** `/login`; public; authenticated users go to a validated return destination.

Contents: email, password, submit, signup link, recovery link when configured. Show general invalid-credentials, rate-limit and confirmation-needed states without exposing another account's existence. Submission has pending/error states. Successful login goes to the validated returnTo or workspace. Do not offer social login, organization selection or remember-me unless separately requested.

### V03 — Signup and confirmation

**Routes:** `/signup`, `/confirm-email`.

Signup contents: email, password, password confirmation, optional display name, links to login and configured notices. Explain password requirements and keep entered non-secret data after errors.

- Private testing with confirmation disabled: new signup signs in and opens the destination.
- Confirmation required: show a generic check-email state and resend action. Confirmation page shows pending/success/invalid-or-expired token and how to request a new email. Successful confirmation offers login/continuation.
- Registration disabled by config: explain availability and offer login. No operational configuration controls.

### V04 — Recovery and reset

**Routes:** `/forgot-password`, `/reset-password`; only offered when enabled.

Recovery has email input and a generic submitted state. Reset has password/confirmation, success, expired/invalid token and request-new-link states. A reset invalidates prior sessions. Never show the recovery token in product copy. When disabled, direct navigation gives an honest unavailable message with a login path.

### V05 — Personal workspace / documents

**Route:** `/workspace`; authenticated.

Contents and relations:

- User's documents: title, last updated, action to open editor, rename, duplicate and delete.
- Entry actions for blank document and design import.
- Connections to datasets, batch history and account.
- Search by title and pagination/load-more when required by returned data.

States: initial loading, no documents, no search matches, failed list/retry, pending rename/duplicate/delete, deletion confirmation, and resource limit reached. Delete explains that existing processing/history can retain a snapshot; it removes the active document from workspace, not unrelated datasets. Do not show a team workspace, public templates, wallet or admin navigation.

### V06 — Blank-document setup

**Route:** `/workspace/documents/new`.

Contents: document title, common page presets (A4/A5 portrait/landscape), custom width/height and unit, initial background choice, create/cancel. Document dimensions are content inputs and do not prescribe application layout. Validate invalid dimensions and configured bounds. A successful create opens the real new editor. Cancel returns to workspace without creating a document.

### V07 — Design upload and compatibility review

**Routes:** `/workspace/imports/new`, `/workspace/imports/[importId]`.

Upload contents: source file, supported PSD/ORA/SVG/PNG/JPEG contract, file limits, requested document title, upload/start/cancel actions. A raster import can choose background vs image element.

Processing states: upload progress, queued, inspecting/normalizing, cancel requested, failed with actionable reason, expired session. Do not promise exact layer fidelity before inspection.

Review contents:

- Sanitized result preview and source-format summary.
- Which layers/text are editable; which are rasterized, substituted or unsupported.
- Compatibility report entries tied to affected layer names and clear warning/blocking distinctions.
- Explicit acknowledgement of warnings, including a distinct flattened-document fallback confirmation if offered.
- Commit as a new document or cancel. Blocking incompatibilities disable commit.

A supported PSD should retain editable simple text/raster layers; ORA layers are raster images, not automatically text. A flattened fallback must be clearly labeled and not described as editable-layer import. An import never silently overwrites an existing document. Success opens the new editor. Cancellation leaves existing documents untouched.

### V08 — Document editor

**Route:** `/workspace/documents/[documentId]/edit`.

Functional regions; visual placement is entirely up to the mockup design:

- **Document identity/actions:** title/rename, return to workspace, save/autosave status, manual save, undo/redo, shortcut help and generation entry action.
- **Document work area:** one page with the actual rendered design; selection/manipulation, zoom, pan, fit, guides/snapping and sample-value preview. Editor controls never appear in generated output.
- **Creation tools:** text, image upload, rectangle, ellipse, line and sanitized SVG asset.
- **Layer management:** order, names, selection/multi-selection, visibility, locking, group/ungroup and duplicate/delete. Hidden/locked items remain discoverable here.
- **Contextual properties:** relevant properties for the selected type; page properties when no element is selected; mixed-value state for multi-selection. Invalid operations show why they are unavailable.
- **Variables:** create/rename key+Farsi label, required/default, insert into text, remove with in-use confirmation, and editable sample values for preview.

Property coverage:

- Common: parent-relative position, local dimensions, rotation, opacity, visibility, lock and layer actions.
- Text: content with atomic variable tokens and literal text, document font/weight/size/color, alignment, RTL/LTR/auto direction, line height, wrapping and clip/error overflow. Mixed Farsi/English within one element is supported. No arbitrary HTML or user font upload.
- Image/SVG: replace asset and supported fit mode; no advanced photo effects/path editor.
- Shape/line: supported fill/stroke and relevant geometry properties.
- Group: manipulation of the group; children selectable through layer/group navigation. Grouping requires siblings. Some appearance-changing ungroup cases are disabled with an explanation.
- Page: preset/custom dimensions and transparent/color/image background.

Interaction requirements:

- Select, multi-select, move, resize, rotate, duplicate/delete, align to page/selection, distribute, reorder, group/ungroup, nudge and numeric edits.
- Text-box resizing changes wrapping; font size is a separate property. The application's RTL direction never reverses document geometry.
- Undo/redo acts on complete edits, not every drag tick. Input typing/IME must not trigger destructive canvas shortcuts.
- Variable label/key rename retains the token identity. Removing an in-use definition explains replacement with default/empty literal before confirmation.
- Ordinary selection preview can show variable tokens; sample preview shows resolved values. Neither sample values nor selection state become production document data.

Durability/recovery states: saved, unsaved, saving, retrying, save failure, session expired and conflict. Conflict offers reload server version (confirm losing local edits), save local work as a new document, or remain with local edits. There is no silent overwrite. Generation first saves successfully; if it cannot, explain the blocking issue. Unsaved route leave gets confirmation.

Also show empty page, asset upload progress/failure, missing asset, unsupported font/glyph and text overflow explanations. The design mockup should demonstrate text-selected, multiple-selected, group-selected, page-properties and variable-editing contexts.

### V09 — Dataset library

**Route:** `/workspace/datasets`.

Contents: independent datasets with name, row/column counts, updated time, open/rename/duplicate/delete actions, new dataset and CSV/XLSX import. Support search/pagination and loading/empty/error/no-match states. A dataset can optionally indicate its source document, but is not owned by that document. Deleting a document does not delete this dataset.

When arriving from generation setup, choosing/creating a dataset returns its saved revision to that setup; ordinary library navigation opens the dataset editor.

### V10 — Dataset editor and tabular import

**Routes:** `/workspace/datasets/new`, `/workspace/datasets/[datasetId]`; import can be a related step/dialog.

Direct-entry contents: dataset name, editable column headers, row grid, add/remove columns and rows, spreadsheet paste, save state, undo current unsaved edits, validation summaries, and contextual continuation back to generation. Header rename preserves column identity. Display row numbers; permit keyboard navigation and large bounded tables without requiring every row on screen.

Creation choices: start with named columns, use a chosen document's variable keys, or import CSV/XLSX. Offer blank CSV/XLSX template download for a selected document; these contain variable-key headers and no recipient data. Explain the no-variable case instead of downloading an unusable file.

Import contents/states:

- File upload/limits and pending/error state.
- CSV delimiter choice if ambiguous; UTF-8 requirement.
- XLSX worksheet selection when several exist, with a clear hidden-sheet indication if relevant.
- Header/data preview, row/column validation locations, duplicate/empty header corrections, type/format warnings and acknowledgement.
- Formula cells are unsupported: explain pasting values then reuploading. Macro/encrypted/legacy workbooks are rejected.
- Explicit choice to create a new dataset or replace the selected dataset's data. Replacing requires confirmation and conflict checking.
- Commit or cancel; cancel does not change an existing dataset. Corrected valid fields remain when another cell is invalid.

Preserve Farsi, Unicode, empty strings, quoted newlines and text `00123`. Warn when numeric spreadsheet storage cannot preserve the user's original identifier formatting. Never imply all Excel formatting/formulas will be reproduced. Excess-limit paste/import is rejected with a reason; do not silently truncate rows.

Provide save/network/conflict/reauthentication recovery parallel to the document editor. An unsaved table is not an eligible generation snapshot.

### V11 — Generation setup, mapping and row preview

**Route:** `/workspace/documents/[documentId]/generate`.

This is a connected workflow; the designer can choose its step presentation. Required responsibilities:

1. Identify saved document/revision and its variables. If opened from editor, save first.
2. Select an existing dataset or create/import one. Show selected dataset/revision and row/column counts. Allow the user to change it.
3. Select all eligible rows or an explicit subset; original dataset row numbers remain visible. Empty selection is invalid.
4. Map each referenced variable to a dataset column or explicitly use its default. Show Farsi label, key, required/default and mapping status. Suggested exact matches are reviewable; do not hide unmapped required fields.
5. Validate the entire selected set. Show blocking errors vs warnings, aggregate counts and row/column locations; offer a route back to correct the dataset/document. Preview does not stand in for all-row validation.
6. Preview selected personalized rows with first/previous/next and direct row choice. Preview reflects the exact resolved values, fonts and export layout and does not start a job.
7. Choose PDF/PNG/JPEG. For PNG/JPEG expose allowed output DPI and derived pixel dimensions; JPEG discloses its resolved solid background. PDF retains physical document size. Optional filename column can personalize safe filenames; default is original row number.
8. Review document/dataset snapshots, selected count, format/options and warnings; explicitly submit once. Pending submission disables repeat actions while retaining the same request identity.

Required states: loading, no variables, no dataset, invalid/removed column mapping, missing required values, all-row validation pending, selected preview overflow, unsupported output size, active-job limit, quota/queue unavailable, submit network uncertainty and retry. A no-variable design may generate identical content for explicitly supplied rows; make the selected count clear, do not invent recipients.

On successful submission, navigate to batch detail. Repeated network retry must not create another job. If design/data changes while this view is open, show the saved revisions being used and offer explicit switch/revalidation rather than silently changing input.

### V12 — Batch history

**Route:** `/workspace/batches`.

Contents: user's jobs with document/dataset snapshot names, creation time, format, requested/succeeded/failed/canceled counts, processing status and download availability/expiry. Filter by status and source document/dataset where available; paginate. Open detail. Download is available only when an authorized nonexpired artifact exists.

Show queued, running, completed, partially completed, failed and canceled with Farsi explanations. Expired ZIP is availability information, not a new processing status. No public share/copy-link/delivery action.

### V13 — Batch detail and download

**Route:** `/workspace/batches/[batchId]`.

Contents:

- Immutable document/dataset revision summary, original row selection, format/options and requested count.
- Queued/running progress, succeeded/failed/canceled/pending counts, safe row-level diagnostics and polling connection state.
- Cancel action for queued/running, with pending cancellation state; processing status remains honest until the worker stops.
- Download ZIP when available, file size, exact expiry and remaining time.
- Terminal result explanation and explicit `تولید دوباره` action opening generation setup for review.

Distinct states:

- Complete: every row succeeded, downloadable ZIP.
- Partial: successes plus failures, ZIP contains successful files and a safe failure manifest.
- All failed: no empty success ZIP; explain safe errors and correction/retry path.
- Canceled with successes: may have a partial ZIP; cancellation remains the job status.
- Canceled before successes: no ZIP.
- Publication/resource failure: some rows may have rendered internally, but no downloadable artifact; say this directly.
- Expired ZIP: history/settings remain during retention; rerun creates a new job after explicit review.
- Polling/offline/worker-delay: distinguish inability to refresh from actual processing failure.

Rerun review shows whether original snapshots differ from current versions. Changing to current versions requires revalidation. Deleted resources can be copied from retained snapshots through an explicit action; unavailable snapshots/renderer explain why a current compatible design is needed. The download action never regenerates implicitly.

### V14 — User account

**Route:** `/workspace/account`.

Contents: email/confirmation state, optional display name update, password change, logout, and password-confirmed account deletion. Deletion explains immediate loss of access, active-job cancellation, deferred private-data purge and backup retention. Pending/success/failure states retain relevant user input safely.

This is not an admin/settings console: no quotas, pricing, worker controls, global templates, SMTP, font uploads, registration flags or operational configuration.

### V15 — Notices and shared exceptional states

**Routes:** `/privacy`, `/acceptable-use`; plus shared not-found/session/availability states.

Notices use Farsi text consistent with configured operator/contact and actual retention. Do not invent legal/company claims. Shared states give a safe return/retry path and do not reveal another user's object exists. No raw stack traces, tokens, filesystem paths or English-only internal error messages.

## 5. Minimum mockup state set

Provide named demonstrations of these states so Luna does not improvise missing functionality:

- Landing and logged-out start → login/signup relationship.
- Auth validation/submission/check-email/reset error states.
- Workspace empty/populated/search-error and delete confirmation.
- Blank-document form validation.
- Import upload/processing/clean review/degraded review/blocking failure/flattened confirmation.
- Editor empty/text-selected/multi-selected/group-selected/variable-editing/sample-preview, plus saving/error/conflict/session-expired.
- Dataset empty/populated/rectangular paste/import worksheet selection/header errors/formula error/save conflict.
- Generation dataset selection/mapping/default-only/required errors/row preview/options/final review/active-batch rejection.
- Batch queued/running/cancel requested/complete/partial/all-failed/canceled with partial ZIP/expired artifact/network refresh failure.
- Account password/delete confirmation and shared not-found/unavailable states.

Use sample data such as Farsi names, `کد شرکت‌کننده`, text identifier `00123`, an English ID and a mixed-direction document sentence. Never use real recipient data.

## 6. Handoff acceptance

- Every required view/action has a route or explicit related dialog/step.
- The HTML shows Farsi content and bilingual document/data behavior without mirroring document geometry.
- The object relationships and save/revision boundaries remain understandable.
- Empty, pending, error, conflict, partial, canceled and expired states are represented.
- Critical actions have keyboard/button alternatives and clear accessible names.
- Design files identify which actions navigate, open dialogs, mutate, submit, cancel or download.
- No speculative modules, admin UI, operational settings, public document links or payment/distribution controls are added.
- The implementation agent has the approved HTML plus this brief and the full implementation specification; static mock interactions are replaced by real API behavior.

Exact API/schema/worker/security details are owned by the implementation specification. Visual choices belong to the approved mockups. If either artifact omits a required function/state in this brief, preserve the function and reconcile it with the existing design rather than deleting it.
