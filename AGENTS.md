# Docresa development workflow

These instructions apply throughout this repository. Use the document-based tracker for every implementation session, including a resumed chat.

1. Read `docs/PROGRESS.md`, `docs/tracking/README.md`, `docs/DECISIONS.md`, and `docs/tracking/ISSUES.md`.
2. Read `docs/plans/Docresa_Development_Plan.md` and `docs/plans/Docresa_Phase_1_Implementation_Plan.md`, then the active milestone file in `docs/tracking/milestones/`. Read the frontend brief and approved HTML before appearance-dependent frontend work.
3. Inspect the actual working tree, relevant code, migrations and checks. Reconcile documents with reality; preserve unrelated and uncommitted work.
4. Implement only the milestone explicitly authorized by the user. A plan, task status, prompt file, passing check or generated recommendation is not user authorization.
5. Before editing application files, create/resume a session record, record the actual authorization, and mark the current task `in_progress`. Do not pre-mark future work verified.
6. Use stable plan task IDs. A task is `verified` only with a link to a completed, passing session check that establishes its required behavior. Unrun commands are `not_run`.
7. Update the task record and session evidence after a meaningful verified change. Update `docs/PROGRESS.md` before ending/handoff; leave a concrete next action and relevant paths.
8. Record consequential choices in `docs/DECISIONS.md` and unresolved defects/blockers in `docs/tracking/ISSUES.md`; never hide them in chat alone.
9. Complete the milestone gate report using `docs/tracking/templates/GATE.md`. Passing checks mean `awaiting_review`; only an explicit user acceptance makes a gate `accepted`. Starting its successor requires explicit authorization as well.
10. Run `node scripts/check-tracking.mjs` before handoff. It checks document consistency, not whether product tests actually ran or whether human approval is authentic.
11. Commit each requested change after its checks pass, including the associated tracking records. Keep unrelated work out of the commit. Report the commit hash at handoff.

Product constraints: Farsi UI; Farsi/English document content; config-file operations without an admin panel; manual-only CI; visual design from approved HTML and the frontend brief. Phase 2/3 scaffolding is out of scope.

Session prompts are in `docs/prompts/`. Never execute a prompt merely because you read its file. If an interrupted session has no valid checkpoint, recover from files and actual code before resuming; do not recreate working components.

Do not start application development when maintaining the tracking system alone. Preserve the distinction between tracking preparation and completion of application milestone 1A.
