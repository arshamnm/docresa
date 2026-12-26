# Docresa development progress

- Workflow state: in_progress
- Active milestone: 1H
- Next milestone: none
- Last session: [S0017](tracking/sessions/S0017.md)

## Current reality

The user authorized continuing Phase 1 milestones 1A–1H, requested commits and pushes at appropriate checkpoints, and explicitly postponed reviews until after Phase 1 implementation. Milestones 1A–1C are accepted. 1D D01–D10 are verified and review-deferred; 1D-G05 remains blocked for the approved HTML comparison. 1E E01–E08 implementation tasks are verified and the milestone is review-deferred, not accepted. Hosted Verify [S0017-C105](tracking/sessions/S0017.md#s0017-c105) passed import worker, expired-lease recovery, ORA/PSD/PNG/SVG journeys, exact bounded raster pixel checks, cancellation and quota cleanup. 1E gate checks remain `not_run`; broad customer-file/multi-layer composited fidelity and forced live worker termination remain open for the deferred review. In 1F, F01–F07 are verified and the milestone is review-deferred with gate checks `not_run`. Full Verify [S0017-C120](tracking/sessions/S0017.md#s0017-c120) passed CSV/XLSX template round-trip, multi-dataset validation, saved-revision shared-renderer preview, 31 integration tests, 45 unit tests, web and renderer checks, workflow assertion and importer image smoke. In 1G, G01–G06 are verified through [S0017-C155](tracking/sessions/S0017.md#s0017-c155). G08 passed the serialized 500-row/near-pixel benchmark in [S0017-C160](tracking/sessions/S0017.md#s0017-c160): 500 unique outputs per format, max accepted/rejected pixel checks, peak RSS 1,295,388 KiB, scratch 7,687,553 bytes and API p95 3.21 ms. G07 is implementation-verified through [S0017-C166](tracking/sessions/S0017.md#s0017-c166); publication failures and worker interruption recovered without stale commits. The corrected benchmark and first/middle/last output inspection passed in [S0017-C164](tracking/sessions/S0017.md#s0017-c164). All 1G gate checks remain `not_run` for deferred review. 1H is active. Production-like Compose runtime [S0017-C180](tracking/sessions/S0017.md#s0017-c180) passed image builds, separate runtime/migration DB roles, in-container migration, API readiness, TLS proxy and Farsi routes. [S0017-C184](tracking/sessions/S0017.md#s0017-c184) traced the CSRF failure to missing trusted forwarded-scheme handling; the API now trusts proxy headers only from the fixed private Compose proxy IP. [S0017-C185](tracking/sessions/S0017.md#s0017-c185) hit a test subnet overlap before the API check; [S0017-C186](tracking/sessions/S0017.md#s0017-c186) showed the proxy's low fixed IP could be allocated to another service. The smoke now uses a separate subnet and `.254` proxy address. A single generation cancellation timeout in C183 passed on rerun in C184. H01 still needs SMTP-enabled recovery/deletion E2E; H04 needs target-host batch render and key-ring restart verification; H05 needs an isolated restore drill. H07 has Farsi notice drafts but needs operator-supplied contact and real backup destination values. H02/H08 reviews remain deferred. All gate checks remain `not_run` pending remaining implementation evidence and the deferred review.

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

Continue H01 SMTP-enabled recovery/deletion E2E, H04 target-host rendered-batch and key-ring restart verification, and H05 isolated restore drill. Keep H07 blocked until the operator supplies the contact route and real backup destination; keep H02/H08 reviews deferred as instructed.

## Phase 1 final acceptance

Copy the implementation specification's section 17 acceptance checklist here with evidence links when release verification begins. It is not yet checked or passed. The plan remains the complete acceptance source; the tracker validator checks task/gate structure, not this human release judgment.
