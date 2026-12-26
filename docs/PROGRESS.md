# Docresa development progress

- Workflow state: in_progress
- Active milestone: 1G
- Next milestone: none
- Last session: [S0017](tracking/sessions/S0017.md)

## Current reality

The user authorized continuing Phase 1 milestones 1A–1H, requested commits and pushes at appropriate checkpoints, and explicitly postponed reviews until after Phase 1 implementation. Milestones 1A–1C are accepted. 1D D01–D10 are verified and review-deferred; 1D-G05 remains blocked for the approved HTML comparison. 1E E01–E08 implementation tasks are verified and the milestone is review-deferred, not accepted. Hosted Verify [S0017-C105](tracking/sessions/S0017.md#s0017-c105) passed import worker, expired-lease recovery, ORA/PSD/PNG/SVG journeys, exact bounded raster pixel checks, cancellation and quota cleanup. 1E gate checks remain `not_run`; broad customer-file/multi-layer composited fidelity and forced live worker termination remain open for the deferred review. In 1F, F01–F07 are verified and the milestone is review-deferred with gate checks `not_run`. Full Verify [S0017-C120](tracking/sessions/S0017.md#s0017-c120) passed CSV/XLSX template round-trip, multi-dataset validation, saved-revision shared-renderer preview, 31 integration tests, 45 unit tests, web and renderer checks, workflow assertion and importer image smoke. In 1G, G01–G05 are verified through [S0017-C146](tracking/sessions/S0017.md#s0017-c146). G06 cleanup, pruning, deferred account purge and quota reconciliation passed hosted Verify [S0017-C155](tracking/sessions/S0017.md#s0017-c155). G07's promotion/metadata rollback and successful retry scenario passed in [S0017-C157](tracking/sessions/S0017.md#s0017-c157). A stale-lease-after-promotion orphan cleanup case is added and awaits hosted verification in [S0017-C159](tracking/sessions/S0017.md#s0017-c159); 100-row per-format output inspection and other publication crash coverage remain underway. The first G08 benchmark [S0017-C158](tracking/sessions/S0017.md#s0017-c158) met output throughput and API p95 budgets but exceeded the 2 GiB process-tree RSS budget; the renderer benchmark is now serialized and needs a clean rerun. All 1G gate checks remain `not_run` for the deferred post-Phase-1 review.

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

Verify the added G07 stale-lease publication case, continue 100-row output inspection and remaining crash coverage, and finish G08's isolated 500-row/near-cap benchmark. Verify with hosted Full Verify and commit/push; keep gate checks `not_run`.

## Phase 1 final acceptance

Copy the implementation specification's section 17 acceptance checklist here with evidence links when release verification begins. It is not yet checked or passed. The plan remains the complete acceptance source; the tracker validator checks task/gate structure, not this human release judgment.
