# Document fonts

The versioned manifest is `manifest.json`. It is the authoritative mapping from immutable document `fontId` values to bundled files, weights, licenses, sources and checksums. The renderer must resolve only these local assets and must not request a font by user-supplied URL. Document schema v1 exposes weight 400 and 700; both variable files support those exact values without synthetic bold.

## Selected files

- **Vazirmatn v33.003**, variable TrueType. It covers the current Persian/Arabic and Latin reference strings, including Persian and Arabic-Indic digits, combining marks and Farsi punctuation. Upstream release archive SHA-256: `0a9afd41967e6f57096a56a181a23f81a2b999b62f1f2a4e4b26736580854fdb`. Font SHA-256 is in the manifest. Licensed under SIL Open Font License 1.1; see `vazirmatn/OFL.txt`.
- **Noto Sans**, variable TrueType from Google Fonts commit `8b0a1d0f5983c89bc2b93f1b5fb55f9e252744b5`. It covers Latin, Greek, Cyrillic and Vietnamese reference text, but not Arabic/Persian; it is not a fallback for those scripts. Licensed under SIL Open Font License 1.1; see `noto-sans/OFL.txt`.

Use Vazirmatn for Persian/Arabic content. Noto Sans is available for explicitly selected Latin/Greek/Cyrillic/Vietnamese content. The manifest stores inclusive Unicode cmap ranges derived from each exact font file; `src/font-coverage.ts` is checked against that manifest. The shared renderer rejects missing visible glyphs before browser layout and reports their `U+...` values. Control/format characters, newlines and variation selectors are exempt because they do not require visible cmap glyphs. System fallback is not a supported output path. Actual joining, bidi, diacritic placement and PDF embedding/text extraction still depend on rendered fixture checks and human review; file-level cmap coverage alone does not establish those behaviors.

## Reference layout fixtures

`../fixtures/reference-layouts.json` defines the synthetic page and text cases shared by renderer checks. It uses the current schema's unmirrored document coordinate convention and canonical CSS pixels. B05 adds rendered raster/PDF references and captures human shaping review; do not treat this source fixture as a passing golden image.
