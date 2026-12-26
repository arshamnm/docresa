# Design import support

This page records the behavior implemented in the Phase 1 import foundation. A queued upload is not yet a completed import. The worker consumes ORA, PSD, SVG, PNG and JPEG sessions. Do not use `queued` as evidence that a file has been parsed or that its layers can be edited.

## Current upload behavior

`POST /api/v1/design-imports/upload?format=psd|ora|svg|png|jpeg` accepts a bounded raw source body, checks the selected format signature, reserves account storage quota, and stages the source privately. It returns a queued import session. Raw source assets are not readable through the ordinary asset endpoint. The web route `/workspace/imports/new` provides upload progress, status polling, report display, warning acknowledgement, cancellation, and commit controls. Commit becomes usable only after a parser produces a normalized draft and report.

Current parser capability includes the internal PSD CLI and bounded OpenRaster archive reader. Hosted Verify passed ORA, PSD, PNG, JPEG and sanitized SVG worker preview journeys, document commit/readback and worker importer image smoke.

## Implemented parser subset

The PSD CLI accepts PSD version 1, RGB, 8-bit files within configured source, canvas, layer-count, nesting, decoded-byte, process-time and process-memory bounds. It reads layer metadata before pixel data, writes generated PNGs for raster layers, preserves group, visibility, opacity and offset metadata, and proposes native text only for a limited horizontal, unwarped style using configured Vazirmatn or Noto Sans. The worker normalizes and promotes raster layer images, maps supported text and groups to a review draft, and reports degradation or blocking entries. Hosted Verify exercised a real PSD raster layer through preview, commit and document readback. Unsupported text styles are not claimed as editable. PSB and unsupported color modes/bit depths are rejected.

The OpenRaster reader requires `mimetype` and `stack.xml`, disables XML DTDs and external resolution, rejects unsafe or duplicate archive paths, and bounds entry count, archive expansion, compression ratio, canvas, dimensions, nesting and aggregate decoded pixels. It preserves stack hierarchy/order, visibility, opacity and offsets in its parser result. The worker promotes private layer assets with quota accounting and exposes the mapped document draft through an owner-scoped review endpoint. Hosted integration verifies upload, processing, preview, authenticated asset access, commit, document readback and byte-for-byte pixel asset preservation for a raster layer. The generated stack and parser fixtures cover nesting and metadata; multi-layer composited visual fidelity remains unmeasured.

The existing SVG asset sanitizer rebuilds a bounded supported-shape subset. The worker stores that clean vector as a private SVG asset and reports `svg_sanitized_vector_fallback` for acknowledgement. Live SVG text fails with `svg_text_requires_outline`; native SVG text conversion is not implemented. PNG/JPEG design imports use the existing isolated raster normalizer and produce a single editable image layer. Hosted Verify passed these upload, preview and document commit/readback paths.

## Report example

The commit policy expects a validated `entries` array. Every entry has a unique `id`, `code`, `severity`, `result`, `message` and `affectedElementIds` array. Optional `sourcePath` is bounded. A warning must be acknowledged by its exact ID. A warning with `result: "flattened"` additionally requires the separate flattened acknowledgement. A blocking entry or malformed report prevents commit.

```json
{
  "entries": [
    {
      "id": "warning-font-substitution-1",
      "code": "font_substitution",
      "severity": "warning",
      "result": "substituted",
      "message": "A configured substitute font was used.",
      "sourcePath": "Group/Text",
      "affectedElementIds": ["layer-2"]
    }
  ]
}
```

## Error meanings

| Code | Meaning |
| --- | --- |
| `storage_quota_exceeded` | Account storage quota cannot reserve the upload. |
| `invalid_import_format` | The requested format is not supported by the upload route. |
| `invalid_import_signature` | The bytes do not match the requested source format. |
| `import_expired` | The import session expired; commit returns HTTP 410. |
| `import_not_ready` | No normalized draft is available for commit. |
| `import_blocked` | The report contains at least one blocking entry. |
| `import_acknowledgement_required` | One or more warning IDs have not been acknowledged. |
| `flattened_acknowledgement_required` | The report includes a flattened result and the separate confirmation is missing. |
| `invalid_import_report` | The report is malformed, oversized, or outside supported bounds. |
| `svg_text_requires_outline` | Live SVG text is rejected; outline the text before uploading. |
| `svg_sanitized_vector_fallback` | The supported SVG shape subset was rebuilt as a safe private vector image; review and acknowledge the fallback before commit. |
| `invalid_ora` | The OpenRaster archive or one of its layer images is invalid or outside supported limits. |
| `invalid_psd` | The PSD is invalid, unsupported, or outside decoder limits. |
| `invalid_image` | A raster image is invalid, unsupported, or exceeds normalization limits. |

The PSD CLI also emits fixed parser codes such as `unsupported_psd_version`, `unsupported_psd_color_mode`, `psd_canvas_limit`, `psd_layer_count_limit`, `psd_layer_depth_limit`, `psd_layer_dimensions_limit` and `psd_decoded_bytes_limit`. These are parser diagnostics and are not yet mapped into user-facing session reports.

## Phase 1 measured limits

- Saved datasets accept at most 500 rows and 100 columns. A generation batch selects at most 500 rows. Per-cell and document text limits are enforced from the active configuration; see `config/docresa.example.json` for the shipped values.
- The configured raster output ceiling is 25 megapixels. The final 1G probe accepted a 5000×5000 PNG at 96 DPI and rejected 5100×5000. PNG/JPEG/PDF batch outputs produced 500 distinct byte hashes per format.
- The corrected 500-row benchmark in [S0017-C164](../tracking/sessions/S0017.md#s0017-c164) recorded 100-row checkpoint totals of 78.23 s PNG, 77.69 s JPEG and 73.53 s PDF; 500-row totals were 384.90 s, 387.61 s and 371.36 s respectively. Peak process-tree RSS was 1,528,868 KiB against the 2 GiB budget; peak scratch was 7,653,444 bytes; the 5 requests/second probe measured 3.27 ms p95 for `/health/live` and capabilities. The probe does not represent document-list or batch-status latency.
- First/middle/last sample files for PNG, JPEG and PDF were inspected. PDF samples were single-page A4 with the expected mixed Persian/Latin row identifiers. The benchmark demonstrates these fixtures and limits on the recorded hosted runner; it is not a customer-file fidelity guarantee.
- PSD support remains PSD v1, RGB, 8-bit and bounded by source/canvas/layer/depth/decoded-byte/time/memory settings. PSB, unsupported color modes/bit depths, unsupported text styles and warped text are rejected or reported. General PSD fidelity is not promised.
- ORA preserves supported hierarchy/metadata and raster layer assets; multi-layer composited visual fidelity remains unmeasured. Native SVG text conversion is unsupported; only the sanitizer's supported shape subset can be committed as an acknowledged vector fallback. PNG/JPEG imports are one editable image layer.

## Fidelity evidence and gaps

Hosted Verify covers PSD CLI resource-limit fixtures, OpenRaster archive bounds and generated stack fixtures, import report policy, upload privacy, ORA/PSD/PNG/SVG worker journeys, document commit/readback, duplicate commit, running-worker cancellation and exact quota cleanup. Raster normalization preserves PNG bytes, including transparent pixels; the PSD raster fixture is checked pixel-for-pixel, and the ORA integration compares the retrieved layer bytes with the PNG stored in the archive. Expired-lease recovery is exercised by seeding the persisted state left after interruption and verifying worker reclaim and output replacement; the test does not forcibly terminate a live process. These checks do not measure customer-file or multi-layer composited PSD/ORA visual fidelity. Native SVG text conversion is unsupported. Phase 1E gate checks remain unrun and review-deferred until Phase 1 implementation ends.
