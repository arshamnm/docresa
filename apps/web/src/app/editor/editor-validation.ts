import { validateDocumentV1 } from "../../../../../packages/document-schema/src/validate";
import type { DocresaDocumentV1, Element } from "../../../../../packages/document-schema/src/generated/document-v1";

const SUPPORTED_FONTS = new Set(["vazirmatn", "noto-sans"]);

function collectAssetIds(elements: readonly Element[], ids: Set<string>): void {
  for (const element of elements) {
    if (element.kind === "image" || element.kind === "svg") ids.add(element.assetId);
    if (element.kind === "group") collectAssetIds(element.children, ids);
  }
}

export function validateEditorDocument(document: DocresaDocumentV1): string | null {
  const readyAssetIds = new Set<string>();
  collectAssetIds(document.elements, readyAssetIds);
  if (document.page.background.kind === "image") readyAssetIds.add(document.page.background.assetId);
  const result = validateDocumentV1(document, SUPPORTED_FONTS, readyAssetIds);
  return result.valid ? null : result.errors[0] ?? "schema_invalid";
}
