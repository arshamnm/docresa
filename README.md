# Docresa

Docresa is planned as a web app for creating reusable, single-page documents and generating personalized PDF, PNG, or JPEG files from reusable datasets. Phase 1 covers the private core journey from account and workspace through editing, mapping data, batch processing, and downloading a private ZIP. Payments, public recipient links, messaging, marketplace features, and other later-phase modules are out of scope.

## Project status

Milestone 1A (reproducible foundation) is authorized and in progress. The repository baseline at initiation contained the Phase 1 plans, frontend brief, design references, development tracker, and its Node consistency checker. It did not contain application source, dependency manifests or lockfiles, migrations, application tests, or a runnable product. No product behavior or test result is claimed by this baseline.

Track current status in [docs/PROGRESS.md](docs/PROGRESS.md). The [milestone records](docs/tracking/milestones/) own task status; [session records](docs/tracking/sessions/) contain actual authorization, work, and check evidence. Read [AGENTS.md](AGENTS.md) and the [tracking workflow](docs/tracking/README.md) before implementation.

## Product and technical constraints

- Product interface, notices, and account email are in Farsi. Documents and datasets preserve Farsi and English content, including original Unicode and mixed direction.
- Operational behavior comes from validated configuration files. There is no admin panel or operational-settings API.
- CI is manual-only (`workflow_dispatch`); do not add push, pull-request, or scheduled triggers.
- The selected Direction A (مسیر الف) gallery and editor in [docs/ui_design](docs/ui_design/README.md) are the approved visual references. The frontend brief and implementation specification define behavior and scope.
- Phase 1 uses the specified Next.js/TypeScript web app, .NET API and worker, PostgreSQL, and private filesystem architecture. Renderer and editor-interaction choices remain subject to the 1B evidence gate.
- Do not scaffold later phases or start a milestone without its explicit authorization.

See [the development plan](docs/plans/Docresa_Development_Plan.md), [Phase 1 implementation specification](docs/plans/Docresa_Phase_1_Implementation_Plan.md), and [frontend brief](docs/plans/Docresa_Phase_1_Frontend_Brief.md) for complete requirements.

## Local tracking check

The dependency-free tracker checker requires Node.js 22 or newer:

```sh
node scripts/check-tracking.mjs
```

This checks planning and evidence consistency. It does not build or test the application, authenticate user approval, or establish product behavior.
