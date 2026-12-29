"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useMemo, useRef, useState } from "react";
import { renderDocument } from "../../../../packages/renderer/src/index";
import { csrfFetch } from "../api/csrf";
import { createDataset, listDatasetsForGeneration, loadDataset, saveDataset, type DatasetDocument, type DatasetSummary } from "../api/datasets";
import { loadDocument, saveDocumentRevision, type DocumentDesign, type PersistedDocument } from "../api/documents";
import { createElement } from "./editor/element-factory";
import { renderOptions, resolveOwnedAsset } from "./editor/document-rendering";
import { nextVariableKey } from "./editor/variable-editing";
import { createColumn, parseClipboardTable, maxDatasetRows, maxDatasetColumns } from "./datasets/dataset-grid";
import { Heading, Notice } from "./components";

type Step = "design" | "data" | "position" | "review";
type Draft = { design: DocumentDesign; variableId: string; textId: string };

function prepareDraft(document: PersistedDocument, example: boolean): Draft {
  const design = structuredClone(document.design);
  const variable = design.variables[0] ?? { id: crypto.randomUUID(), key: nextVariableKey(design.variables), label: "نام گیرنده", required: true, defaultValue: null };
  if (!design.variables.some(item => item.id === variable.id)) design.variables.push(variable);
  const text = createElement("text");
  if (text.kind !== "text") throw new Error("ساخت کادر متن انجام نشد.");
  const width = design.page.unit === "mm" ? design.page.width * 96 / 25.4 : design.page.width;
  const height = design.page.unit === "mm" ? design.page.height * 96 / 25.4 : design.page.height;
  const textWidth = Math.min(480, width * .85);
  design.elements.push({ ...text, name: variable.label, width: textWidth, height: 70, alignment: "center",
    transform: [1, 0, 0, 1, (width - textWidth) / 2, height * .42],
    segments: [{ kind: "variable", variableId: variable.id }] });
  if (example) {
    const title = createElement("text");
    if (title.kind === "text") design.elements.unshift({ ...title, name: "عنوان گواهی", width: textWidth, alignment: "center",
      transform: [1, 0, 0, 1, (width - textWidth) / 2, height * .25],
      segments: [{ kind: "literal", text: "گواهی حضور" }] });
  }
  return { design, variableId: variable.id, textId: text.id };
}

function FirstValuePreview({ design, variableId, value }: { design: DocumentDesign; variableId: string; value: string }) {
  const host = useRef<HTMLDivElement>(null);
  const [error, setError] = useState(false);
  useEffect(() => {
    let current = true;
    const target = host.current;
    if (!target) return;
    setError(false);
    void renderDocument(design, { [variableId]: value }, { ...renderOptions, assets: { resolve: resolveOwnedAsset } })
      .then(({ svg }) => { if (current) { svg.style.width = "100%"; svg.style.height = "auto"; target.replaceChildren(svg); } })
      .catch(() => { if (current) setError(true); });
    return () => { current = false; };
  }, [design, variableId, value]);
  return <div className="generation-preview" role="img" aria-label="پیش‌نمایش نخستین نام">
    {error && <p role="alert">پیش‌نمایش آماده نشد. محتوای سند را در ویرایشگر بررسی کنید.</p>}<div ref={host} />
  </div>;
}

export function FirstCertificatePage() {
  const router = useRouter();
  const [step, setStep] = useState<Step>("design");
  const [document, setDocument] = useState<PersistedDocument | null>(null);
  const [draft, setDraft] = useState<Draft | null>(null);
  const [dataset, setDataset] = useState<DatasetDocument | null>(null);
  const [datasets, setDatasets] = useState<DatasetSummary[]>([]);
  const [names, setNames] = useState("سارا\nعلی");
  const [column, setColumn] = useState("");
  const [position, setPosition] = useState({ x: 50, y: 42 });
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const createdDataset = useRef<DatasetDocument | null>(null);
  const initial = useRef(false);

  useEffect(() => {
    if (initial.current) return;
    initial.current = true;
    const query = new URLSearchParams(window.location.search);
    const id = query.get("documentId"), dataId = query.get("datasetId");
    void listDatasetsForGeneration().then(page => setDatasets(page.items)).catch(() => undefined);
    if (!id) return;
    setBusy(true);
    void (async () => {
      const doc = await loadDocument(id); setDocument(doc); setDraft(prepareDraft(doc, false));
      if (dataId) {
        const data = await loadDataset(dataId); setDataset(data); setColumn(data.data.columns[0]?.id ?? ""); setStep("position");
      } else setStep("data");
    })().catch(() => setError("سند یا مجموعه‌داده بارگیری نشد.")).finally(() => setBusy(false));
  }, []);

  async function startDesign(example: boolean) {
    setBusy(true); setError("");
    try {
      const response = await csrfFetch("/api/v1/documents", { method: "POST", headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ title: "گواهی حضور", widthMm: 210, heightMm: 297, backgroundColor: "#ffffff" }) });
      if (!response.ok) throw new Error("ساخت سند انجام نشد.");
      const result = await response.json() as { id: string };
      const doc = await loadDocument(result.id); setDocument(doc); setDraft(prepareDraft(doc, example)); setStep("data");
      window.history.replaceState(null, "", `/workspace/first-certificate?documentId=${encodeURIComponent(doc.id)}`);
    } catch (reason) { setError(reason instanceof Error ? reason.message : "ساخت سند انجام نشد."); }
    finally { setBusy(false); }
  }
  async function pasteNames() {
    const rows = parseClipboardTable(names);
    if (!names.trim() || !rows.length || rows.length > maxDatasetRows || Math.max(...rows.map(row => row.length)) > maxDatasetColumns
      || rows.some(row => row.some(value => value.length > 1000))) { setError("تعداد یا طول نام‌ها از حد مجاز خارج است."); return; }
    setBusy(true); setError("");
    try {
      const created = createdDataset.current ?? await createDataset("نام دریافت‌کنندگان");
      createdDataset.current = created;
      const width = Math.max(...rows.map(row => row.length));
      const columns = Array.from({ length: width }, (_, i) => createColumn(i === 0 ? "نام گیرنده" : "", i));
      const data = { schemaVersion: 1 as const, columns, rows: rows.map(row => Array.from({ length: width }, (_, i) => row[i] ?? "")) };
      await saveDataset(created.id, data, created.eTag, crypto.randomUUID());
      setDataset({ ...created, data }); setColumn(columns[0].id); setStep("position"); createdDataset.current = null;
    } catch (reason) { setError(reason instanceof Error ? reason.message : "ذخیرهٔ نام‌ها انجام نشد."); }
    finally { setBusy(false); }
  }
  async function chooseDataset(id: string) {
    if (!id) return;
    setBusy(true); setError("");
    try { const data = await loadDataset(id); if (!data.data.rows.length) throw new Error("جدول انتخاب‌شده ردیفی ندارد."); setDataset(data); setColumn(data.data.columns[0]?.id ?? ""); setStep("position"); }
    catch (reason) { setError(reason instanceof Error ? reason.message : "جدول بارگیری نشد."); }
    finally { setBusy(false); }
  }
  const positioned = useMemo(() => {
    if (!draft) return null;
    const page = draft.design.page;
    const width = page.unit === "mm" ? page.width * 96 / 25.4 : page.width;
    const height = page.unit === "mm" ? page.height * 96 / 25.4 : page.height;
    return { ...draft.design, elements: draft.design.elements.map(element => element.id === draft.textId
      ? { ...element, transform: [1, 0, 0, 1, (width - element.width) * position.x / 100, Math.max(0, height - element.height) * position.y / 100] as [number, number, number, number, number, number] } : element) };
  }, [draft, position]);
  const columnIndex = dataset?.data.columns.findIndex(item => item.id === column) ?? -1;
  const firstValue = dataset?.data.rows[0]?.[columnIndex] ?? "";
  async function savePosition() {
    if (!document || !positioned || !dataset || !column) return;
    setBusy(true); setError("");
    try {
      const result = await saveDocumentRevision(document.id, positioned, document.eTag, crypto.randomUUID());
      setDocument({ ...document, design: positioned, currentRevisionId: result.revisionId, eTag: result.eTag }); setStep("review");
    } catch (reason) { setError(reason instanceof Error ? reason.message : "ذخیرهٔ جایگاه انجام نشد."); }
    finally { setBusy(false); }
  }
  return <><Heading title="ساخت اولین گواهی" description="برای هر ردیف، یک گواهی با نام همان ردیف ساخته می‌شود." />
    {error && <Notice error>{error}</Notice>}
    <section className="generation-section">
      {step === "design" && <><h2>۱. انتخاب طرح</h2><p>از نمونهٔ A4 شروع کنید یا طرح خود را وارد کنید.</p>
        <div className="actions"><button className="button primary" disabled={busy} onClick={() => void startDesign(true)}>نمونهٔ A4</button>
          <button className="button" disabled={busy} onClick={() => void startDesign(false)}>صفحهٔ خالی A4</button>
          <Link className="button" href="/workspace/imports/new?guided=1">وارد کردن طرح</Link></div></>}
      {step === "data" && document && <><h2>۲. نام دریافت‌کنندگان</h2>
        <label className="stack-form">از اکسل بچسبانید<textarea rows={4} value={names} onChange={event => setNames(event.target.value)} /></label>
        <div className="actions"><button className="button primary" disabled={busy} onClick={() => void pasteNames()}>ثبت نام‌ها</button>
          <Link className="button" href={`/workspace/datasets/new?guided=1&documentId=${document.id}`}>انتخاب فایل</Link></div>
        <label className="stack-form">استفاده از جدول قبلی<select value="" disabled={busy} onChange={event => void chooseDataset(event.target.value)}>
          <option value="">انتخاب جدول</option>{datasets.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}</select></label></>}
      {(step === "position" || step === "review") && positioned && dataset && document && draft && <>
        <h2>{step === "position" ? "۳. جایگاه نام" : "۴. بررسی گواهی"}</h2>
        <label>ستون نام<select value={column} onChange={event => setColumn(event.target.value)}>{dataset.data.columns.map(item => <option key={item.id} value={item.id}>{item.header}</option>)}</select></label>
        <p>نام ردیف نخست <bdi>{firstValue || "خالی"}</bdi></p>
        <FirstValuePreview design={positioned} variableId={draft.variableId} value={firstValue} />
        {step === "position" ? <><label>جایگاه افقی<input type="range" min="0" max="100" value={position.x} onChange={event => setPosition({ ...position, x: Number(event.target.value) })} /></label>
          <label>جایگاه عمودی<input type="range" min="0" max="100" value={position.y} onChange={event => setPosition({ ...position, y: Number(event.target.value) })} /></label>
          <button className="button primary" disabled={busy || !column} onClick={() => void savePosition()}>ذخیره و بررسی</button></>
          : <div className="actions"><button className="button" onClick={() => setStep("position")}>تغییر جایگاه</button>
            <button className="button primary" onClick={() => router.push(`/workspace/generation?documentId=${document.id}&datasetId=${dataset.id}`)}>ادامه به تنظیم تولید</button></div>}
      </>}
    </section>
    <div className="actions"><Link className="button" href="/workspace">خروج از راهنما</Link>
      {document && <Link className="button" href={`/workspace/documents/${document.id}/edit`}>بازکردن ویرایشگر کامل</Link>}
      <Link className="button" href="/workspace/datasets">کتابخانهٔ جدول‌ها</Link></div>
  </>;
}
