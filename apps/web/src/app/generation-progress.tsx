"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { csrfFetch } from "../api/csrf";
import { WizardFrame } from "./generation-wizard";

type Batch = { id: string; status: string; requestedCount: number; succeededCount: number; failedCount: number;
  canceledCount: number; cancellationRequested: boolean; artifactExpiresAt: string | null };
type Item = { rowIndex: number; outputName: string; status: string; errorCode: string | null };
const labels: Record<string, string> = { pending: "در انتظار", running: "در حال پردازش", succeeded: "آماده", failed: "ناموفق", canceled: "لغو شد" };
const terminal = (status: string) => !["queued", "running"].includes(status);

export function GenerationProgress() {
  const [id, setId] = useState("");
  const [batch, setBatch] = useState<Batch | null>(null);
  const [items, setItems] = useState<Item[]>([]);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    const value = new URLSearchParams(window.location.search).get("batchId") ?? "";
    if (/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value)) setId(value);
    else setError("شناسهٔ تولید معتبر نیست.");
  }, []);
  const refresh = useCallback(async (signal?: AbortSignal) => {
    if (!id) return null;
    const responses = await Promise.all(["", "/items"].map(suffix => fetch(`/api/v1/batches/${id}${suffix}`, { credentials: "include", cache: "no-store", signal })));
    if (responses.some(response => !response.ok)) throw new Error();
    const [next, rows] = await Promise.all([responses[0].json() as Promise<Batch>, responses[1].json() as Promise<Item[]>]);
    if (!signal?.aborted) { setBatch(next); setItems(rows); setError(""); }
    return next;
  }, [id]);
  useEffect(() => {
    if (!id) return;
    const controller = new AbortController();
    let timer: number;
    const poll = async () => {
      let done = false;
      try { const next = await refresh(controller.signal); done = Boolean(next && terminal(next.status)); }
      catch { if (!controller.signal.aborted) setError("تازه‌سازی وضعیت انجام نشد. تلاش دوباره انجام می‌شود."); }
      if (!done && !controller.signal.aborted) timer = window.setTimeout(() => void poll(), 2000);
    };
    void poll();
    return () => { controller.abort(); window.clearTimeout(timer); };
  }, [id, refresh]);
  async function cancel() {
    setBusy(true);
    try {
      const response = await csrfFetch(`/api/v1/batches/${id}/cancel`, { method: "POST" });
      if (!response.ok) throw new Error();
      await refresh();
    } catch { setError("لغو تولید انجام نشد."); } finally { setBusy(false); }
  }
  async function download() {
    setBusy(true);
    try {
      const response = await csrfFetch(`/api/v1/batches/${id}/artifact`);
      if (!response.ok || !response.headers.get("content-type")?.includes("application/zip")) throw new Error();
      const url = URL.createObjectURL(await response.blob());
      const link = document.createElement("a"); link.href = url; link.download = `documents-${id}.zip`; link.click();
      window.setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch { setError("دریافت فایل ZIP انجام نشد. زمان نگهداری فایل را بررسی کنید."); } finally { setBusy(false); }
  }
  const count = batch ? batch.succeededCount + batch.failedCount + batch.canceledCount : 0;
  const percent = batch?.requestedCount ? Math.min(100, Math.round(count / batch.requestedCount * 100)) : 0;
  const number = (n: number) => new Intl.NumberFormat("fa-IR").format(n);
  const available = batch?.artifactExpiresAt && Date.parse(batch.artifactExpiresAt) > Date.now() && ["completed", "partially_completed", "canceled"].includes(batch.status) && batch.succeededCount > 0;
  return <WizardFrame step={3}>
    <div className="wizard-progress">
      <h1>{batch && terminal(batch.status) ? "نتیجهٔ تولید" : "پیشرفت تولید"}</h1>
      <p>{batch && terminal(batch.status) ? "وضعیت فایل‌های تولیدشده را بررسی کنید." : "وضعیت پردازش فایل‌ها به‌صورت خودکار تازه می‌شود."}</p>
      {error && <p role="alert">{error}</p>}
      {!batch && !error && <p role="status">در حال دریافت وضعیت…</p>}
      {batch && <>
        <div className="wizard-progress-meter"><strong>{number(percent)}٪</strong><span>{number(count)} از {number(batch.requestedCount)} فایل</span></div>
        <progress max={100} value={percent} aria-label="پیشرفت تولید" />
        {batch.status === "queued" && <p role="status">تولید در صف انتظار است.</p>}
        {batch.status === "partially_completed" && <p role="status">بخشی از فایل‌ها تولید نشدند.</p>}
        {batch.status === "failed" && <p role="status">تولید ناموفق بود.</p>}
        {batch.status === "canceled" && <p role="status">تولید لغو شد.</p>}
        <ol className="wizard-job-list">{items.map(item => <li key={item.rowIndex}>
          <span className={`wizard-job-icon ${item.status}`} aria-hidden="true">{item.status === "succeeded" ? "✓" : item.status === "failed" ? "!" : item.status === "canceled" ? "×" : item.status === "running" ? "" : "◷"}</span>
          <span><bdi>{item.outputName}</bdi><small>{labels[item.status] ?? item.status}</small></span>
        </li>)}</ol>
        <div className="wizard-actions">
          {available && <button className="button primary" disabled={busy} onClick={() => void download()}>دانلود ZIP</button>}
          {!terminal(batch.status) && <button className="button" disabled={busy || batch.cancellationRequested} onClick={() => void cancel()}>{batch.cancellationRequested ? "درخواست لغو ثبت شد" : "لغو تولید"}</button>}
          <Link className="button" href="/workspace/batches">تاریخچهٔ تولید</Link>
          {terminal(batch.status) && <Link className="button" href={`/workspace/generation?rerunBatchId=${id}`}>تنظیم تولید دوباره</Link>}
        </div>
      </>}
    </div>
  </WizardFrame>;
}
