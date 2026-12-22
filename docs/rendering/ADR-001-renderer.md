# ADR-001 — Phase 1 document rendering and interaction baseline

- Status: accepted for 1B
- Date: 2026-12-22
- Decision owners: Docresa Phase 1 implementation
- Evidence: [S0012](../tracking/sessions/S0012.md), [S0013](../tracking/sessions/S0013.md)

## Decision

Keep the schema-v1 shared TypeScript renderer that builds an inline SVG document tree with trusted `foreignObject` XHTML text blocks. Browser preview and worker output use the same renderer and immutable font manifest. The worker captures with Playwright Chromium as PNG, JPEG, or PDF. Continue the isolated Moveable/Selecto experiment for editor interactions; document matrices remain authoritative and viewport zoom stays outside document coordinates.

Do not add a second production renderer, canvas conversion path, host-font fallback, remotely loaded assets, or user-selected font URLs. Imported SVG remains a separate sanitized owned-asset path; this decision is about native schema-v1 documents and rendering.

## Supported runtime and isolation

- Pinned hosted verification evidence used Chromium `161.0.8219.4`, .NET runtime `10.0.16`, Playwright, and Poppler inspection tools on GitHub Actions Ubuntu `26.04.1 LTS`.
- Worker launches Chromium with its sandbox enabled (`ChromiumSandbox=true`); the tested hosted job configures the browser sandbox helper as setuid root. Service workers are blocked. Browser requests are intercepted: only the exact synthetic renderer origin receives the trusted harness; all other requests are aborted. Fonts and owned image bytes are supplied as local data URLs. No browser request is allowed to reach public internet or arbitrary filesystem paths.
- Renderer waits for font readiness, explicit font loads, image decode, two animation frames, and overflow checks. The operation timeout is 30 seconds. Output is bounded to 64 MiB by default; PNG/JPEG output is additionally limited to 25 megapixels. External SVG/font references and unknown font IDs are rejected. Unsupported visible Unicode code points are reported as `unsupported_glyph` with sorted `U+...` details from the pinned cmap ranges.
- A passing external-canary denial, timeout, path traversal, output-cap and bounded-write experiment is recorded in S0012-C36. The environment tested by this ADR is the hosted verification image; a production container image/deployment has not been separately deployed or independently penetration-tested.

## Font files and licensing

The committed manifest is `packages/renderer/fonts/manifest.json`; its SHA-256 hashes and source revisions are checked by `pnpm --filter @docresa/renderer fonts:check`.

- Vazirmatn v33.003 variable TrueType, SIL Open Font License 1.1, schema weights 400 and 700, covering the documented Arabic/Persian and Latin reference ranges. Font SHA-256: `696249a2c74b39ffdef55de4df2809c5b639d3ff80d618d8160a095d2fd49dca`.
- Noto Sans variable TrueType from Google Fonts commit `8b0a1d0f5983c89bc2b93f1b5fb55f9e252744b5`, SIL Open Font License 1.1, schema weights 400 and 700, covering Latin/Greek/Cyrillic/Vietnamese ranges, not Arabic/Persian. Font SHA-256: `bfb7bb691513f12e734dc346c03a03f784912432d7e3fa8e56efcf906fe86b3d`.
- Exact inclusive cmap ranges are recorded in the manifest and mirrored in the generated renderer source. Control/format characters, line breaks, and Unicode variation selectors are exempt from visible-glyph checks. Other missing characters fail before browser fallback can change output.
- License texts are retained under each font directory. Font files and manifest are checked into source and travel with the worker renderer release.

## Measured output tolerances and references

- Raster dimensions: exact expected integer width and height after CSS-pixel conversion and DPI scaling. A4 and custom mm/px cases were checked at 96, 150 and 300 DPI in the runs linked from S0012-C70.
- Raster comparison: at most 0.5% of pixels may have any channel delta greater than 16/255, applied to the complete synthetic fixture and its text-region crop. Approved `bidi-mixed-line`, `section-6-3-directions-variables`, and `section-6-3-font-weights` full-page and text-crop artifacts are listed with dimensions and SHA-256 hashes in the [golden manifest](../../packages/renderer/fixtures/goldens/manifest.json). The two new fixtures were reviewed at native resolution in S0013-C09; Farsi/English shaping and resolved mixed-script values were legible without clipping, and both pinned fonts showed distinct regular/bold weights. Golden update is manual; tests never rewrite approved files.
- PDF: exactly one page for these fixtures, physical width and height within 0.1 mm of schema page dimensions, and selectable text checked with Poppler extraction. Chromium's fractional CSS-pixel page rounding is corrected by rewriting a byte-length-preserving single-page MediaBox to 0.01-point precision before inspection. This correction preserves content streams and is covered by the dimension/text checks.
- PNG transparency: transparent page/background samples retain alpha zero. JPEG uses the configured background, quality 90, and byte-for-byte comparison to the same pinned Chromium capture.
- Human review in S0012-C84 checked the original bidi fixture at native resolution. S0013-C09 reviewed the new RTL/LTR/auto, resolved-variable and font-weight full-page and text-crop candidates. The owned-asset fixture remains covered by its hosted assertions; the remaining 1B gate evidence and immutable-golden rerun are still required before gate acceptance.

## Performance and resource evidence

Run `50923641784` measured the renderer benchmark on GitHub Actions Ubuntu `26.04.1 LTS`, 4 CPUs, and 16,758,358,016 reported memory bytes (~15.61 GiB); .NET was `10.0.16`, Chromium `161.0.8219.4`.

| Rows | PNG total | JPEG total | PDF total |
|---:|---:|---:|---:|
| 100 | 97.51 s | 87.38 s | 82.92 s |
| 500 | 449.24 s | 431.01 s | 413.44 s |

The 500-row output totals were 9,973,381 bytes PNG, 10,558,188 bytes JPEG and 13,592,583 bytes PDF. Peak testhost-plus-Chromium process-tree RSS was 2,021,640 KiB against the 2,097,152 KiB limit; peak scratch usage was 7,534,990 bytes. A 25-megapixel PNG was accepted and the 25.5-megapixel case rejected. The API p95 was 3.05 ms over 6,483 requests at a nominal 5 requests/second.

The reference plan proposed an 8-GiB host; this hosted runner reported 16 GiB. The 100/500-row times, renderer process-tree RSS and measured API p95 were within their recorded numeric limits, but this run does not establish behavior under total 8-GiB host pressure. RSS starts at the renderer testhost/Chromium tree, not a production Worker/API process pair. At this milestone the concurrent API probe covered `/health/live` and `/api/v1/capabilities`; document list and job-status endpoints are not yet implemented. Keep these as explicit limits when applying the figures to a smaller host or later API surface.

## Interaction experiment

The `/interaction-sandbox` route uses Moveable and Selecto with the schema affine matrix tree as authority. The hosted C80 browser regression checks an RTL shell with an explicitly LTR stage, drag matrix updates, zoom, multi-selection, nested grouping, and matrix-preserving ungroup. The matrix test suite also covers parent/local composition and nested transforms. No document-coordinate RTL mirroring is applied. These checks establish the experiment only; the route is not the production editor and the hosted final-state screenshot was reviewed in S0013-C12.

## Retained artifacts and unresolved scope

- Keep the synthetic section 6.3 fixtures, renderer harness, manifest and frozen goldens. The PSD/ORA fixture is explicitly reference-only and makes no universal fidelity promise.
- Do not treat the single approved bidi golden as visual approval of every fixture. More human review evidence is needed for the remaining shaping and direction cases.
- The measured benchmark host has greater RAM than the proposed reference; process-tree and endpoint-probe limits remain as stated above.
- 1B gate acceptance remains subject to all six gate checks and explicit user review. This ADR records the decision and current evidence, not gate acceptance.
