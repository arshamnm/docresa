# Docresa design session

Direction A was selected for refinement. Open the [selected gallery](selected.html) or the [detailed editor](editor.html). The [original comparison](index.html) remains available. Final design approval is pending.

The editor prototype supports local sample edits, selection, layers, properties, variables and review-state demonstrations. It has no persistence or backend connection. Other gallery controls navigate or explain their intended behavior.

## Product and user

Docresa helps a person create reusable single-page designs, connect variables to independently saved tabular data and produce a private ZIP. A designer arriving at the workspace needs to find a saved document or start a blank/imported one immediately. Clear titles, modification dates and predictable actions support that job. In the editor, the document remains central, with layers and contextual properties available beside it.

## Directions

| Direction | Layout and palette | Rationale |
| --- | --- | --- |
| A — بایگانی روشن | Side navigation, light surfaces, petrol blue | Quiet, legible workspace with stable navigation. Recommended starting point for frequent editing. |
| B — میز طراحی | Horizontal navigation, warm paper and amber | More tactile document focus, with a compact navigation band. |
| C — دفتر دقیق | Dark header, compact rows, indigo | Strong separation of application chrome and working surfaces. |

All use balanced density, Farsi RTL, line icons and synthetic document artwork. Vazirmatn is the intended UI family, with Tahoma as the offline fallback. The board requests Vazirmatn from Google Fonts when connected. For deployment, bundle a licensed font and verify glyph coverage. [Vazirmatn source](https://github.com/rastikerdar/vazirmatn) and [Noto Naskh Arabic](https://github.com/google/fonts/tree/main/ofl/notonaskharabic) informed the typography study. Naskh is an optional document-art typeface, subject to renderer feasibility.

## Scope and interactions

The workspace sample represents V05. New opens V06, import opens V07, a document opens V08, and the row menu contains rename, duplicate and delete with confirmation where required. Search filters titles. Sidebar destinations represent V09, V12 and V14. The editor sample represents V08 with selected text. Save persists asynchronously, and generate first saves successfully before V11. The empty sample represents V05 with no documents. All controls in this board are illustrative.

The page geometry and document artwork are sample content. Document coordinates remain independent of RTL chrome. No thumbnail service, new document type, collaboration, sharing, billing, operational controls or other backend capability is implied. Follow the [frontend brief](../plans/Docresa_Phase_1_Frontend_Brief.md) and [implementation specification](../plans/Docresa_Phase_1_Implementation_Plan.md) for required functionality.

## Accessibility and states

Use visible labels, keyboard focus, meaningful accessible names, non-color status text and local validation. Isolate Latin identifiers and email addresses. Provide button/numeric alternatives to dragging. Keep unsaved work in memory during reauthentication. The full editor requires desktop space, while workspace and account views remain usable on small screens.

## Review and checks

Run from this directory with `node gate.js`, `node layout-audit.js`, `node editor-audit.js` and `node editor-audit.js --gallery`. Browser checks require Edge or an executable specified by `EDGE_PATH`. They cover structure, selected layout and interaction smoke tests. The gallery shows representative states; use the [screen map](SCREEN_MAP.md) and brief for full behavioral requirements. No implementation milestone is authorized by this design session.
