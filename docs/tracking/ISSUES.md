# Docresa issue register

## ISS-0001 — JsonSchema.Net binary maintenance fee

- State: resolved
- Severity: high
- Blocks gate: no
- Milestone/task: 1A/A02, A03, A07
- First observed: [S0006-C03](sessions/S0006.md#s0006-c03)
- Symptom and reproduction: Inspecting NuGet `JsonSchema.Net` 9.7.3 package metadata and `OSMFEULA.txt` shows a maintenance fee for revenue-generating users with annual gross revenue at or above US$10,000. The agreement distinguishes source-built binaries, which it excludes from that fee.
- Expected behavior: Use the implementation specification's required JSON Schema validator with an approved, supportable license and no unapproved paid dependency.
- Impact: A02 cannot complete package/license approval; dependent schema scaffolding and its tests in A03/A07 cannot select the prebuilt NuGet package until resolved.
- Next action: none.
- Resolution: The upstream MIT source is pinned in `external/json-everything`, referenced from `Docresa.Infrastructure`, and built with the full solution. `dotnet list package --vulnerable` confirms no package dependency; see [S0007-C09](sessions/S0007.md#s0007-c09). The fee-conditioned prebuilt NuGet binary is not used.

## ISS-0002 — PostgreSQL 17 cannot unpack in managed Docker daemon

- State: open
- Severity: medium
- Blocks gate: no
- Milestone/task: 1A/A09 local Compose development
- First observed: [S0007-C13](sessions/S0007.md#s0007-c13)
- Symptom and reproduction: Starting `postgres:17.5-alpine` via the managed Docker 29.9.2 daemon fails while unpacking `/usr/lib/llvm19` with `no space left on device`; retry after removing disposable workspace build output fails the same way.
- Expected behavior: Local `pnpm infra:up` starts PostgreSQL 17 bound to loopback; developers can run the explicit migration and service stack locally.
- Impact: This managed workspace cannot run the local Compose database because Docker image unpack ran out of storage. A05 and A12 are independently verified against an isolated hosted PostgreSQL 17.12 service in [S0010-C08](sessions/S0010.md#s0010-c08); the local-development limitation does not block the 1A gate.
- Next action: Use a Docker daemon with writable image storage when testing the local Compose commands in this workspace.
- Resolution: The clean-checkout migration, live service, readiness, and WorkerHeartbeat sequence passed on the hosted PostgreSQL 17.12 service in [S0010-C08](sessions/S0010.md#s0010-c08); managed local Compose remains unavailable.

## ISS-0003 — Current local browser review is unavailable

- State: open
- Severity: medium
- Blocks gate: yes
- Milestone/task: 1B/B05, B06
- First observed: [S0012-C71](sessions/S0012.md#s0012-c71), [S0012-C75](sessions/S0012.md#s0012-c75)
- Symptom and reproduction: Local Chromium headless capture in the managed container timed out after profile and TLS errors and produced no PNG. The shared Cloud Browser initially loaded the local renderer and sandbox routes, then rejected the refreshed `http://127.0.0.1:3000/interaction-sandbox` URL under its URL policy and prohibited alternate browser surfaces.
- Expected behavior: B05 needs immutable human-reviewed raster references and B06 needs final browser verification of select/group/ungroup/drag/zoom behavior.
- Impact: Current hosted B05 assertions compare runtime captures without frozen approved artifacts; final B06 pointer behavior after the last fixes and zoom interaction have not been reviewed. B05 and B06 remain in progress.
- Next action: Generate candidate reference artifacts through the pinned hosted Chromium job and retain them for human inspection; complete B06 interaction review in a browser context allowed to access the local preview.
- Resolution: none.

Append issues using this format and the next unused ID. Link the issue from its milestone/session; preserve resolved history.

```text
## ISS-0001 — Concrete title
- State: open | resolved
- Severity: critical | high | medium | low
- Blocks gate: yes | no
- Milestone/task: exact IDs
- First observed: session/check link
- Symptom and reproduction: exact trigger/command, safe observed result
- Expected behavior: plan requirement
- Impact: what cannot work and which checks are affected
- Next action: concrete investigation/fix; responsible dependency if external
- Resolution: none, or actual fix/check evidence and session
```

Do not paste secrets, private datasets or raw unsafe parser output. An unresolved critical/high issue or defect blocking required behavior prevents milestone gate acceptance. If a dependency is unavailable, mark its check blocked/not_run; do not record it as passed because the limitation is documented.
