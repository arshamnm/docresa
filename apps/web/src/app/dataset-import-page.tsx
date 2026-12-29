"use client";
import { ValidatedForm } from "./validated-form";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState, type FormEvent } from "react";
import { csrfFetch, csrfUpload } from "../api/csrf";
import { loadDocument } from "../api/documents";
import { listDatasets, type DatasetTable } from "../api/datasets";
import { Heading, Notice, WorkspaceFrame } from "./components";
import { headerIssues } from "./datasets/dataset-grid";

type ImportSession = {
  id: string; version: number | string; fileName: string;
  worksheets: { name: string; hidden: boolean }[];
  report: { entries: { code: string; severity: string; fileRow: number | null }[] };
};
type Choice = { id: string; title: string };
const diagnostics: Record<string, string> = {
  delimiter_ambiguous: "جداکنندهٔ CSV را انتخاب کنید.",
  worksheet_selection_required: "یک کاربرگ انتخاب کنید.",
  duplicate_header: "نام ستون تکراری است. آن را در پیش‌نمایش اصلاح کنید.",
  empty_header: "نام ستون خالی است. آن را در پیش‌نمایش وارد کنید.",
  header_row_offset: "سرستون‌ها از ردیف نخست داده خوانده نشدند.",
  hidden_worksheet: "کاربرگ انتخاب‌شده پنهان است.",
  numeric_format_raw_value: "قالب عددی پیچیده است و مقدار خام خوانده شد.",
  row_has_extra_cells: "ردیف دارای خانه‌های اضافی است.",
  short_row_filled: "خانه‌های خالی ردیف کوتاه تکمیل شدند.",
  cell_too_long: "مقدار یکی از خانه‌ها بیش از حد طولانی است.",
};

async function jsonReply<T>(response: Response, fallback: string): Promise<T> {
  if (!response.ok) {
    const problem = await response.json().catch(() => null) as { detail?: string; title?: string } | null;
    throw new Error(problem?.detail || problem?.title || fallback);
  }
  return await response.json() as T;
}

async function post<T>(url: string, body: unknown, fallback: string): Promise<T> {
  return jsonReply<T>(await csrfFetch(url, {
    method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body),
  }), fallback);
}

export function DatasetImportPage() {
  const router = useRouter();
  const [session, setSession] = useState<ImportSession | null>(null);
  const [file, setFile] = useState<File | null>(null);
  const [name, setName] = useState("");
  const [delimiter, setDelimiter] = useState(",");
  const [worksheet, setWorksheet] = useState("");
  const [table, setTable] = useState<DatasetTable | null>(null);
  const [page, setPage] = useState(0);
  const [busy, setBusy] = useState(false);
  const [progress, setProgress] = useState(0);
  const [error, setError] = useState("");
  const [acknowledged, setAcknowledged] = useState(false);
  const [replace, setReplace] = useState("");
  const [targets, setTargets] = useState<{ id: string; name: string; eTag: string }[]>([]);
  const [documents, setDocuments] = useState<Choice[]>([]);
  const [templateId, setTemplateId] = useState("");
  const [hasVariables, setHasVariables] = useState<boolean | null>(null);
  const [returnDocumentId, setReturnDocumentId] = useState("");
  const [guided, setGuided] = useState(false);
  const csv = (session?.fileName ?? file?.name ?? "").toLowerCase().endsWith(".csv");
  const pageSize = 20;
  const uncorrectable = session?.report.entries.some(entry => entry.severity === "error"
    && !["duplicate_header", "empty_header", "cell_too_long"].includes(entry.code)) ?? false;
  const currentHeaderIssues = table ? headerIssues(table.columns) : [];
  const invalidHeaders = currentHeaderIssues.length > 0;
  const longCells = table?.rows.some(row => row.some(cell => cell.length > 1000)) ?? false;

  useEffect(() => {
    const documentId = new URLSearchParams(window.location.search).get("documentId") ?? "";
    if (/^[0-9a-f-]{36}$/i.test(documentId)) { setReturnDocumentId(documentId); setTemplateId(documentId); setGuided(new URLSearchParams(window.location.search).get("guided") === "1"); }
    void listDatasets().then(result => setTargets(result.items)).catch(() => undefined);
    void fetch("/api/v1/documents?limit=100", { credentials: "include", cache: "no-store" })
      .then(response => jsonReply<{ items: Choice[] }>(response, "سندها بارگیری نشدند."))
      .then(result => setDocuments(result.items)).catch(() => undefined);
  }, []);

  useEffect(() => {
    let current = true;
    setHasVariables(null);
    if (templateId) void loadDocument(templateId).then(document => {
      if (current) setHasVariables(document.design.variables.length > 0);
    }).catch(() => { if (current) setError("متغیرهای سند بارگیری نشدند."); });
    return () => { current = false; };
  }, [templateId]);

  async function run(action: () => Promise<void>) {
    setBusy(true); setError("");
    try { await action(); }
    catch (reason) { setError(reason instanceof Error ? reason.message : "درخواست انجام نشد. دوباره تلاش کنید."); }
    finally { setBusy(false); }
  }

  function upload(event: FormEvent) {
    event.preventDefault();
    if (!file) return;
    if (!/\.(csv|xlsx)$/i.test(file.name) || file.size > 10 * 1024 * 1024) {
      setError("فایل باید CSV یا XLSX و حداکثر ۱۰ مگابایت باشد."); return;
    }
    void run(async () => {
      const result = await jsonReply<ImportSession>(
        await csrfUpload("/api/v1/dataset-imports?fileName=" + encodeURIComponent(file.name), file, setProgress),
        "بارگذاری فایل انجام نشد.");
      setSession(result); setName(file.name.replace(/\.[^.]+$/, "").slice(0, 200));
      setWorksheet(result.worksheets.find(sheet => !sheet.hidden)?.name ?? result.worksheets[0]?.name ?? "");
      setDelimiter(",");
    });
  }

  function parse(event: FormEvent) {
    event.preventDefault();
    if (!session) return;
    void run(async () => {
      const result = await post<ImportSession>("/api/v1/dataset-imports/" + session.id + "/parse", {
        expectedVersion: session.version, delimiter: csv ? delimiter : null, worksheetName: csv ? null : worksheet,
      }, "خواندن فایل انجام نشد.");
      setSession(result);
      const preview = await fetch("/api/v1/dataset-imports/" + result.id + "/preview", { credentials: "include", cache: "no-store" });
      setTable(await jsonReply<DatasetTable>(preview, "پیش‌نمایش بارگیری نشد."));
      setPage(0); setAcknowledged(false);
    });
  }

  async function cancel() {
    if (session) await post("/api/v1/dataset-imports/" + session.id + "/cancel",
      { expectedVersion: session.version }, "لغو واردسازی انجام نشد.");
    setSession(null); setTable(null); setFile(null); setReplace(""); setPage(0);
  }

  function commit(event: FormEvent) {
    event.preventDefault();
    if (!session || !table || uncorrectable || invalidHeaders || longCells
      || (session.report.entries.some(entry => entry.severity === "warning") && !acknowledged)) return;
    if (replace && !window.confirm("داده‌های نسخهٔ فعلی این مجموعه جایگزین شوند؟ نسخهٔ پیشین حفظ می‌شود.")) return;
    void run(async () => {
      const target = targets.find(item => item.id === replace);
      const result = await post<{ datasetId: string }>("/api/v1/dataset-imports/" + session.id + "/commit", {
        expectedVersion: session.version, name, data: table, datasetId: target?.id ?? null,
        replaceExisting: Boolean(target), ifMatch: target?.eTag ?? null,
      }, "ستون‌ها یا ردیف‌ها را بررسی کنید و دوباره تلاش کنید.");
      router.push(returnDocumentId
        ? `${guided ? "/workspace/first-certificate" : "/workspace/generation"}?documentId=${encodeURIComponent(returnDocumentId)}&datasetId=${encodeURIComponent(result.datasetId)}`
        : "/workspace/datasets/" + result.datasetId);
    });
  }

  function updateHeader(index: number, value: string) {
    if (table) setTable({ ...table, columns: table.columns.map((column, i) => i === index ? { ...column, header: value } : column) });
  }
  function updateCell(rowIndex: number, columnIndex: number, value: string) {
    if (table) setTable({ ...table, rows: table.rows.map((row, i) => i === rowIndex ? row.map((cell, j) => j === columnIndex ? value : cell) : row) });
  }

  return <WorkspaceFrame active="datasets">
    <div className="workspace-heading"><Heading title="وارد کردن مجموعه‌داده" description="فایل را بررسی و پیش از ذخیره، داده‌ها را اصلاح کنید." />
      <Link className="button" href={returnDocumentId ? `${guided ? "/workspace/first-certificate" : "/workspace/generation"}?documentId=${encodeURIComponent(returnDocumentId)}` : "/workspace/datasets"}>{returnDocumentId ? "بازگشت به تنظیم تولید" : "بازگشت به مجموعه‌داده‌ها"}</Link></div>
    {error && <Notice error>{error}</Notice>}
    {!session && <>
      <ValidatedForm className="setup-card stack-form" onSubmit={upload}>
        <label>فایل CSV یا XLSX<input type="file" accept=".csv,.xlsx" required onChange={event => setFile(event.target.files?.[0] ?? null)} /></label>
        <small>حداکثر ۱۰ مگابایت، ۵۰۰ ردیف و ۱۰۰ ستون. CSV باید UTF-8 باشد. فرمول و ماکرو پشتیبانی نمی‌شوند.</small>
        <button className="button primary" disabled={busy}>{busy ? "بارگذاری " + progress + "٪" : "بارگذاری و بررسی"}</button>
      </ValidatedForm>
      <section className="setup-card stack-form dataset-template">
        <h2>دریافت قالب خالی</h2>
        <label>سند<select aria-label="سند قالب" value={templateId} onChange={event => setTemplateId(event.target.value)}>
          <option value="">انتخاب سند</option>{documents.map(document => <option key={document.id} value={document.id}>{document.title}</option>)}
        </select></label>
        {hasVariables === false && <p>این سند متغیر ندارد. مجموعه‌داده را مستقیم بسازید.</p>}
        {hasVariables && <div className="actions">{["csv", "xlsx"].map(format =>
          <a className="button" key={format} href={"/api/v1/documents/" + templateId + "/data-template?format=" + format}>دریافت {format.toUpperCase()}</a>)}</div>}
      </section>
    </>}
    {session && !table && <ValidatedForm className="setup-card stack-form" onSubmit={parse}>
      <p>فایل <bdi>{session.fileName}</bdi> بررسی شد.</p>
      {csv ? <label>جداکننده<select value={delimiter} onChange={event => setDelimiter(event.target.value)}>
        <option value=",">ویرگول</option><option value=";">نقطه‌ویرگول</option><option value={'\t'}>جداساز تب</option>
      </select></label> : <label>کاربرگ<select required value={worksheet} onChange={event => setWorksheet(event.target.value)}>
        <option value="">انتخاب کاربرگ</option>{session.worksheets.map(sheet => <option key={sheet.name} value={sheet.name}>{sheet.name}{sheet.hidden ? " (پنهان)" : ""}</option>)}
      </select></label>}
      <div className="actions"><button className="button primary" disabled={busy}>نمایش پیش‌نمایش</button>
        <button type="button" className="button" disabled={busy} onClick={() => void run(cancel)}>لغو</button></div>
    </ValidatedForm>}
    {session && table && <ValidatedForm className="stack-form dataset-import-review" onSubmit={commit}>
      <h2>پیش‌نمایش و اصلاح</h2>
      {session.report.entries.filter(entry => !["duplicate_header", "empty_header", "cell_too_long"].includes(entry.code)).map((entry, i) => <Notice key={i} inline error={entry.severity === "error"}>
        {diagnostics[entry.code] ?? "داده‌های فایل را بررسی کنید."}{entry.fileRow ? " · ردیف " + entry.fileRow : ""}
      </Notice>)}
      {currentHeaderIssues.map(issue => <Notice key={issue.indices.join(",")} inline error>{issue.kind === "duplicate" ? "نام ستون‌ها تکراری است" : "نام ستون خالی است"} · {issue.indices.map(index => <a key={index} href={`#import-header-${index}`} onClick={event => { event.preventDefault(); document.getElementById(`import-header-${index}`)?.focus(); }}>ستون {index + 1} </a>)}</Notice>)}
      {uncorrectable && <Notice inline error>فایل منبع را اصلاح و دوباره بارگذاری کنید. برخی ردیف‌ها کامل خوانده نشدند.</Notice>}
      {longCells && <Notice inline error>هر خانه باید حداکثر ۱۰۰۰ نویسه داشته باشد.</Notice>}
      <div className="import-table-scroll"><table><thead><tr><th>ردیف</th>{table.columns.map((column, i) =>
        <th key={column.id}><input id={`import-header-${i}`} aria-label={"سرستون " + (i + 1)} aria-invalid={currentHeaderIssues.some(issue => issue.indices.includes(i))} value={column.header} onChange={event => updateHeader(i, event.target.value)} /></th>)}</tr></thead>
        <tbody>{table.rows.slice(page * pageSize, (page + 1) * pageSize).map((row, i) => <tr key={i}>
          <th>{page * pageSize + i + 1}</th>{row.map((cell, j) => <td key={j}><input aria-label={"ردیف " + (page * pageSize + i + 1) + " ستون " + (j + 1)}
            value={cell} onChange={event => updateCell(page * pageSize + i, j, event.target.value)} /></td>)}</tr>)}</tbody></table></div>
      <div className="actions"><button type="button" className="button" disabled={page === 0} onClick={() => setPage(page - 1)}>قبلی</button>
        <span>صفحه {page + 1} از {Math.max(1, Math.ceil(table.rows.length / pageSize))}</span>
        <button type="button" className="button" disabled={(page + 1) * pageSize >= table.rows.length} onClick={() => setPage(page + 1)}>بعدی</button></div>
      <label>مقصد<select value={replace} onChange={event => setReplace(event.target.value)}>
        <option value="">ساخت مجموعه‌دادهٔ جدید</option>{targets.map(target => <option key={target.id} value={target.id}>جایگزینی {target.name}</option>)}
      </select></label>
      {!replace && <label>نام مجموعه‌داده<input required maxLength={200} value={name} onChange={event => setName(event.target.value)} /></label>}
      {session.report.entries.some(entry => entry.severity === "warning") && <label className="generation-confirm">
        <input type="checkbox" checked={acknowledged} onChange={event => setAcknowledged(event.target.checked)} />هشدارها را بررسی کردم</label>}
      <div className="actions"><button className="button primary" disabled={busy || uncorrectable || invalidHeaders || longCells || (session.report.entries.some(entry => entry.severity === "warning") && !acknowledged)}>ذخیرهٔ مجموعه‌داده</button>
        <button type="button" className="button" disabled={busy} onClick={() => void run(cancel)}>لغو</button></div>
    </ValidatedForm>}
  </WorkspaceFrame>;
}
