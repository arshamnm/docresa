# Internal design importer

This package is an internal CLI dependency of the API and worker. It is never an HTTP service. The raster command reads bounded bytes from standard input and writes only a normalized PNG to standard output; JSON metadata or a fixed error code goes to standard error. Callers pass arguments as a process argument array.

`canvas` uses an install script to select a Node-API prebuild or compile node-canvas. The root pnpm configuration explicitly permits that package's build. The runtime needs Node 24, node-canvas 3.2.5, `prlimit` from util-linux, and the Cairo/Pango native libraries selected by the locked node-canvas release. The importer checks image headers and dimensions before native decode, rejects APNG, caps dimensions and output bytes, and runs under a process-tree timeout and OS address-space/CPU limits. Node 24 reserves a multi-gigabyte virtual-memory table at startup, so its address-space ceiling is 8 GiB; the V8 heap remains capped at 128 MiB and the decoder enforces configured pixel and byte limits before and during processing.

License review:

- `canvas@3.2.5`: MIT; its installed license is in the package's `Readme.md` license section.
- Native libraries are installed in the API runtime image from Debian 12. Their upstream terms are Cairo (LGPL-2.1-or-later/MPL-1.1), Pango (LGPL-2.1-or-later), Pixman (MIT), libpng (libpng/zlib), libjpeg-turbo (BSD-style and IJG), giflib (MIT), and librsvg (MPL-2.0). The API Dockerfile builds node-canvas against the same pinned Debian base and installs its runtime libraries. C05 hosted verification records final package versions and checks that their copyright files exist in the non-root runtime image.
- `ag-psd@34.2.8` is already pinned for the later 1E PSD CLI extension; it is not loaded by raster normalization.

The hosted Verify job tests the CLI through the real authenticated asset upload path, in addition to direct CLI tests. Renderer and import processes must not inherit a Docker socket or network access.


## PSD import CLI

`import:psd` reads the bounded source through standard input and takes maximum source bytes, maximum decoded bytes, and a generated empty output directory as arguments. It preflights the PSD header (version 1, RGB, 8-bit), runs a metadata-only `ag-psd` pass, validates canvas/layer/mask dimensions, nesting, count and decoded-byte budget, then runs the pixel decode pass under the same total memory cap. Raster layer PNGs are written with generated `layer-00000.png` names; stdout returns a bounded manifest with hierarchy/visibility/opacity/offsets, text candidates and warnings. PSB and unsupported bit depths/color modes are rejected.

Simple horizontal text is converted to the v1 native text element only when geometry, font and style are representable. The initial mapping recognizes configured Vazirmatn and Noto Sans; unsupported text typography is reported for later fallback policy, not claimed as editable. This CLI does not publish assets or create documents; the API/worker lifecycle handles those operations.

License review: `ag-psd@34.2.8` is pinned and MIT licensed (license text in the installed package). The PSD decoder runs in the same non-root importer image and process resource wrapper as the existing raster normalization CLI. Hosted fixture tests invoke it through `prlimit` with a fixed process-tree address-space ceiling, CPU limit, V8 heap cap and a subprocess timeout.

## OpenRaster handling

The API-side `OraArchiveReader` uses .NET `ZipArchive` and an XML reader with DTD processing disabled, no resolver and a document-size cap. It requires the exact `mimetype` and `stack.xml` entries, rejects duplicate or unsafe archive paths, enforces entry/count/expanded-byte/compression-ratio limits, and only opens one-level `data/*.png` layer paths. Canvas and PNG header dimensions, aggregate decoded pixel bytes, layer count, nesting, offsets, opacity and visibility are bounded. Stack children are returned in XML order, which represents OpenRaster's top-to-bottom paint order; groups remain groups. Unsupported composite operations are surfaced as warning codes, and `mergedimage.png` is retained as a possible confirmed flattened fallback. Layer PNGs stay private and must pass the existing C05 raster normalizer before promotion or preview.
