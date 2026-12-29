"use client";
import { ValidatedForm } from "./validated-form";

import Link from "next/link";
import Image from "next/image";
import { useRouter } from "next/navigation";
import { type CSSProperties, type FormEvent, useEffect, useMemo, useState } from "react";
import { csrfFetch, csrfUpload } from "../api/csrf";
import { Heading, Notice, WorkspaceFrame } from "./components";
import styles from "./design-import-page.module.css";

type ImportEntry = { id: string; code: string; severity: "info" | "warning" | "blocking"; sourcePath?: string | null; result: string; message: string; affectedElementIds: string[] };
type ImportReport = { entries?: ImportEntry[] };
type ImportSession = { id: string; format: string; state: string; version: number; expiresAt: string; reportJson: string; errorCode: string | null; documentId: string | null };
type ImportPreviewElement = { id: string; kind: string; name: string; visible: boolean; opacity: number; width: number; height: number; transform: number[]; assetId?: string; children?: ImportPreviewElement[]; segments?: { text?: string }[] };
type ImportPreview = { page: { width: number; height: number }; elements: ImportPreviewElement[] };

function formatFor(file: File): string | null {
  const extension = file.name.toLocaleLowerCase().split(".").pop();
  if (extension === "psd") return "psd";
  if (extension === "ora") return "ora";
  if (extension === "svg") return "svg";
  if (extension === "png") return "png";
  if (extension === "jpg" || extension === "jpeg") return "jpeg";
  return null;
}

function readReport(value: string): ImportReport {
  try {
    const parsed = JSON.parse(value) as ImportReport;
    return parsed && Array.isArray(parsed.entries) ? parsed : { entries: [] };
  } catch { return { entries: [] }; }
}

function importHelp(code: string | null) {
  switch (code) {
    case "svg_text_requires_outline": return "متن‌های فایل SVG را در نرم‌افزار طراحی به مسیر تبدیل کنید، سپس فایل را دوباره انتخاب کنید.";
    case "invalid_psd": return "فایل PSD را در نرم‌افزار طراحی باز و دوباره ذخیره کنید. سپس فایل دیگری انتخاب کنید.";
    case "invalid_ora": return "فایل ORA را دوباره به‌صورت OpenRaster صادر کنید و فایل تازه را انتخاب کنید.";
    case "storage_quota_exceeded": return "فضای ذخیره‌سازی کافی نیست. حجم فایل را کاهش دهید و دوباره تلاش کنید.";
    default: return "ساختار و اندازهٔ فایل را بررسی کنید. فایل را دوباره صادر کنید یا فایل دیگری انتخاب کنید.";
  }
}

export function DesignImportPage() {
  const router = useRouter();
  const [file, setFile] = useState<File | null>(null);
  const [title, setTitle] = useState("");
  const [session, setSession] = useState<ImportSession | null>(null);
  const [progress, setProgress] = useState(0);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [acknowledged, setAcknowledged] = useState<string[]>([]);
  const [acknowledgeFlattened, setAcknowledgeFlattened] = useState(false);
  const [commitId, setCommitId] = useState<string | null>(null);
  const [preview, setPreview] = useState<ImportPreview | null>(null);
  const [previewError, setPreviewError] = useState(false);
  const report = useMemo(() => readReport(session?.reportJson ?? "{}"), [session?.reportJson]);
  const active = session?.state === "queued" || session?.state === "running";

  useEffect(() => {
    if (!session || !active) return;
    let canceled = false;
    let timer = 0;
    const poll = async () => {
      try {
        const response = await csrfFetch(`/api/v1/design-imports/${session.id}`);
        if (response.ok && !canceled) setSession(await response.json() as ImportSession);
        else if (!canceled) timer = window.setTimeout(() => void poll(), 1800);
      } catch { if (!canceled) timer = window.setTimeout(() => void poll(), 1800); }
    };
    timer = window.setTimeout(() => void poll(), 1800);
    return () => { canceled = true; window.clearTimeout(timer); };
  }, [session, active]);

  useEffect(() => {
    if (!session || session.state !== "needs_review") { setPreview(null); setPreviewError(false); return; }
    let canceled = false;
    void csrfFetch(`/api/v1/design-imports/${session.id}/preview`).then(async response => {
      if (!response.ok) throw new Error("preview unavailable");
      return await response.json() as ImportPreview;
    }).then(value => { if (!canceled) setPreview(value); }).catch(() => { if (!canceled) setPreviewError(true); });
    return () => { canceled = true; };
  }, [session?.id, session?.state]);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError("");
    if (!file) { setError("ابتدا یک فایل انتخاب کنید."); return; }
    const format = formatFor(file);
    if (!format) { setError("فقط فایل‌های PSD، ORA، SVG، PNG و JPEG پشتیبانی می‌شوند."); return; }
    setBusy(true);
    setProgress(0);
    try {
      const response = await csrfUpload(`/api/v1/design-imports/upload?format=${encodeURIComponent(format)}`, file, setProgress);
      const body = await response.json().catch(() => ({})) as ImportSession & { code?: string };
      if (!response.ok) {
        setError(response.status === 413 ? "حجم فایل از حد مجاز بیشتر است." : body.code === "import_signature_mismatch"
          ? "ساختار فایل با پسوند آن سازگار نیست." : "بارگذاری انجام نشد. فایل را بررسی کنید و دوباره تلاش کنید.");
        return;
      }
      setSession(body);
      setCommitId(null);
    } catch {
      setError("ارتباط هنگام بارگذاری قطع شد. اتصال را بررسی کنید و دوباره تلاش کنید.");
    } finally { setBusy(false); }
  }

  async function cancel() {
    if (!session) return;
    setBusy(true);
    setError("");
    try {
      const response = await csrfFetch(`/api/v1/design-imports/${session.id}/cancel`, {
        method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ expectedVersion: session.version })
      });
      if (!response.ok) { setError("لغو واردسازی انجام نشد. وضعیت را تازه‌سازی کنید و دوباره تلاش کنید."); return; }
      setSession(await response.json() as ImportSession);
    } catch { setError("لغو واردسازی انجام نشد. اتصال را بررسی کنید."); }
    finally { setBusy(false); }
  }

  async function commit() {
    if (!session) return;
    const currentCommitId = commitId ?? crypto.randomUUID();
    setCommitId(currentCommitId);
    setBusy(true);
    setError("");
    try {
      const response = await csrfFetch(`/api/v1/design-imports/${session.id}/commit`, {
        method: "POST", headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ expectedVersion: session.version, clientCommitId: currentCommitId, title: title.trim(),
          acknowledgedWarningIds: acknowledged, acknowledgeFlattened })
      });
      const body = await response.json().catch(() => ({})) as { documentId?: string };
      if (!response.ok || !body.documentId) { setError("ساخت سند انجام نشد. گزارش و تأییدها را بررسی کنید."); return; }
      const guided = new URLSearchParams(window.location.search).get("guided") === "1";
      router.push(guided ? `/workspace/first-certificate?documentId=${encodeURIComponent(body.documentId)}` : `/workspace/documents/${body.documentId}/edit`);
    } catch { setError("ساخت سند انجام نشد. اتصال را بررسی کنید و دوباره تلاش کنید."); }
    finally { setBusy(false); }
  }

  const blockers = report.entries?.some(entry => entry.severity === "blocking") ?? false;
  const warnings = report.entries?.filter(entry => entry.severity === "warning") ?? [];
  const hasFlattened = warnings.some(entry => entry.result === "flattened");
  const readyToCommit = session?.state === "needs_review" && !blockers && warnings.every(entry => acknowledged.includes(entry.id)) && (!hasFlattened || acknowledgeFlattened);
  function chooseAnother() {
    setSession(null); setFile(null); setError(""); setPreview(null); setPreviewError(false);
    setAcknowledged([]); setAcknowledgeFlattened(false); setCommitId(null); setProgress(0);
  }

  return <WorkspaceFrame><div className="workspace-heading"><Heading title="وارد کردن طرح" description="یک فایل را به سند تازه تبدیل کنید." /><Link className="button" href="/workspace">بازگشت به سندها</Link></div>
    {error && <Notice error>{error}</Notice>}
    {!session && <ValidatedForm className={styles.form} onSubmit={event => void submit(event)}>
      <label className={styles.field}>فایل طرح<input type="file" accept=".psd,.ora,.svg,.png,.jpg,.jpeg,image/svg+xml,image/png,image/jpeg" disabled={busy} onChange={event => { const next = event.currentTarget.files?.[0] ?? null; setFile(next); if (next && !title) setTitle(next.name.replace(/\.[^.]+$/, "")); }} /></label>
      <p className="form-foot">فرمت‌های PSD، ORA، SVG، PNG و JPEG پشتیبانی می‌شوند. متن‌های SVG باید پیش از واردسازی به مسیر تبدیل شوند.</p>
      <label className={styles.field}>عنوان سند<input value={title} maxLength={200} onChange={event => setTitle(event.currentTarget.value)} required /></label>
      {busy && <div className={styles.progress} role="status"><span>بارگذاری فایل: {progress}٪</span><progress max={100} value={progress} /></div>}
      <div className="actions"><button className="button primary" type="submit" disabled={busy || !file}>{busy ? "در حال بارگذاری…" : "بارگذاری و ادامه"}</button></div>
      <p className="form-foot">فایل واردشده به‌صورت خصوصی ذخیره می‌شود و تا بررسی گزارش وارد سندی نخواهد شد.</p>
    </ValidatedForm>}
    {session && <section className={styles.session} aria-live="polite">
      <h2>وضعیت واردسازی</h2>
      <p>وضعیت: {session.state === "queued" ? "در صف پردازش" : session.state === "running" ? "در حال پردازش" : session.state === "needs_review" ? "آمادهٔ بررسی" : session.state === "canceled" ? "لغوشده" : session.state === "failed" ? "ناموفق" : session.state}</p>
      {active && <p role="status" className="muted">گزارش پس از پایان پردازش بارگیری می‌شود.</p>}
      {session.state === "failed" && <Notice error>{importHelp(session.errorCode)}</Notice>}
      {(session.state === "failed" || blockers) && <div className="actions"><button className="button" type="button" disabled={busy} onClick={chooseAnother}>انتخاب فایل دیگر</button></div>}
      <details><summary>جزئیات فنی</summary><p>شناسه: <bdi>{session.id}</bdi></p>{session.errorCode && <p><bdi>{session.errorCode}</bdi></p>}</details>
      {session.state === "needs_review" && <>
        <label className={styles.field}>عنوان سند<input value={title} maxLength={200} onChange={event => setTitle(event.currentTarget.value)} required /></label>
        <h3>پیش‌نمایش سند</h3>
        {previewError && <p className={styles.blocking}>پیش‌نمایش خصوصی بارگیری نشد؛ صفحه را تازه‌سازی کنید.</p>}
        {!preview && !previewError && <p role="status" className="muted">در حال بارگیری پیش‌نمایش نرمال‌شده…</p>}
        {preview && <ImportDraftPreview draft={preview} />}
        <h3>گزارش سازگاری</h3>
        {!report.entries?.length && <p>این واردسازی بدون هشدار گزارش شده است.</p>}
        {report.entries?.map(entry => <article className={styles.reportEntry} key={entry.id}>
          <p><b>{entry.severity === "blocking" ? importHelp(entry.code) : entry.message}</b></p><details><summary>جزئیات</summary><p className="muted">{entry.code}{entry.sourcePath ? ` · ${entry.sourcePath}` : ""}{entry.affectedElementIds.length ? ` · ${entry.affectedElementIds.length} عنصر` : ""}</p></details>
          {entry.severity === "warning" && <label><input type="checkbox" checked={acknowledged.includes(entry.id)} onChange={event => { const checked = event.currentTarget.checked; setAcknowledged(current => checked ? [...current, entry.id] : current.filter(id => id !== entry.id)); }} /> این هشدار را می‌پذیرم</label>}
          {entry.severity === "blocking" && <p className={styles.blocking}>این محتوا جایگزین وفادار ندارد؛ ثبت سند غیرفعال است.</p>}
        </article>)}
        {hasFlattened && <label className={styles.ack}><input type="checkbox" checked={acknowledgeFlattened} onChange={event => setAcknowledgeFlattened(event.currentTarget.checked)} /> می‌دانم نتیجه فقط یک تصویر تخت خواهد بود.</label>}
        <div className="actions"><button className="button primary" type="button" disabled={busy || !preview || previewError || !readyToCommit || !title.trim()} onClick={() => void commit()}>ساخت سند تازه</button></div>
      </>}
      {(active || session.state === "needs_review") && <button className="text-button danger-text" type="button" disabled={busy} onClick={() => void cancel()}>لغو واردسازی</button>}
    </section>}
  </WorkspaceFrame>;
}

function ImportDraftPreview({ draft }: { draft: ImportPreview }) {
  return <div className={styles.previewFrame} aria-label="پیش‌نمایش سند واردشده" style={{ aspectRatio: `${draft.page.width} / ${draft.page.height}` }}>
    {draft.elements.map(element => <PreviewElement key={element.id} element={element} page={draft.page} />)}
  </div>;
}

function PreviewElement({ element, page }: { element: ImportPreviewElement; page: ImportPreview["page"] }) {
  if (!element.visible) return null;
  if (element.kind === "group") return <>{element.children?.map(child => <PreviewElement key={child.id} element={{ ...child, opacity: child.opacity * element.opacity }} page={page} />)}</>;
  const matrix = element.transform;
  const style: CSSProperties = {
    left: `${(matrix?.[4] ?? 0) / page.width * 100}%`, top: `${(matrix?.[5] ?? 0) / page.height * 100}%`,
    width: `${element.width / page.width * 100}%`, height: `${element.height / page.height * 100}%`, opacity: element.opacity,
    transform: matrix ? `matrix(${matrix[0]},${matrix[1]},${matrix[2]},${matrix[3]},0,0)` : undefined
  };
  if (element.kind === "image" && element.assetId)
    return <div className={styles.previewImage} style={style}><Image fill unoptimized sizes="(max-width: 560px) 100vw, 560px" src={`/api/v1/assets/${element.assetId}`} alt={element.name} /></div>;
  if (element.kind === "text") return <div className={styles.previewText} style={style}>{element.segments?.map(segment => segment.text ?? "").join("")}</div>;
  return null;
}
