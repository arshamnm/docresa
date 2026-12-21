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

## DEC-0002 — Refine direction A

- Date: 2026-12-21
- Status: active for design refinement
- Source: [S0003](tracking/sessions/S0003.md), user selected the first board and requested a more complete editor.
- Decision: Continue with the light petrol-blue direction and expand the editor controls against V08.
- Reason: The initial comparison did not show enough editing tools or contextual properties.
- Consequences: Design examples remain within the Phase 1 contract. Final HTML approval and application milestone authorization remain separate.

## DEC-0003 — Product name and app mark

- Date: 2026-12-21
- Status: active
- Source: [S0004](tracking/sessions/S0004.md), user-provided name and icon.
- Decision: Use the Persian name داک‎‌رسا and the supplied folded-document mark, traced as SVG. Match its colors to the selected teal theme.
- Consequences: Design chrome and favicon use [logo.svg](ui_design/logo.svg). Historical direction samples have matching color variants. No application milestone is authorized.

## DEC-0004 — Lock the Phase 1 frontend design

- Date: 2026-12-21
- Status: active
- Source and approval: [S0005](tracking/sessions/S0005.md), explicit user instruction to lock the selected gallery for frontend implementation and update documentation only.
- Decision: Direction A (مسیر الف), including the [selected gallery](ui_design/selected.html), [editor](ui_design/editor.html), [logo](ui_design/logo.svg) and [shared design handoff](ui_design/README.md), is the approved visual reference.
- Reason: Preserve the selected minimal teal design and the editor structure refined during the design sessions.
- Consequences: Use the approved appearance when frontend work is authorized. Required behavior and scope remain governed by the Phase 1 brief and implementation specification. The historical B/C comparisons are excluded. Milestone 1A remains unauthorized and pending.

## New decision format

Append `## DEC-0002 — Title` using the next unused ID. Include date, active/superseded status, originating task/session, problem, considered options when material, decision, reason, consequences, affected contracts/files, verification and approval evidence when required. Reference existing plan decisions rather than duplicating them. Supersede with a new entry and cross-link; do not erase history.

An agent can record a small reversible implementation choice within authorized scope. Material scope changes, paid dependencies, destructive actions and failed feasibility gates follow the source plan's approval rules. A self-authored decision entry does not supply that approval.
