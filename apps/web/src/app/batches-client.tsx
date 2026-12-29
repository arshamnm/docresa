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
type Filters = { document: string; dataset: string; format: string };
const emptyFilters: Filters = { document: "", dataset: "", format: "" };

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
  const [filters, setFilters] = useState<Filters>(emptyFilters);
  const [applied, setApplied] = useState<Filters>(emptyFilters);
  const [pages, setPages] = useState(1);
  const [cursor, setCursor] = useState<string | null>(null);
  const [initialized, setInitialized] = useState(false);
  const restoreScroll = useRef<number | null>(null);
  const requestRef = useRef<{ key: string; controller: AbortController } | null>(null);
  const lastLoaded = useRef(0);
  const [loadFailed, setLoadFailed] = useState(false);
  const [loading, setLoading] = useState(false);
  const itemRequests = useRef<Record<string, number>>({});
  const load = useCallback(async () => {
    const key = JSON.stringify([applied, pages]);
    if (requestRef.current?.key === key) return;
    requestRef.current?.controller.abort();
    const controller = new AbortController();
    requestRef.current = { key, controller }; setLoading(true);
    try {
      const result: Batch[] = [];
      let next: string | null = null;
      for (let page = 0; page < pages; page++) {
        const query = new URLSearchParams({ limit: "50", paged: "true" });
        for (const [key, value] of Object.entries(applied)) if (value.trim()) query.set(key, value.trim());
        if (next) query.set("cursor", next);
        const response = await csrfFetch(`/api/v1/batches?${query}`, { signal: controller.signal });
        if (!response.ok) throw new Error();
        const body = await response.json() as { items: Batch[]; nextCursor: string | null } | Batch[];
        if (Array.isArray(body)) { result.push(...body); next = null; }
        else { result.push(...body.items); next = body.nextCursor; }
        if (!next) break;
      }
      if (controller.signal.aborted) return;
      setBatches(result); setCursor(next); setError(""); setLoadFailed(false); lastLoaded.current = Date.now();
      if (restoreScroll.current !== null) { const y = restoreScroll.current; restoreScroll.current = null; requestAnimationFrame(() => window.scrollTo(0, y)); }
    } catch { if (!controller.signal.aborted) { setLoadFailed(true); setError("بارگیری تاریخچهٔ تولید انجام نشد. اتصال را بررسی کنید."); } }
    finally { if (requestRef.current?.controller === controller) { requestRef.current = null; setLoading(false); } }
  }, [applied, pages]);
  useEffect(() => {
    const query = new URLSearchParams(window.location.search);
    const initial = { document: query.get("document") ?? "", dataset: query.get("dataset") ?? "", format: query.get("format") ?? "" };
    setFilters(initial); setApplied(initial); setPages(Math.max(1, Math.min(1000, Number(query.get("pages")) || 1)));
    const scroll = sessionStorage.getItem("docresa-batch-scroll");
    if (scroll !== null) { restoreScroll.current = Number(scroll); sessionStorage.removeItem("docresa-batch-scroll"); }
    setInitialized(true);
  }, []);
  useEffect(() => {
    if (!initialized) return;
    const url = new URL(window.location.href);
    for (const [key, value] of Object.entries(applied)) { if (value) url.searchParams.set(key, value); else url.searchParams.delete(key); }
    if (pages > 1) url.searchParams.set("pages", String(pages)); else url.searchParams.delete("pages");
    window.history.replaceState(null, "", url);
    void load();
    return () => { requestRef.current?.controller.abort(); requestRef.current = null; };
  }, [load, initialized, applied, pages]);
  const hasActive = batches.some(batch => batch.status === "queued" || batch.status === "running");
  useEffect(() => {
    if (!initialized) return;
    let timer = 0;
    let disposed = false;
    const schedule = () => {
      window.clearTimeout(timer);
      if (disposed) return;
      if (document.visibilityState === "visible" && (hasActive || loadFailed))
        timer = window.setTimeout(() => { void load().finally(schedule); }, 4000);
    };
    const resume = () => {
      window.clearTimeout(timer);
      if (document.visibilityState === "visible") {
        if (Date.now() - lastLoaded.current < 1000) schedule();
        else void load().finally(schedule);
      }
    };
    schedule();
    document.addEventListener("visibilitychange", resume); window.addEventListener("focus", resume); window.addEventListener("online", resume);
    return () => { disposed = true; window.clearTimeout(timer); document.removeEventListener("visibilitychange", resume); window.removeEventListener("focus", resume); window.removeEventListener("online", resume); };
  }, [initialized, hasActive, loadFailed, load]);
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
    <button className="button" type="button" disabled={loading} onClick={() => void load()}>تازه‌سازی تاریخچه</button>
    <form className="setup-card generation-output" onSubmit={event => { event.preventDefault(); setApplied({ ...filters }); setPages(1); }}>
      <label>نام سند<input value={filters.document} onChange={event => setFilters({ ...filters, document: event.target.value })} /></label>
      <label>نام مجموعه‌داده<input value={filters.dataset} onChange={event => setFilters({ ...filters, dataset: event.target.value })} /></label>
      <label>قالب<select value={filters.format} onChange={event => setFilters({ ...filters, format: event.target.value })}><option value="">همه</option>{["pdf", "png", "jpeg"].map(format => <option key={format} value={format}>{format.toUpperCase()}</option>)}</select></label>
      <button className="button" type="submit">جست‌وجو</button><button className="button" type="button" onClick={() => { setFilters(emptyFilters); setApplied({ ...emptyFilters }); setPages(1); }}>پاک‌کردن فیلترها</button>
    </form>
    {error && <Notice error>{error}</Notice>}
    {batches.length === 0 ? <section className="setup-card"><p>{Object.values(applied).some(Boolean) ? "اجرایی با این فیلترها پیدا نشد." : "هنوز تولید گروهی ثبت نشده است."}</p><Link className="button primary" href="/workspace/generation">تنظیم تولید</Link></section> : batches.map(batch => <section className="setup-card" key={batch.id}>
      <h2>{batch.documentTitle || "سند"} · <bdi>{batch.format?.toUpperCase() || "—"}</bdi></h2>
      <p><bdi>{batch.datasetName || "مجموعه‌داده"}</bdi> · {labels[batch.status] ?? batch.status}</p>
      {batch.submittedAt && Number.isFinite(Date.parse(batch.submittedAt)) && <p><time dateTime={batch.submittedAt}>{new Intl.DateTimeFormat("fa-IR", { timeZone: "Asia/Tehran", dateStyle: "medium", timeStyle: "short" }).format(new Date(batch.submittedAt))}</time> به وقت تهران</p>}
      <progress aria-label="پیشرفت تولید" max={Math.max(1, batch.requestedCount)} value={batch.succeededCount + batch.failedCount + batch.canceledCount} />
      {selectedBatchId === batch.id && <p role="status">جزئیات تولید ثبت‌شده</p>}
      <p>ردیف‌های موفق: {new Intl.NumberFormat("fa-IR").format(batch.succeededCount)} · ناموفق: {new Intl.NumberFormat("fa-IR").format(batch.failedCount)} · لغوشده: {new Intl.NumberFormat("fa-IR").format(batch.canceledCount)} · از {new Intl.NumberFormat("fa-IR").format(batch.requestedCount)}</p>
      {batch.cancellationRequested && <p role="status">درخواست لغو ثبت شده؛ ردیف جاری در حال توقف است.</p>}
      {(() => { const deadline = artifactDeadline(batch.artifactExpiresAt); return deadline && !["queued", "running"].includes(batch.status) && <p>{deadline.expired ? `مهلت دریافت در ${deadline.date} پایان یافت.` : `مهلت دریافت تا ${deadline.date} به وقت تهران · حدود ${new Intl.NumberFormat("fa-IR").format(deadline.hours)} ساعت باقی مانده`}</p>; })()}
      <div className="actions">
        {(batch.status === "queued" || batch.status === "running") && !batch.cancellationRequested && <button className="button" type="button" disabled={busy === batch.id} onClick={() => void cancel(batch.id)}>{busy === batch.id ? "در حال لغو…" : "لغو تولید"}</button>}
        {(batch.status === "completed" || batch.status === "partially_completed") && artifactDeadline(batch.artifactExpiresAt)?.expired === false && <button className="button primary" type="button" disabled={busy === batch.id} onClick={() => void download(batch.id)}>دریافت {new Intl.NumberFormat("fa-IR").format(batch.succeededCount)} گواهی در یک فایل ZIP</button>}
        <button className="button" type="button" aria-expanded={expanded.has(batch.id)} onClick={() => setExpanded(current => { const next = new Set(current); if (next.has(batch.id)) next.delete(batch.id); else next.add(batch.id); return next; })}>{expanded.has(batch.id) ? "بستن ردیف‌ها" : "نمایش ردیف‌ها"}</button>
        <Link className="button" onClick={() => sessionStorage.setItem("docresa-batch-scroll", String(window.scrollY))} href={`/workspace/generation?rerunBatchId=${encodeURIComponent(batch.id)}`}>تنظیم اجرای تازه با همان نسخه‌ها</Link>
      </div>
      {expanded.has(batch.id) && (items[batch.id] ? <ul>{items[batch.id].map(item => <li key={`${item.rowIndex}-${item.outputName}`}><bdi>{item.outputName}</bdi> — {labels[item.status] ?? item.status}{item.errorCode ? <> (<bdi>{item.errorCode}</bdi>)</> : ""}</li>)}</ul> : <p role="status">در حال بارگیری ردیف‌ها…</p>)}
      <details><summary>شناسهٔ اجرا</summary><bdi>{batch.id}</bdi></details>
    </section>)}
    {cursor && <button className="button" type="button" onClick={() => setPages(value => value + 1)}>نمایش اجراهای بیشتر</button>}
  </div>;
}
