# Docresa decision log

Read fixed product/technical choices in the [implementation specification](plans/Docresa_Phase_1_Implementation_Plan.md). This log records later consequential choices and deviations; it does not reopen fixed choices or replace feasibility evidence.

## DEC-0001 — Repository-local development tracking

- Date: 2026-12-21
- Status: active
- Source: User request to implement document-based development tracking and initiation/continuation prompts.
- Decision: Markdown milestone records, session evidence, issue/decision registers, repository-wide AGENTS instructions, and a dependency-free Node consistency checker.
- Reason: Luna can recover scope and exact next actions from the repository without relying on a previous chat or external service.
- Consequences: The implementation plan defines requirements; milestone files define execution state; session records supply evidence; the progress file summarizes current work. Only actual user messages grant implementation/gate authority.
- Evidence: [Tracking setup session](tracking/sessions/S0001.md).

## New decision format

Append `## DEC-0002 — Title` using the next unused ID. Include date, active/superseded status, originating task/session, problem, considered options when material, decision, reason, consequences, affected contracts/files, verification and approval evidence when required. Reference existing plan decisions rather than duplicating them. Supersede with a new entry and cross-link; do not erase history.

An agent can record a small reversible implementation choice within authorized scope. Material scope changes, paid dependencies, destructive actions and failed feasibility gates follow the source plan's approval rules. A self-authored decision entry does not supply that approval.
