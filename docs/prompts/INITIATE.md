# Initiate Phase 1 development

Copy the prompt below into Luna with this repository open. Sending it authorizes **milestone 1A only**; creating or reading this file does not. Use CONTINUE for an unfinished authorized milestone. If 1A is already accepted, use the named-milestone acceptance/advance template instead of restarting it.

```text
Implement Docresa Phase 1 milestone 1A only. I authorize that milestone; do not start 1B or any later milestone.

Start by reading AGENTS.md, docs/PROGRESS.md, docs/tracking/README.md, docs/DECISIONS.md, docs/tracking/ISSUES.md, docs/plans/Docresa_Development_Plan.md, and docs/plans/Docresa_Phase_1_Implementation_Plan.md. Open docs/tracking/milestones/1A.md and the latest session. Read the frontend brief and approved HTML before any appearance-dependent UI work. The tracking files already exist: preserve/reconcile them rather than replacing them during A01.

Inspect the actual working tree, existing implementation, migrations and checks before editing. Run node scripts/check-tracking.mjs. Record this actual authorization in the next session file using docs/tracking/templates/SESSION.md, set 1A to in_progress, update PROGRESS, then work through its unfinished tasks in dependency order. If 1A is already in progress, recover and resume instead of scaffolding again. If it is awaiting review/accepted, do not reinterpret this old initiation prompt as approval or a reset; report the current gate.

Use the implementation specification for exact architecture, schema, API, security, resource and recovery decisions. All product UI is Farsi; documents support Farsi and English; operational settings use config files; there is no admin panel; CI is manual-only. Use the frontend brief for contents/relationships and approved HTML for visual design. Missing mockups block only work that needs their appearance; continue independent tasks within 1A.

Track real work under its stable task IDs. Mark verified only after actual required checks pass and link passing session evidence. Record decisions/issues, exact commands/results and meaningful manual observations. Never fabricate tests, benchmarks, user approval or feature completion. Do not add later-phase scaffolding. Do not discard unrelated changes.

Continue autonomously within 1A until its real gate or a blocker. Before stopping, checkpoint task/gate records, session evidence and PROGRESS with concrete next actions, then run the tracking checker. At the gate produce docs/tracking/gates/1A.md from the gate template, mark awaiting_review only when required evidence passes, report changed modules/check results/limitations, and request acceptance. Stop before 1B unless I explicitly authorize it in a later instruction.
```
