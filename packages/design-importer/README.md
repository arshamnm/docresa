# Internal design importer

This package is an internal CLI dependency of the API and worker. It is never an HTTP service. The raster command reads bounded bytes from standard input and writes only a normalized PNG to standard output; JSON metadata or a fixed error code goes to standard error. Callers pass arguments as a process argument array.

`canvas` uses an install script to select a Node-API prebuild or compile node-canvas. The root pnpm configuration explicitly permits that package's build. The runtime needs Node 24, node-canvas 3.2.5, `prlimit` from util-linux, and the Cairo/Pango native libraries selected by the locked node-canvas release. The importer checks image headers and dimensions before native decode, rejects APNG, caps dimensions and output bytes, and runs under a process-tree timeout and OS address-space/CPU limits. Node 24 reserves a multi-gigabyte virtual-memory table at startup, so its address-space ceiling is 8 GiB; the V8 heap remains capped at 128 MiB and the decoder enforces configured pixel and byte limits before and during processing.

License review:

- `canvas@3.2.5`: MIT; its installed license is in the package's `Readme.md` license section.
- Native libraries are installed in the API runtime image from Debian 12. Their upstream terms are Cairo (LGPL-2.1-or-later/MPL-1.1), Pango (LGPL-2.1-or-later), Pixman (MIT), libpng (libpng/zlib), libjpeg-turbo (BSD-style and IJG), giflib (MIT), and librsvg (MPL-2.0). The API Dockerfile builds node-canvas against the same pinned Debian base and installs its runtime libraries. C05 hosted verification records final package versions and checks that their copyright files exist in the non-root runtime image.
- `ag-psd@34.2.8` is already pinned for the later 1E PSD CLI extension; it is not loaded by raster normalization.

The hosted Verify job tests the CLI through the real authenticated asset upload path, in addition to direct CLI tests. Renderer and import processes must not inherit a Docker socket or network access.
