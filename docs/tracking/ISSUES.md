# Docresa issue register

No defects or technical blockers have been recorded yet. Application work is awaiting explicit milestone authorization; this is workflow state, not a fabricated technical defect. Missing HTML is a known dependency for appearance-dependent frontend work; create a scoped issue when it actually blocks an authorized task.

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
