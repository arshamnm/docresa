# Design import support

This page records the behavior implemented in the Phase 1 import foundation. A queued upload is not yet a completed import. The worker consumes ORA sessions only; PSD, SVG, PNG and JPEG sessions remain queued. Do not use `queued` as evidence that a file has been parsed or that its layers can be edited.

## Current upload behavior

`POST /api/v1/design-imports/upload?format=psd|ora|svg|png|jpeg` accepts a bounded raw source body, checks the selected format signature, reserves account storage quota, and stages the source privately. It returns a queued import session. Raw source assets are not readable through the ordinary asset endpoint. The web route `/workspace/imports/new` provides upload progress, status polling, report display, warning acknowledgement, cancellation, and commit controls. Commit becomes usable only after a parser produces a normalized draft and report.

Current parser capability includes the internal PSD CLI and bounded OpenRaster archive reader. ORA uploads can complete the worker normalization and review-preview journey. PNG/JPEG, PSD and sanitized SVG worker paths are implemented and await hosted verification.

## Implemented parser subset

The PSD CLI accepts PSD version 1, RGB, 8-bit files within configured source, canvas, layer-count, nesting, decoded-byte, process-time and process-memory bounds. It reads layer metadata before pixel data, writes generated PNGs for raster layers, preserves group, visibility, opacity and offset metadata, and proposes native text only for a limited horizontal, unwarped style using configured Vazirmatn or Noto Sans. The worker normalizes and promotes raster layer images, maps supported text and groups to a review draft, and reports degradation or blocking entries. Hosted end-to-end PSD verification is pending. Unsupported text styles are not claimed as editable. PSB and unsupported color modes/bit depths are rejected.

The OpenRaster reader requires `mimetype` and `stack.xml`, disables XML DTDs and external resolution, rejects unsafe or duplicate archive paths, and bounds entry count, archive expansion, compression ratio, canvas, dimensions, nesting and aggregate decoded pixels. It preserves stack hierarchy/order, visibility, opacity and offsets in its parser result. The worker normalizes each ORA layer, promotes the result to private assets with quota accounting, and exposes the mapped document draft through an owner-scoped review endpoint. The hosted integration journey verifies upload, processing, preview and authenticated asset access. Save/reopen/render fidelity is not yet verified.

The existing SVG asset sanitizer rebuilds a bounded supported-shape subset. The worker stores that clean vector as a private SVG asset and reports `svg_sanitized_vector_fallback` for acknowledgement. Live SVG text fails with `svg_text_requires_outline`; native SVG text conversion is not implemented. PNG/JPEG design imports are wired to the existing isolated raster normalizer and are intended to produce a single editable image layer. Hosted end-to-end verification is pending for these new worker paths.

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

## Fidelity evidence and gaps

Hosted Verify covers PSD CLI resource-limit fixtures, OpenRaster archive bounds and generated stack fixtures, import report policy, upload privacy, ORA worker normalization and review-preview journey, and session expiry behavior. These checks establish an ORA review path, but not save/reopen/render fidelity. There is no representative supported PSD/ORA customer-file fidelity evidence, no worker interruption or normalized-output cleanup journey, and no native SVG text conversion. Phase 1E fidelity and security acceptance remains open until those paths are connected and exercised.
