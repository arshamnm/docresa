# Accept a gate and authorize its named successor

Use only **after reviewing the actual gate report and evidence**. Replace both placeholders with explicit IDs, such as 1A and 1B. This avoids treating a bare “continue” as approval. Use INITIATE for the very first 1A authorization; use CONTINUE during an unfinished milestone.

```text
I accept the completed gate for milestone <ACCEPTED_ID> as documented in its gate report. I authorize implementation of its immediate successor, milestone <NEXT_ID>, only. Do not begin a later milestone.

Read AGENTS.md and the tracking workflow. Inspect the accepted milestone report, evidence, task states, actual repository and open issues before changing statuses. If the named gate is not actually ready, its required evidence fails, or these are not adjacent milestones, report the discrepancy and do not invent acceptance evidence or skip prerequisites.

Record this actual user message in a new session, link gate acceptance and successor authorization separately, mark the accepted milestone accordingly, authorize/start the named successor, and update PROGRESS. Then follow docs/prompts/CONTINUE.md within that one milestone, preserving its plan contracts, real verification, session evidence and gate stop condition.
```

To accept a gate without advancing, send: `I accept milestone <ID>'s documented gate. Do not start the next milestone.` Record that acceptance and leave the next milestone awaiting authorization.

For 1H use: `I accept the documented Phase 1 / milestone 1H release gate. Do not start Phase 2.` There is no automatic successor authorization outside Phase 1.
