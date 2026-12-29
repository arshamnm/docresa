# QA-20 usability study

Status: planned. No participants have been recruited or observed.

## Participants and setup

Recruit five people unfamiliar with document templates and five frequent spreadsheet or design users. Assign anonymous IDs B01–B05 and E01–E05. Obtain consent for observation and any recording. Use a fresh test account and synthetic data for each session. Do not collect real recipient data. Record browser, viewport, build commit and session date.

Use the files in [fixtures](fixtures/). Keep the manual closed during timed tasks. Read the same instructions to each participant. Start timing when the task is read and stop when the correct files are located. Record assistance as assistance even if the task is completed.

## Beginner tasks

1. Ask the participant to create two certificates for سارا and علی, position the name, generate PDF files and locate the matching ZIP. Allow ten minutes without assistance. Ask what changes between files before submission.
2. Provide the duplicate-header CSV. Observe the first useful recovery action and whether the warning clears after correction. Verify the code 00125 is preserved.
3. Provide the live-text SVG. Observe whether the participant identifies the outline requirement and chooses a corrected file or exits safely.
4. Provide the long mixed-language name. Ask the participant to find overflow in the preview and identify the affected text box. Record missed warnings and recovery attempts.

## Experienced tasks

1. Ask the participant to correct a recipient, immediately generate and locate the correct ZIP among three runs. Allow three minutes without assistance.
2. Ask which revision was used and inspect the downloaded archive. Repeat with the original and latest revision choices when needed.

## Observation record

Use one copy of the following row per participant and task. Record observations as they occur.

| ID | Task | Build | First click | Assistance | Seconds | Wrong turns | Warning/recovery | Confidence (1–5) | Output checked | Outcome |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| | | | | | | | | | | |

Record the participant's explanation of what changes between files separately from their confidence rating. Inspect file count, format and each recipient in the actual output. The [archive checker](../../../scripts/qa-20-inspect-output.py) verifies names, manifest counts and file signatures. Visually inspect or extract text from the files to verify recipient content.

## Acceptance and retest

Require at least four of five beginners to complete the first task unaided within ten minutes. Require all five experienced users to complete their timed task within three minutes. Require zero silent losses, wrong-column edits, stale values or wrong recipients. Log failures in the issue register, fix them and repeat affected tasks with fresh participants where possible. Attach anonymized observations and actual output verification to the session record before moving QA-20 to Review.
