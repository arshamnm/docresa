# Docresa — selected design direction

## Approval

Direction A (مسیر الف) is locked as the Phase 1 frontend visual design by the user in [S0005](../tracking/sessions/S0005.md). Use the [selected gallery](selected.html), [editor](editor.html), [SVG logo](logo.svg) and [teal tokens](tokens-a.css). The comparison directions remain historical. This approval grants no application milestone authorization.

## Scope and audience

Docresa lets a designer create a reusable single-page document, define text variables, map an independent dataset and generate a private ZIP. The primary workspace job is finding or creating a design. The editor's primary job is precise placement and editing without losing work.

## Visual direction

- Direction A, selected for further refinement in S0003. Balanced density, no character illustrations.
- Product name is داک‎‌رسا. The app-wide folded-document mark is the supplied icon traced in `logo.svg` and recolored to the selected teal palette.
- Farsi RTL application chrome. Isolate identifiers, email and filenames. Document geometry remains LTR and independent of the UI direction.
- Petrol blue accent, pale blue-gray working surfaces, white panels and dark text. The restrained palette distinguishes controls and canvas while keeping document colors legible.
- Vazirmatn for interface text, Tahoma fallback. Online font request in app.css requires connectivity. Bundle a licensed font before deployment and verify renderer glyph coverage.
- Consistent 19px outline icons, text labels for creation tools, monogram account mark. Document artwork is illustrative sample content.

## Editor

The header contains return, title, save state, undo/redo, help, save and generation. The toolbar contains select, pan, text, image, rectangle, ellipse, line and SVG creation, plus duplicate, delete, grouping, alignment and distribution.

The layer panel exposes selection, visibility, locking and order. The variable tab exposes key, Farsi label, required/default and sample values. The central page supports selection, move, resize, zoom, fit, guides, snapping and sample preview. The properties panel changes for text, shapes, assets, groups, multiple selection and page selection. Numeric controls provide keyboard alternatives to dragging.

The mockup uses local in-memory state. It does not implement the production document schema, sanitization, persistence, renderer or API. The full editor is desktop-oriented. The brief and implementation specification govern limits, supported fonts, geometry and all server behavior.

## Durability

Save is asynchronous in the product. Generation requires a successful save. Conflict recovery offers server reload with confirmation, save local work as a new document, or stay. Session expiry preserves in-memory work while requesting sign-in. Navigation warns about unsaved work.

## Boundaries

No public sharing, teams, billing, admin controls, document delivery, templates marketplace or additional product modules. No new backend service is required by the visual choices. See [screen map](SCREEN_MAP.md) and [flow map](FLOW_MAP.md).
