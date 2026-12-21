# Continue an authorized milestone

Copy the prompt below after a new chat/context reset or whenever work should resume. It reuses existing authorization; it does not authorize the next milestone or accept a gate.

```text
Continue Docresa development from the repository's current document-based checkpoint, within the already authorized unfinished milestone only.

Read AGENTS.md, docs/PROGRESS.md, docs/tracking/README.md, docs/DECISIONS.md, docs/tracking/ISSUES.md, both development/implementation plans, the active milestone record, and the latest session including its handoff and authorization evidence. Read the frontend brief and approved HTML for frontend work. Do not rely on an earlier chat summary or assume that a checked task matches the actual code.

Inspect git status/diffs, existing code/migrations, unfinished edits and any recorded processes. Run node scripts/check-tracking.mjs. Reconcile stale or interrupted tracking truthfully, preserve unrelated work, and create the next session record linking the predecessor. Reuse the still-valid user authorization for the same milestone; do not ask me to grant it again. A task list, prompt file or agent recommendation is not new authorization.

Choose the earliest actionable unfinished task consistent with dependencies and finish real implementation/checks. Retest when changes invalidate prior evidence. Work on unaffected tasks in this same milestone if one part is blocked. Keep task statuses, session checks, issues/decisions and PROGRESS up to date. Leave exact file/command/action pointers at each handoff so another weak model can recover without guessing.

Preserve Farsi UI, bilingual document support, config-only operations without an admin panel, manual-only CI, and frontend appearance from approved HTML. Implement only Phase 1 and the current authorized milestone. Never create fake APIs, tests, measurements or completion evidence.

If the milestone is awaiting gate review, report/link the gate and wait for acceptance/explicit successor authorization; do not advance on this continuation prompt. If there is no authorized milestone, identify the exact pending milestone and missing authorization, perform only necessary read-only reconciliation, and ask for it. If all Phase 1 gates are accepted, report Phase 1 completion without starting Phase 2.

Before stopping, update the task/gate records and complete session evidence, record remaining failures/blockers/running processes, update PROGRESS with the next concrete task/action, and run the tracking checker. If the gate is ready, create/update its review report from the template and request acceptance; do not start the next milestone automatically.
```
