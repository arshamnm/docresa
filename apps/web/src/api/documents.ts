import { csrfFetch } from "./csrf";

export type DocumentDesign = {
  schemaVersion: 1;
  page: {
    width: number;
    height: number;
    unit: "mm" | "px";
    background:
      | { kind: "transparent" }
      | { kind: "color"; color: string }
      | { kind: "image"; assetId: string; fit: "contain" | "cover" };
  };
  elements: unknown[];
  variables: unknown[];
  guides: Array<{ axis: "x" | "y"; position: number }>;
};

export type PersistedDocument = {
  id: string;
  title: string;
  currentRevisionId: string;
  version: number | string;
  createdAt: string;
  updatedAt: string;
  eTag: string;
  design: DocumentDesign;
};

export type DocumentSaveResult = {
  documentId: string;
  revisionId: string;
  revisionNumber: number | string;
  eTag: string;
  savedAt: string;
};

export class DocumentApiError extends Error {
  constructor(readonly status: number, message: string) {
    super(message);
    this.name = "DocumentApiError";
  }
}

export async function loadDocument(documentId: string): Promise<PersistedDocument> {
  const response = await fetch(`/api/v1/documents/${encodeURIComponent(documentId)}`, {
    credentials: "include",
    cache: "no-store",
  });
  if (!response.ok) throw new DocumentApiError(response.status, "بارگیری سند انجام نشد.");
  return await response.json() as PersistedDocument;
}

export async function saveDocumentRevision(
  documentId: string,
  design: DocumentDesign,
  eTag: string,
  clientSaveId: string,
): Promise<DocumentSaveResult> {
  const response = await csrfFetch(`/api/v1/documents/${encodeURIComponent(documentId)}/revisions`, {
    method: "POST",
    headers: { "Content-Type": "application/json", "If-Match": eTag },
    body: JSON.stringify({ clientSaveId, design }),
  });
  if (!response.ok) throw new DocumentApiError(response.status, "ذخیرهٔ سند انجام نشد.");
  return await response.json() as DocumentSaveResult;
}
