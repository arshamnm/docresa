# SNNNN — Specific session purpose

- Session: SNNNN
- Date/time: actual timestamp with timezone
- Mode: implementation | review | tracking_setup
- Milestone: exact authorized ID, or none for tracking-only work
- Previous session: link or none
- Status: in_progress | completed | interrupted

## Authorization

Quote the actual current user instruction and/or link the earlier still-valid milestone authorization. State exactly what it permits. Record gate acceptance and successor authorization separately when relevant. Replace these instructions with factual text; a template is not evidence.

## Repository reconciliation

Record working directory, current branch/commit if available, initial working-tree state, relevant existing files/migrations, interrupted processes and differences from the last handoff. Preserve unrelated changes. List the plan sections/decision/issues consulted.

## Intended work

Name exact task IDs and behavior/checks, all within the authorized milestone.

## Work completed

Describe actual behavior/files, not aspirations. Identify unfinished pieces. List migration/config/schema/API/dependency changes or explicitly say none.

## Checks

### SNNNN-C01

- Kind: automated | manual
- Task/gate: IDs this evidence supports
- Command/action: exact invocation or reproducible manual steps
- Working directory/environment: actual values; runtime/browser/fixture versions when relevant
- Result: not_run
- Exit code: none
- Observed result: not run yet; replace only after execution/observation
- Artifacts/code: safe relative links or none
- Limitations: what this check does not establish

Add C02 etc. A check is passed only after the whole described check actually succeeds; include real exit code for commands. Manual checks require observed behavior and artifact/context, not “looks fine.” Do not claim product performance/fidelity from a tracker check.

## Issues and decisions

Link new/updated ISS/DEC entries, or say none.

## Handoff

- Current task/state: exact ID and partial work
- Working-tree changes: actual changed/untracked paths; do not claim committed unless true
- Remaining checks/known failures: exact items
- Running processes: process/session identifiers and whether to inspect/stop/reuse, or none
- Next action: concrete file/function/command and expected result
- Stop condition: milestone gate, real blocker, or user stop; do not start a successor without authorization
