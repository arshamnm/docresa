import { csrfFetch } from "./csrf";
import type { DocresaDocumentV1 } from "../../../../packages/document-schema/src/generated/document-v1";

export type DocumentDesign = DocresaDocumentV1;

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

export async function renameDocument(documentId: string, title: string, eTag: string): Promise<{ title: string; eTag: string }> {
  const response = await csrfFetch(`/api/v1/documents/${encodeURIComponent(documentId)}`, {
    method: "PATCH",
    headers: { "Content-Type": "application/json", "If-Match": eTag },
    body: JSON.stringify({ title }),
  });
  if (!response.ok) throw new DocumentApiError(response.status, "تغییر عنوان سند انجام نشد.");
  return await response.json() as { title: string; eTag: string };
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
