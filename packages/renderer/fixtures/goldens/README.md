# Approved renderer raster references

The references in this directory are frozen outputs from the separately pinned Chromium context described in `manifest.json`. Full-page captures and text-region crops are compared independently with a 0.5% changed-pixel budget at a per-channel threshold of 16/255. Comparisons never update these files automatically; inspect each candidate and review its shaping before intentionally replacing references.

- `bidi-mixed-line` covers a mixed Farsi/English line (320×160 page; 240×80 crop).
- `section-6-3-directions-variables` covers RTL, LTR, auto direction and resolved mixed-script values (500×260 page; 480×240 crop).
- `section-6-3-font-weights` covers Vazirmatn and Noto Sans at weights 400 and 700 (500×148 page; 480×132 crop).
