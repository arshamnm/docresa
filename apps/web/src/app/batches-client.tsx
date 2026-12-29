"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import Link from "next/link";
import { csrfFetch } from "../api/csrf";
import { Heading, Notice } from "./components";

type Batch = {
  id: string; status: string; requestedCount: number; pendingCount: number; runningCount: number;
  succeededCount: number; failedCount: number; canceledCount: number; version: number;
  documentRevisionId: string; datasetRevisionId: string; cancellationRequested: boolean; retainUntil: string;
  artifactExpiresAt: string | null;
  documentTitle?: string | null; datasetName?: string | null; submittedAt?: string | null; format?: string | null;
};
type Item = { rowIndex: number; outputName: string; status: string; attemptCount: number; errorCode: string | null };
const labels: Record<string, string> = { queued: "در صف", running: "در حال تولید", completed: "تکمیل شد", partially_completed: "تکمیل بخشی از ردیف‌ها", failed: "ناموفق", canceled: "لغو شد", pending: "در انتظار", succeeded: "موفق" };

export function artifactDeadline(value: string | null, now = Date.now()) {
  const time = value ? Date.parse(value) : NaN;
  if (!Number.isFinite(time) || time < Date.UTC(2000, 0, 1)) return null;
  const date = new Intl.DateTimeFormat("fa-IR", { timeZone: "Asia/Tehran", dateStyle: "medium", timeStyle: "short" }).format(time);
  const hours = Math.max(0, Math.ceil((time - now) / 3600000));
  return { date, expired: time <= now, hours };
}

export function BatchHistoryPage() {
  const [batches, setBatches] = useState<Batch[]>([]);
  const [items, setItems] = useState<Record<string, Item[]>>({});
  const [error, setError] = useState("");
  const [busy, setBusy] = useState<string | null>(null);
  const [selectedBatchId, setSelectedBatchId] = useState<string | null>(null);
  const [expanded, setExpanded] = useState<Set<string>>(new Set());
  const itemRequests = useRef<Record<string, number>>({});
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
    setExpanded(new Set([id]));
  }, []);

  const showItems = useCallback(async (id: string) => {
    const request = (itemRequests.current[id] ?? 0) + 1;
    itemRequests.current[id] = request;
    try {
      const response = await csrfFetch(`/api/v1/batches/${id}/items`);
      if (!response.ok) throw new Error();
      const result = await response.json() as Item[];
      if (itemRequests.current[id] === request) setItems(current => ({ ...current, [id]: result }));
    } catch { setError("بارگیری جزئیات ردیف‌ها انجام نشد."); }
  }, []);
  const expandedVersion = batches.filter(batch => expanded.has(batch.id)).map(batch => `${batch.id}:${batch.version}:${batch.status}:${batch.succeededCount}:${batch.failedCount}:${batch.canceledCount}`).join("|");
  useEffect(() => {
    for (const entry of expandedVersion.split("|")) if (entry) void showItems(entry.split(":")[0]);
  }, [expandedVersion, showItems]);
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
      const disposition = response.headers.get("content-disposition") ?? "";
      const encoded = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1];
      const plain = /filename="?([^";]+)"?/i.exec(disposition)?.[1];
      let name = plain ?? `batch_${id.replaceAll("-", "")}.zip`;
      if (encoded) { try { name = decodeURIComponent(encoded); } catch { /* use fallback */ } }
      link.download = name;
      link.click();
      window.setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch { setError("دریافت فایل ZIP انجام نشد. وضعیت و زمان نگهداری فایل را بررسی کنید."); }
    finally { setBusy(null); }
  }

  return <div className="stack-form"><Heading title="تاریخچهٔ تولید" description="وضعیت ردیف‌ها و فایل‌های آمادهٔ دریافت" />
    {error && <Notice error>{error}</Notice>}
    {batches.length === 0 ? <section className="setup-card"><p>هنوز تولید گروهی ثبت نشده است.</p><Link className="button primary" href="/workspace/generation">تنظیم تولید</Link></section> : batches.map(batch => <section className="setup-card" key={batch.id}>
      <h2>{batch.documentTitle || "سند"} · <bdi>{batch.format?.toUpperCase() || "—"}</bdi></h2>
      <p>{batch.datasetName || "مجموعه‌داده"} · {labels[batch.status] ?? batch.status}</p>
      {batch.submittedAt && Number.isFinite(Date.parse(batch.submittedAt)) && <p><time dateTime={batch.submittedAt}>{new Intl.DateTimeFormat("fa-IR", { timeZone: "Asia/Tehran", dateStyle: "medium", timeStyle: "short" }).format(new Date(batch.submittedAt))}</time> به وقت تهران</p>}
      <progress aria-label="پیشرفت تولید" max={Math.max(1, batch.requestedCount)} value={batch.succeededCount + batch.failedCount + batch.canceledCount} />
      {selectedBatchId === batch.id && <p role="status">جزئیات تولید ثبت‌شده</p>}
      <p>ردیف‌های موفق: {batch.succeededCount} · ناموفق: {batch.failedCount} · لغوشده: {batch.canceledCount} · از {batch.requestedCount}</p>
      {batch.cancellationRequested && <p role="status">درخواست لغو ثبت شده؛ ردیف جاری در حال توقف است.</p>}
      {(() => { const deadline = artifactDeadline(batch.artifactExpiresAt); return deadline && !["queued", "running"].includes(batch.status) && <p>{deadline.expired ? `مهلت دریافت در ${deadline.date} پایان یافت.` : `مهلت دریافت تا ${deadline.date} به وقت تهران · حدود ${new Intl.NumberFormat("fa-IR").format(deadline.hours)} ساعت باقی مانده`}</p>; })()}
      <div className="actions">
        {(batch.status === "queued" || batch.status === "running") && !batch.cancellationRequested && <button className="button" type="button" disabled={busy === batch.id} onClick={() => void cancel(batch.id)}>{busy === batch.id ? "در حال لغو…" : "لغو تولید"}</button>}
        {(batch.status === "completed" || batch.status === "partially_completed") && artifactDeadline(batch.artifactExpiresAt)?.expired === false && <button className="button primary" type="button" disabled={busy === batch.id} onClick={() => void download(batch.id)}>دریافت {new Intl.NumberFormat("fa-IR").format(batch.succeededCount)} گواهی در یک فایل ZIP</button>}
        <button className="button" type="button" aria-expanded={expanded.has(batch.id)} onClick={() => setExpanded(current => { const next = new Set(current); if (next.has(batch.id)) next.delete(batch.id); else next.add(batch.id); return next; })}>{expanded.has(batch.id) ? "بستن ردیف‌ها" : "نمایش ردیف‌ها"}</button>
        <Link className="button" href={`/workspace/generation?rerunBatchId=${encodeURIComponent(batch.id)}`}>تنظیم اجرای تازه با همان نسخه‌ها</Link>
      </div>
      {expanded.has(batch.id) && (items[batch.id] ? <ul>{items[batch.id].map(item => <li key={`${item.rowIndex}-${item.outputName}`}>{item.outputName} — {labels[item.status] ?? item.status}{item.errorCode ? ` (${item.errorCode})` : ""}</li>)}</ul> : <p role="status">در حال بارگیری ردیف‌ها…</p>)}
      <details><summary>شناسهٔ اجرا</summary><bdi>{batch.id}</bdi></details>
    </section>)}
  </div>;
}
