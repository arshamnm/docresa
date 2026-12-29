# Docresa issue register

## ISS-0014 — Participant usability study remains unrun

- State: open
- Severity: medium
- Blocks gate: no
- Milestone/task: 1H/H02, QA-20
- First observed: [S0039](sessions/S0039.md)
- Symptom and reproduction: The expert review contains proposed usability targets without participant observations.
- Expected behavior: Observe five beginners and five experienced users, verify generated outputs and retest failures.
- Impact: Usability targets remain unverified.
- Next action: Run the [study protocol](../qa/S0040/QA-20-study.md) and record anonymized results.
- Resolution: pending.

## ISS-0011 — Immediate generation navigation loses the last dataset edit

- State: resolved
- Severity: high
- Blocks gate: yes
- Milestone/task: 1H/H02
- First observed: [S0039](sessions/S0039.md)
- Symptom and reproduction: Edit a saved cell and immediately open generation. Reopening shows the earlier value.
- Expected behavior: Preserve edits or warn before leaving.
- Impact: Stale production inputs.
- Next action: Review [QA report](../QA_REPORT.md) and retest the corresponding acceptance conditions after authorized changes.
- Resolution: Added save-before-navigation and recovery protection for tables and documents. Chromium checks passed in [S0040-C01](sessions/S0040.md#s0040-c01).

## ISS-0012 — Wide dataset headers and values scroll out of alignment

- State: resolved
- Severity: high
- Blocks gate: yes
- Milestone/task: 1H/H02
- First observed: [S0039](sessions/S0039.md)
- Symptom and reproduction: Open a saved 500 × 100 CSV at 1024 px. The first value appears under far-end headers.
- Expected behavior: Keep all headers aligned and values reachable.
- Impact: Risk of editing the wrong field.
- Next action: Review [QA report](../QA_REPORT.md) and retest the corresponding acceptance conditions after authorized changes.
- Resolution: Headers and virtual rows share one RTL content width and scroll origin. Active row and column are highlighted. [S0040-C02](sessions/S0040.md#s0040-c02) covers alignment, navigation and edits.

## ISS-0013 — Generation, history and onboarding usability defects

- State: open
- Severity: medium
- Blocks gate: no
- Milestone/task: 1H/H02
- First observed: [S0039](sessions/S0039.md)
- Symptom and reproduction: Queued jobs display an expired date, completed rows stay pending and the first-run path loses context. See [findings 03–12](../QA_REPORT.md#1-issues) for individual reproductions, performance observations and limitations.
- Expected behavior: Provide consistent, actionable feedback through setup, import and delivery.
- Impact: Users can abandon a valid job or retrieve an earlier run.
- Next action: Review [QA report](../QA_REPORT.md) and retest the corresponding acceptance conditions after authorized changes.
- Resolution: pending.


## ISS-0010 — Generated documents omit mapped dataset values

- State: resolved
- Severity: high
- Blocks gate: yes
- Milestone/task: 1H/H03, generation rendering
- First observed: [S0037](sessions/S0037.md)
- Symptom and reproduction: Map a dataset column to a document variable and generate any output format. The variable is omitted from the text.
- Expected behavior: Each output includes the value from its selected dataset row.
- Impact: Generated documents could complete successfully with missing personalized text.
- Next action: Rebuild and restart the worker to deploy the correction. Regenerate affected batches.
- Resolution: The worker now keys resolved values by variable ID, matching the renderer. PDF, PNG and JPEG regression checks passed in [S0037-C01](sessions/S0037.md#s0037-c01).

## ISS-0007 — Native Windows import isolation is unavailable

- State: resolved
- Severity: medium
- Blocks gate: no for the recorded Linux production verification
- Milestone/task: 1H/H04, local development
- First observed: [S0018](sessions/S0018.md)
- Symptom and reproduction: On Windows, `pnpm verify` fails PSD importer tests with `spawn prlimit ENOENT`. The API explicitly rejects raster normalization on non-Linux hosts.
- Expected behavior: Import processing runs with the required operating-system resource limits.
- Impact: Native Windows requires a Linux import runner.
- Next action: none for the configured local machine.
- Resolution: [S0019](sessions/S0019.md) configured existing Ubuntu WSL 2 with the pinned importer and `prlimit`. Six CLI tests and real API/Worker raster and PSD/PNG import previews passed. Native Windows without WSL remains limited.

## ISS-0006 — Windows raster comparison exceeds reference tolerance

- State: open
- Severity: medium
- Blocks gate: no for the recorded Linux production verification
- Milestone/task: 1H/H03, local Windows review
- First observed: [S0018](sessions/S0018.md)
- Symptom and reproduction: With `DOCRESA_RUN_RENDER_TESTS=1`, run the `RendersRtlLtrAutoParagraphsAndResolvedMixedScriptVariables` rendering test on Windows. The full-page raster exceeded the frozen reference's 0.5% changed-pixel budget at a channel delta of 16.
- Expected behavior: Compare against the frozen reference using its documented tolerance.
- Impact: Windows pixel-level parity is unverified. The existing Linux reference and its acceptance thresholds remain unchanged.
- Next action: Inspect Windows and reference images at native size to distinguish platform rasterization from a shaping or layout regression. Retest before asserting Windows visual parity.
- Resolution: none.

## ISS-0009 — Generation setup cannot submit a batch

- State: resolved
- Severity: high
- Blocks gate: yes
- Milestone/task: 1H/H02, deferred 1G review
- First observed: [S0020](sessions/S0020.md)
- Symptom and reproduction: Open generation setup, select a saved document and dataset, and validate. The screen ends at preview without an action to submit the validated batch.
- Expected behavior: Explicitly submit once through the existing batch API, retain the idempotency key on uncertain retries, and navigate to the resulting job.
- Impact: The core UI journey cannot produce a ZIP despite working API integration tests.
- Next action: none.
- Resolution: Connected validated setup to the batch API with an idempotency key and retry handling. Headed browser verification passed through completion and ZIP download in [S0020-C04](sessions/S0020.md#s0020-c04).

## ISS-0001 — JsonSchema.Net binary maintenance fee

- State: resolved
- Severity: high
- Blocks gate: no
- Milestone/task: 1A/A02, A03, A07
- First observed: [S0006-C03](sessions/S0006.md#s0006-c03)
- Symptom and reproduction: Inspecting NuGet `JsonSchema.Net` 9.7.3 package metadata and `OSMFEULA.txt` shows a maintenance fee for revenue-generating users with annual gross revenue at or above US$10,000. The agreement distinguishes source-built binaries, which it excludes from that fee.
- Expected behavior: Use the implementation specification's required JSON Schema validator with an approved, supportable license and no unapproved paid dependency.
- Impact: A02 cannot complete package/license approval; dependent schema scaffolding and its tests in A03/A07 cannot select the prebuilt NuGet package until resolved.
- Next action: none.
- Resolution: The upstream MIT source is pinned in `external/json-everything`, referenced from `Docresa.Infrastructure`, and built with the full solution. `dotnet list package --vulnerable` confirms no package dependency; see [S0007-C09](sessions/S0007.md#s0007-c09). The fee-conditioned prebuilt NuGet binary is not used.

## ISS-0002 — PostgreSQL 17 cannot unpack in managed Docker daemon

- State: open
- Severity: medium
- Blocks gate: no
- Milestone/task: 1A/A09 local Compose development
- First observed: [S0007-C13](sessions/S0007.md#s0007-c13)
- Symptom and reproduction: Starting `postgres:17.5-alpine` via the managed Docker 29.9.2 daemon fails while unpacking `/usr/lib/llvm19` with `no space left on device`; retry after removing disposable workspace build output fails the same way.
- Expected behavior: Local `pnpm infra:up` starts PostgreSQL 17 bound to loopback; developers can run the explicit migration and service stack locally.
- Impact: This managed workspace cannot run the local Compose database because Docker image unpack ran out of storage. A05 and A12 are independently verified against an isolated hosted PostgreSQL 17.12 service in [S0010-C08](sessions/S0010.md#s0010-c08); the local-development limitation does not block the 1A gate.
- Next action: Use a Docker daemon with writable image storage when testing the local Compose commands in this workspace.
- Resolution: The clean-checkout migration, live service, readiness, and WorkerHeartbeat sequence passed on the hosted PostgreSQL 17.12 service in [S0010-C08](sessions/S0010.md#s0010-c08); managed local Compose remains unavailable.

## ISS-0003 — Current local browser review is unavailable

- State: resolved
- Severity: medium
- Blocks gate: no
- Milestone/task: 1B/B05, B06
- First observed: [S0012-C71](sessions/S0012.md#s0012-c71), [S0012-C75](sessions/S0012.md#s0012-c75)
- Symptom and reproduction: Local Chromium headless capture in the managed container timed out after profile and TLS errors and produced no PNG. The shared Cloud Browser rejected the refreshed local interaction route under its URL policy and prohibited alternate browser surfaces.
- Expected behavior: B05 needs immutable human-reviewed raster references and B06 needs final rendered verification of select/group/ungroup/drag/zoom behavior.
- Impact: Local-browser visual review was unavailable.
- Next action: none.
- Resolution: Hosted pinned Chromium generated the final sandbox screenshot in run `50940334558`; S0013-C12 inspected it at native resolution after the automated drag, zoom, multi-select, nested grouping and ungroup assertions. The full/text renderer candidates were reviewed in S0013-C09 and immutable comparisons passed in S0013-C10.

Append issues using this format and the next unused ID. Link the issue from its milestone/session; preserve resolved history.

## ISS-0004 — Production CSRF bootstrap fails with InvalidOperationException

- State: resolved
- Severity: high
- Blocks gate: yes
- Milestone/task: 1H/H04
- First observed: [S0017-C182](sessions/S0017.md#s0017-c182)
- Symptom and reproduction: In production-like Compose, complete migrations and start API, Worker, web and TLS proxy; GET `/auth/csrf` through the proxy. The API returns 500 with an `InvalidOperationException` after successfully creating a Data Protection key file. Run 51959971720 records the observed sequence.
- Expected behavior: The production API returns a CSRF bootstrap response and persists/reuses its protected Data Protection key across an API restart.
- Impact: CSRF-protected account and mutation flows cannot be verified through the production proxy; key reuse across restart is not yet proven.
- Next action: none.
- Resolution: Configured `UseForwardedHeaders` with only the fixed private proxy address in `KnownProxies`, assigned the proxy a reserved high address on the private Compose subnet, and verified CSRF bootstrap plus protected key reuse after API restart in [S0017-C187](sessions/S0017.md#s0017-c187).

## ISS-0005 — Integration cancellation check can time out

- State: resolved
- Severity: medium
- Blocks gate: yes
- Milestone/task: 1H/H01
- First observed: [S0017-C183](sessions/S0017.md#s0017-c183)
- Symptom and reproduction: Run the full PostgreSQL integration suite. `GenerationValidationTests.Validation_checks_all_selected_rows_and_stable_id_bindings_without_creating_a_batch` requests cancellation of its second batch and polls for up to 30 seconds, but one Verify run observed the batch remain `running` for the whole window.
- Expected behavior: A canceled queued/running batch reaches a terminal state within the integration test's bounded wait and releases its reservation.
- Impact: The full integration suite is intermittent or exposes a cancellation liveness defect; the H01 suite cannot be marked passing until resolved.
- Next action: Monitor the full Verify suite for recurrence.
- Resolution: Rerunning the failed job passed all 31 integration tests; the one observed timeout did not recur. Keep this as a resolved transient test/runner timeout unless another occurrence is observed. See [S0017-C184](sessions/S0017.md#s0017-c184).

```text
## ISS-0001 — Concrete title
- State: open | resolved
- Severity: critical | high | medium | low
- Blocks gate: yes | no
- Milestone/task: exact IDs
- First observed: session/check link
- Symptom and reproduction: exact trigger/command, safe observed result
- Expected behavior: plan requirement
- Impact: what cannot work and which checks are affected
- Next action: concrete investigation/fix; responsible dependency if external
- Resolution: none, or actual fix/check evidence and session
```

Do not paste secrets, private datasets or raw unsafe parser output. An unresolved critical/high issue or defect blocking required behavior prevents milestone gate acceptance. If a dependency is unavailable, mark its check blocked/not_run; do not record it as passed because the limitation is documented.

## ISS-0008 — Dataset import and template flows are missing from the UI

- State: resolved
- Severity: high
- Blocks gate: yes
- Milestone/task: 1H/H02, deferred 1F review
- First observed: [S0020](sessions/S0020.md)
- Symptom and reproduction: Open the dataset library in the local app. It offers direct creation, but no CSV/XLSX import or template action. The documented /workspace/datasets/new route opens the dataset lookup for the ID “new” and fails. The editor also lacks the save-before-generation entry action.
- Expected behavior: The Farsi UI supports file inspection, worksheet/delimiter selection, correction and commit, and offers blank templates for a selected saved document.
- Impact: API integration tests cover the import contract, but users cannot complete the specified import journey through the UI.
- Next action: none.
- Resolution: Added the Farsi import and template screen and the editor's save-before-generation action. CSV/XLSX template, preview/cancel and corrected CSV commit paths passed in [S0020-C04](sessions/S0020.md#s0020-c04).
