# Docresa

Docresa is planned as a web app for creating reusable, single-page documents and generating personalized PDF, PNG, or JPEG files from reusable datasets. Phase 1 covers the private core journey from account and workspace through editing, mapping data, batch processing, and downloading a private ZIP. Payments, public recipient links, messaging, marketplace features, and other later-phase modules are out of scope.

## Project status

Phase 1 milestone 1A is active under the user's authorization to continue through milestones 1A–1H. A01–A04 and A06–A10 are verified. A11 needs a successful remote manual workflow run; its first run exposed a setup-order issue that is fixed locally. A05 and A12 are blocked pending real PostgreSQL migration/heartbeat evidence because the managed Docker daemon cannot unpack PostgreSQL 17. See [docs/PROGRESS.md](docs/PROGRESS.md), the [1A milestone record](docs/tracking/milestones/1A.md), and [session S0009](docs/tracking/sessions/S0009.md) for current checks and limits.

The implementation work includes the Next.js web scaffold, .NET API and Worker, PostgreSQL/Identity migration code, private file storage, document schema adapters, generated OpenAPI/client types, and unit/integration test scaffolds. The complete product workflows and rendering remain unfinished.

Read [AGENTS.md](AGENTS.md) and the [tracking workflow](docs/tracking/README.md) before continuing implementation. The standing authorization does not extend beyond Phase 1.

## Product and technical constraints

- Product interface, notices, and account email are in Farsi. Documents and datasets preserve Farsi and English content, including original Unicode and mixed direction.
- Operational behavior comes from validated configuration files. There is no admin panel or operational-settings API.
- CI is manual-only (`workflow_dispatch`); do not add push, pull-request, or scheduled triggers.
- The selected Direction A (مسیر الف) gallery and editor in [docs/ui_design](docs/ui_design/README.md) are the approved visual references. The frontend brief and implementation specification define behavior and scope.
- Phase 1 uses the specified Next.js/TypeScript web app, .NET API and worker, PostgreSQL, and private filesystem architecture. Renderer and editor-interaction choices remain subject to the 1B evidence gate.
- Do not scaffold work beyond the authorized Phase 1 scope; honor predecessor gates and keep blockers explicit.

See [the development plan](docs/plans/Docresa_Development_Plan.md), [Phase 1 implementation specification](docs/plans/Docresa_Phase_1_Implementation_Plan.md), and [frontend brief](docs/plans/Docresa_Phase_1_Frontend_Brief.md) for complete requirements.

## Local tracking check

The dependency-free tracker checker requires Node.js 22 or newer:

```sh
node scripts/check-tracking.mjs
```

This checks planning and evidence consistency. It does not build or test the application, authenticate user approval, or establish product behavior.
