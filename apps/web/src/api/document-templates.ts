import { csrfFetch } from "./csrf";
import type { DocumentDesign } from "./documents";

export type DocumentTemplate = { id: string; title: string; design: DocumentDesign };
export type TemplatePage = { items: DocumentTemplate[]; nextOffset: number | null };

export async function searchDocumentTemplates(search = "", offset = 0, limit = 12, signal?: AbortSignal): Promise<TemplatePage> {
  const query = new URLSearchParams({ search, offset: String(offset), limit: String(limit) });
  const response = await fetch(`/api/v1/document-templates?${query}`, { credentials: "include", cache: "no-store", signal });
  if (!response.ok) throw new Error("بارگیری قالب‌ها انجام نشد. دوباره تلاش کنید.");
  return await response.json() as TemplatePage;
}

export async function createDocumentFromTemplate(templateId: string): Promise<string> {
  const response = await csrfFetch("/api/v1/documents/from-template", {
    method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ templateId }),
  });
  if (!response.ok) throw new Error(response.status === 413 ? "فضای ذخیره‌سازی کافی نیست." : "ساخت سند از قالب انجام نشد. دوباره تلاش کنید.");
  const document = await response.json() as { id: string };
  return document.id;
}
