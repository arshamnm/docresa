import { renderDocument, type DocresaDocumentV1, type OwnedAssetResolver } from "./index.js";
import { fontCodePointRanges } from "./font-coverage.js";

const sampleId = "10000000-0000-4000-a000-000000000001";
const documentV1: DocresaDocumentV1 = {
  schemaVersion: 1,
  page: { width: 794, height: 1123, unit: "px", background: { kind: "color", color: "#ffffff" } },
  variables: [{ id: "20000000-0000-4000-a000-000000000001", key: "recipient", label: "نام", required: true, defaultValue: "مریم" }],
  guides: [],
  elements: [
    { kind: "rectangle", id: sampleId, name: "Frame", visible: true, locked: false, opacity: 1, width: 560, height: 320, transform: [1, 0, 0, 1, 117, 180], fill: "#f5faf9", stroke: "#0e5962", strokeWidth: 2, cornerRadius: 16 },
    { kind: "image", id: "10000000-0000-4000-a000-000000000003", name: "Owned checkmark asset", visible: true, locked: false, opacity: 1, width: 40, height: 40, transform: [1, 0, 0, 1, 377, 435], assetId: "30000000-0000-4000-a000-000000000001", fit: "contain" },
    { kind: "text", id: "10000000-0000-4000-a000-000000000002", name: "Recipient", visible: true, locked: false, opacity: 1, width: 520, height: 80, transform: [1, 0, 0, 1, 137, 250], segments: [{ kind: "literal", text: "گواهی برای " }, { kind: "variable", variableId: "20000000-0000-4000-a000-000000000001" }, { kind: "literal", text: " · Docresa 2026" }], fontId: "vazirmatn", fontSize: 32, fontWeight: 700, color: "#163f46", alignment: "center", direction: "auto", lineHeight: 1.4, wrap: "word", overflow: "clip" },
  ],
};

const ownedAssetId = "30000000-0000-4000-a000-000000000001";
const assetResolver: OwnedAssetResolver = {
  resolve: async assetId => {
    if (assetId !== ownedAssetId) throw new Error("asset_not_found");
    return {
      mediaType: "image/svg+xml",
      dataUrl: "data:image/svg+xml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHdpZHRoPSIzMiIgaGVpZ2h0PSIzMiI+PGNpcmNsZSBjeD0iMTYiIGN5PSIxNiIgcj0iMTMiIGZpbGw9IiMwZTU5NjIiLz48cGF0aCBkPSJNOSAxNmw1IDUgOS0xMCIgZmlsbD0ibm9uZSIgc3Ryb2tlPSJ3aGl0ZSIgc3Ryb2tlLXdpZHRoPSIzIi8+PC9zdmc+",
    };
  },
};
const host = document.getElementById("preview");
const message = document.getElementById("status");
const render = async () => {
  const output = await renderDocument(documentV1, { "20000000-0000-4000-a000-000000000001": "مریم & Alice <test>" }, { supportedFontIds: new Set(["vazirmatn", "noto-sans"]), fontCodePointRanges, assets: assetResolver });
  if (!host) throw new Error("preview_host_missing");
  host.replaceChildren(output.svg);
  if (message) message.textContent = `${output.widthPx} × ${output.heightPx} CSS px; user data is inserted as a text node.`;
  document.dispatchEvent(new Event("docresa-renderer-ready"));
};
void render().catch(error => {
  if (message) message.textContent = `Render failed: ${error instanceof Error ? error.message : "unknown"}`;
});
