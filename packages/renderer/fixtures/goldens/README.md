# Approved renderer raster references

`bidi-mixed-line.full.png` and `bidi-mixed-line.text.png` are frozen schema-v1 reference outputs from the separately pinned Chromium context described in `manifest.json`. The full 320×160 page and 240×80 text-region crop are compared independently with a 0.5% changed-pixel budget at a per-channel threshold of 16/255. The comparison never updates these files automatically; inspect a candidate and review its shaping before intentionally replacing the references.
