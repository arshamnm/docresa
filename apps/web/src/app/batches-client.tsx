"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { csrfFetch } from "../api/csrf";
import { Heading, Notice } from "./components";

type Batch = {
  id: string; status: string; requestedCount: number; pendingCount: number; runningCount: number;
  succeededCount: number; failedCount: number; canceledCount: number; version: number;
  documentRevisionId: string; datasetRevisionId: string; cancellationRequested: boolean; retainUntil: string;
  artifactExpiresAt: string | null;
};
type Item = { rowIndex: number; outputName: string; status: string; attemptCount: number; errorCode: string | null };
const labels: Record<string, string> = { queued: "در صف", running: "در حال تولید", completed: "تکمیل شد", partially_completed: "تکمیل بخشی از ردیف‌ها", failed: "ناموفق", canceled: "لغو شد", pending: "در انتظار", succeeded: "موفق" };

export function BatchHistoryPage() {
  const [batches, setBatches] = useState<Batch[]>([]);
  const [items, setItems] = useState<Record<string, Item[]>>({});
  const [error, setError] = useState("");
  const [busy, setBusy] = useState<string | null>(null);
  const [selectedBatchId, setSelectedBatchId] = useState<string | null>(null);
  const load = useCallback(async () => {
    try {
      const response = await csrfFetch("/api/v1/batches?limit=50");
      if (!response.ok) throw new Error();
      setBatches(await response.json() as Batch[]); setError("");
    } catch { setError("بارگیری تاریخچهٔ تولید انجام نشد. اتصال را بررسی کنید."); }
  }, []);
  useEffect(() => { void load(); const timer = window.setInterval(() => void load(), 4000); return () => window.clearInterval(timer); }, [load]);
  useEffect(() => {
    const id = new URLSearchParams(window.location.search).get("batchId");
    if (!id || !/^[0-9a-f-]{36}$/i.test(id)) return;
    setSelectedBatchId(id);
    void csrfFetch("/api/v1/batches/" + id + "/items").then(async response => {
      if (!response.ok) throw new Error();
      const rows = await response.json() as Item[];
      setItems(current => ({ ...current, [id]: rows }));
    }).catch(() => setError("بارگیری جزئیات ردیف‌ها انجام نشد."));
  }, []);

  async function showItems(id: string) {
    try {
      const response = await csrfFetch(`/api/v1/batches/${id}/items`);
      if (!response.ok) throw new Error();
      const result = await response.json() as Item[];
      setItems(current => ({ ...current, [id]: result }));
    } catch { setError("بارگیری جزئیات ردیف‌ها انجام نشد."); }
  }
  async function cancel(id: string) {
    setBusy(id);
    try { const response = await csrfFetch(`/api/v1/batches/${id}/cancel`, { method: "POST" }); if (!response.ok) throw new Error(); await load(); }
    catch { setError("لغو تولید ثبت نشد. دوباره تلاش کنید."); }
    finally { setBusy(null); }
  }

  async function download(id: string) {
    setBusy(id);
    try {
      const response = await csrfFetch(`/api/v1/batches/${id}/artifact`);
      if (!response.ok || !response.headers.get("content-type")?.includes("application/zip")) throw new Error();
      const url = URL.createObjectURL(await response.blob());
      const link = document.createElement("a");
      link.href = url;
      link.download = `batch_${id.replaceAll("-", "")}.zip`;
      link.click();
      window.setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch { setError("دریافت فایل ZIP انجام نشد. وضعیت و زمان نگهداری فایل را بررسی کنید."); }
    finally { setBusy(null); }
  }

  return <div className="stack-form"><Heading title="تاریخچهٔ تولید" description="وضعیت ردیف‌ها و فایل‌های آمادهٔ دریافت" />
    {error && <Notice error>{error}</Notice>}
    {batches.length === 0 ? <section className="setup-card"><p>هنوز تولید گروهی ثبت نشده است.</p><Link className="button primary" href="/workspace/generation">تنظیم تولید</Link></section> : batches.map(batch => <section className="setup-card" key={batch.id}>
      <h2>{labels[batch.status] ?? batch.status}</h2>
      {selectedBatchId === batch.id && <p role="status">جزئیات تولید ثبت‌شده</p>}
      <p>ردیف‌های موفق: {batch.succeededCount} · ناموفق: {batch.failedCount} · لغوشده: {batch.canceledCount} · از {batch.requestedCount}</p>
      {batch.cancellationRequested && <p role="status">درخواست لغو ثبت شده؛ ردیف جاری در حال توقف است.</p>}
      {batch.artifactExpiresAt && <p>فایل تا {new Date(batch.artifactExpiresAt).toLocaleString("fa-IR")} نگهداری می‌شود{Date.parse(batch.artifactExpiresAt) <= Date.now() ? "؛ دریافت آن منقضی شده است." : ""}</p>}
      <div className="actions">
        {(batch.status === "queued" || batch.status === "running") && !batch.cancellationRequested && <button className="button" type="button" disabled={busy === batch.id} onClick={() => void cancel(batch.id)}>{busy === batch.id ? "در حال لغو…" : "لغو تولید"}</button>}
        {(batch.status === "completed" || batch.status === "partially_completed") && batch.artifactExpiresAt && Date.parse(batch.artifactExpiresAt) > Date.now() && <button className="button primary" type="button" disabled={busy === batch.id} onClick={() => void download(batch.id)}>دریافت ZIP</button>}
        <button className="button" type="button" onClick={() => void showItems(batch.id)}>{items[batch.id] ? "تازه‌سازی ردیف‌ها" : "نمایش ردیف‌ها"}</button>
        <Link className="button" href={`/workspace/generation?rerunBatchId=${encodeURIComponent(batch.id)}`}>تنظیم اجرای تازه با همان نسخه‌ها</Link>
      </div>
      {items[batch.id] && <ul>{items[batch.id].map(item => <li key={`${item.rowIndex}-${item.outputName}`}>{item.outputName} — {labels[item.status] ?? item.status}{item.errorCode ? ` (${item.errorCode})` : ""}</li>)}</ul>}
    </section>)}
  </div>;
}
