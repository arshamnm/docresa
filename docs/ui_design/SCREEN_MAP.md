# Phase 1 screen map

Direction A is the approved visual reference under [S0005](../tracking/sessions/S0005.md). The screen inventory below remains the required behavior checklist. Representative prototype states do not remove requirements from the frontend brief.

The [selected gallery](selected.html) provides representative visual states. [Editor](editor.html) is the detailed V08 prototype. State selectors are review controls outside the product UI. The [frontend brief](../plans/Docresa_Phase_1_Frontend_Brief.md) remains the complete behavioral contract.

| View | Route | Required content and state coverage |
| --- | --- | --- |
| V01 | / | Single start action, session check, route to workspace or login |
| V02 | /login | Email/password, signup, configured recovery, invalid credentials, rate limit, confirmation, pending |
| V03 | /signup, /confirm-email | Optional name, password confirmation, notices, check email/resend, valid/expired confirmation, disabled registration |
| V04 | /forgot-password, /reset-password | Generic email response, password reset, invalid/expired link, success, disabled recovery |
| V05 | /workspace | Titles, updated dates, search, pagination, create/import, open/rename/duplicate/delete; empty, loading, error, no match, confirmation, limit |
| V06 | /workspace/documents/new | Title, presets, custom dimensions, background, validation, create/cancel |
| V07 | /workspace/imports/new, /workspace/imports/[importId] | Upload, progress/cancel, compatibility preview and layer report, warning acknowledgement, flattened fallback confirmation, blocking failure, commit as new |
| V08 | /workspace/documents/[documentId]/edit | Toolbar, canvas, layers, variables, contextual properties; text/multiple/group/page selection, preview, save/failure/conflict/expiry, missing asset and overflow |
| V09 | /workspace/datasets | Independent dataset list, counts, search, pagination, new/import, open/rename/duplicate/delete, empty/error |
| V10 | /workspace/datasets/new, /workspace/datasets/[datasetId] | Editable rows/columns, paste, templates, CSV/XLSX import, sheet/delimiter selection, header/formula validation, replace confirmation, save/conflict |
| V11 | /workspace/documents/[documentId]/generate | Saved revisions, dataset, row selection, variable mapping/defaults, all-row validation, row preview, format/DPI/filename, review, submit pending/limits/retry |
| V12 | /workspace/batches | History, filters, counts, status, expiry/availability, pagination, empty/error |
| V13 | /workspace/batches/[batchId] | Immutable inputs, progress and row diagnostics, cancel requested, complete/partial/failed/canceled, expired or unavailable ZIP, polling failure, rerun review |
| V14 | /workspace/account | Email/confirmation, display name, password change, logout, password-confirmed deletion and retention explanation |
| V15 | /privacy, /acceptable-use | Configured notices, not-found, session expiry and unavailable states |

## Editor interactions

- Select or Ctrl/Command-select layers; drag or use numeric position and size fields. Geometry is independent of RTL.
- Creation tools add supported element types. Image/SVG selection requires the real application's validation and sanitization.
- Layer visibility, locking, ordering, grouping, ungrouping, duplication and deletion are document edits. Disable invalid operations with an explanation.
- Text properties include content, atomic variables, font, weight, size, color, alignment, direction, line height, wrapping and overflow policy. Resizing the text box changes wrapping.
- Shape properties include fill and stroke. Image/SVG properties include replacement and supported fit. Page properties include dimensions and background.
- Undo/redo operate on completed edits. Preview values never become production document content.
- Save status, conflict, session expiry and leave confirmation preserve work. See the brief for exact recovery behavior.
