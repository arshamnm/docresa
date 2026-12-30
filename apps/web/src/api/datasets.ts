import { csrfFetch } from "./csrf";

export type DatasetTable = {
  schemaVersion: 1;
  columns: { id: string; header: string }[];
  rows: string[][];
};

export type DatasetSummary = {
  id: string;
  name: string;
  sourceDocumentId: string | null;
  currentRevisionId: string;
  version: number | string;
  createdAt: string;
  updatedAt: string;
  eTag: string;
};

export type DatasetDocument = DatasetSummary & { data: DatasetTable };

export class DatasetApiError extends Error {
  constructor(readonly status: number, message: string) {
    super(message);
    this.name = "DatasetApiError";
  }
}

export async function listDatasets(search = "", cursor?: string) {
  const query = new URLSearchParams({ limit: "50" });
  if (search.trim()) query.set("search", search.trim());
  if (cursor) query.set("cursor", cursor);
  const response = await fetch(`/api/v1/datasets?${query}`, { credentials: "include", cache: "no-store" });
  if (!response.ok) throw new DatasetApiError(response.status, "فهرست مجموعه‌داده‌ها بارگیری نشد.");
  return await response.json() as { items: DatasetSummary[]; nextCursor: string | null };
}

export async function loadDataset(id: string) {
  const response = await fetch(`/api/v1/datasets/${encodeURIComponent(id)}`, { credentials: "include", cache: "no-store" });
  if (!response.ok) throw new DatasetApiError(response.status, "مجموعه‌داده بارگیری نشد.");
  return await response.json() as DatasetDocument;
}

export async function listDatasetsForGeneration() {
  const response = await fetch("/api/v1/datasets?limit=100", { credentials: "include", cache: "no-store" });
  if (!response.ok) throw new DatasetApiError(response.status, "فهرست مجموعه‌داده‌ها بارگیری نشد.");
  return await response.json() as { items: DatasetSummary[]; nextCursor: string | null };
}

export async function createDataset(name: string) {
  const response = await csrfFetch("/api/v1/datasets", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ name }),
  });
  if (!response.ok) throw new DatasetApiError(response.status, "ساخت مجموعه‌داده انجام نشد.");
  return await response.json() as DatasetDocument;
}

export async function renameDataset(id: string, name: string, eTag: string) {
  const response = await csrfFetch(`/api/v1/datasets/${encodeURIComponent(id)}`, {
    method: "PATCH",
    headers: { "Content-Type": "application/json", "If-Match": eTag },
    body: JSON.stringify({ name }),
  });
  if (!response.ok) throw new DatasetApiError(response.status, response.status === 412 ? "این مجموعه‌داده در جای دیگری تغییر کرده است." : "تغییر نام انجام نشد.");
  return await response.json() as DatasetSummary;
}

export async function deleteDataset(id: string, eTag: string) {
  const response = await csrfFetch(`/api/v1/datasets/${encodeURIComponent(id)}`, {
    method: "DELETE", headers: { "If-Match": eTag },
  });
  if (!response.ok) throw new DatasetApiError(response.status, response.status === 412
    ? "مجموعه‌داده تغییر کرده است. نسخهٔ تازه را بارگیری و دوباره بررسی کنید."
    : response.status === 404 ? "مجموعه‌داده دیگر در دسترس نیست." : "حذف مجموعه‌داده انجام نشد. دوباره تلاش کنید.");
}

export async function saveDataset(id: string, data: DatasetTable, eTag: string, clientSaveId: string) {
  const response = await csrfFetch(`/api/v1/datasets/${encodeURIComponent(id)}/revisions`, {
    method: "POST",
    headers: { "Content-Type": "application/json", "If-Match": eTag },
    body: JSON.stringify({ clientSaveId, data }),
  });
  if (!response.ok) throw new DatasetApiError(response.status, response.status === 412 ? "نسخهٔ ذخیره‌شده در نشست دیگری تغییر کرده است." : "ذخیرهٔ مجموعه‌داده انجام نشد.");
  const body = await response.json() as { datasetId: string; revisionId: string; revisionNumber: number | string; eTag: string; savedAt: string };
  return { ...body, eTag: response.headers.get("ETag") ?? body.eTag };
}
