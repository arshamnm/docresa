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
- Severity: high
- Blocks gate: yes
- Milestone/task: 1A/A05, A12
- First observed: [S0007-C13](sessions/S0007.md#s0007-c13)
- Symptom and reproduction: Starting `postgres:17.5-alpine` via the managed Docker 29.9.2 daemon fails while unpacking `/usr/lib/llvm19` with `no space left on device`; retry after removing disposable workspace build output fails the same way.
- Expected behavior: Start an isolated PostgreSQL 17 instance to apply the initial migration to an empty database and verify a real WorkerHeartbeat write.
- Impact: A05 and the end-to-end A12 clean-start check cannot yet be verified; no database-backed success is claimed.
- Next action: Obtain enough writable Docker daemon storage or another supported local PostgreSQL 17 runtime, then rerun the documented migration and heartbeat integration check.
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
