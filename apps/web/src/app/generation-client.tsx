"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { useRouter } from "next/navigation";
import Link from "next/link";
import { csrfFetch } from "../api/csrf";
import type { DocresaDocumentV1, Variable } from "../../../../packages/document-schema/src/generated/document-v1";
import { renderDocument } from "../../../../packages/renderer/src/index";
import fontManifest from "../../../../packages/renderer/fonts/manifest.json";
import { createDataset, saveDataset, DatasetDocument, DatasetSummary, loadDataset } from "../api/datasets";
import { createColumn, maxDatasetColumns, maxDatasetRows, parseClipboardTable } from "./datasets/dataset-grid";
import { loadDocument, PersistedDocument } from "../api/documents";
import { validateGeneration, GenerationBinding, GenerationValidation, GenerationValidationRequest } from "./api/generation";
import { Heading, Notice } from "./components";
import { unusedColumnMessage } from "./generation-diagnostics";
import { findElement } from "./editor/layer-tree";
import { WizardDocumentPreview, WizardFrame } from "./generation-wizard";
import { FilenameTemplateEditor, type FilenamePart } from "./filename-template-editor";
import { GenerationDatasetPicker } from "./generation-dataset-picker";
import { GenerationDatasetTable } from "./generation-dataset-table";

type Mapping = { source: "column" | "default"; columnId: string | null; confirmed: boolean };

function normalize(value: string) { return value.normalize("NFKC").trim().toLocaleLowerCase("en-US"); }
function formatRevisionDate(value: string) {
  const date = Date.parse(value);
  return Number.isFinite(date) ? new Intl.DateTimeFormat("fa-IR", { timeZone: "Asia/Tehran", dateStyle: "medium", timeStyle: "short" }).format(date) : "در دسترس نیست";
}
async function revisionDate(kind: "documents" | "datasets", id: string, revision: string) {
  const response = await fetch(`/api/v1/${kind}/${encodeURIComponent(id)}/revisions/${encodeURIComponent(revision)}`, { credentials: "include", cache: "no-store" });
  if (!response.ok) throw new Error("تاریخ نسخه بارگیری نشد.");
  return (await response.json() as { createdAt: string }).createdAt;
}

function referencedVariables(design: DocresaDocumentV1): Variable[] {
  const referenced = new Set<string>();
  const visit = (value: unknown) => {
    if (Array.isArray(value)) value.forEach(visit);
    else if (value && typeof value === "object") {
      const record = value as Record<string, unknown>;
      if (record.kind === "variable" && typeof record.variableId === "string") referenced.add(record.variableId);
      Object.values(record).forEach(visit);
    }
  };
  visit(design.elements);
  return design.variables.filter(variable => referenced.has(variable.id));
}

function suggest(variable: Variable, dataset: DatasetDocument): string | null {
  const keyMatches = dataset.data.columns.filter(column => normalize(column.header) === normalize(variable.key));
  if (keyMatches.length === 1) return keyMatches[0].id;
  if (keyMatches.length > 1) return null;
  const labelMatches = dataset.data.columns.filter(column => normalize(column.header) === normalize(variable.label));
  return labelMatches.length === 1 ? labelMatches[0].id : null;
}

const messages: Record<string, string> = {
  missing_required_value: "مقدار الزامی برای این ردیف خالی است.", unmapped_variable: "متغیر به ستون یا مقدار پیش‌فرض متصل نشده است.",
  unknown_column: "ستون انتخاب‌شده در نسخهٔ مجموعه‌داده وجود ندارد.", empty_row: "ردیف انتخاب‌شده خالی است.",
  value_too_long: "مقدار ردیف از سقف طول متن بیشتر است.", invalid_output_dimensions: "ابعاد خروجی از محدودهٔ مجاز خارج است.",
  missing_asset: "یکی از تصویرهای سند آماده نیست.", unused_column: "ستونی استفاده‌نشده در مجموعه‌داده وجود دارد.",
  default_substitution: "برای این ردیف از مقدار پیش‌فرض استفاده می‌شود.", text_clipping_possible: "متن با حالت برش ذخیره شده؛ این بررسی جای پیش‌نمایش چیدمان را نمی‌گیرد.",
};

type FontEntry = { id: string; codePointRanges: [number, number][] };
const fonts = fontManifest.fonts as unknown as FontEntry[];

async function resolvePreviewAsset(assetId: string): Promise<{ mediaType: string; dataUrl: string }> {
  const response = await fetch(`/api/v1/assets/${encodeURIComponent(assetId)}`, { credentials: "include", cache: "no-store" });
  if (!response.ok) throw new Error("دارایی نسخهٔ ذخیره‌شده در دسترس نیست.");
  const blob = await response.blob();
  const dataUrl = await new Promise<string>((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => typeof reader.result === "string" ? resolve(reader.result) : reject(new Error("خواندن دارایی انجام نشد."));
    reader.onerror = () => reject(new Error("خواندن دارایی انجام نشد."));
    reader.readAsDataURL(blob);
  });
  return { mediaType: response.headers.get("Content-Type")?.split(";")[0] ?? blob.type, dataUrl };
}

function GenerationPreview({ document, dataset, variables, mappings, rowIndices }: {
  document: PersistedDocument;
  dataset: DatasetDocument;
  variables: Variable[];
  mappings: Record<string, Mapping>;
  rowIndices: number[];
}) {
  const hostRef = useRef<HTMLDivElement>(null);
  const [status, setStatus] = useState("");
  const [overflowIds, setOverflowIds] = useState<string[]>([]);
  const rowIndex = useMemo(() => {
    let longest: number | undefined, size = -1;
    rowIndices.forEach(rowIndex => {
      const row = dataset.data.rows[rowIndex] ?? [];
      const length = row.reduce((total, value) => total + [...value].length, 0);
      if (length > size) { size = length; longest = rowIndex; }
    });
    return longest;
  }, [dataset.data.rows, rowIndices]);

  useEffect(() => {
    let current = true;
    const host = hostRef.current;
    if (!host || rowIndex === undefined) return;
    host.replaceChildren(); setStatus(""); setOverflowIds([]);
    const row = dataset.data.rows[rowIndex] ?? [];
    const columnIndex = new Map(dataset.data.columns.map((column, index) => [column.id, index]));
    const values = Object.fromEntries(variables.map(variable => {
      const mapping = mappings[variable.id];
      const value = mapping?.source === "column" && mapping.columnId
        ? row[columnIndex.get(mapping.columnId) ?? -1] ?? ""
        : variable.defaultValue ?? "";
      return [variable.id, value];
    }));
    void renderDocument(document.design, values, {
      supportedFontIds: new Set(fonts.map(font => font.id)),
      fontCodePointRanges: Object.fromEntries(fonts.map(font => [font.id, font.codePointRanges])),
      assets: { resolve: resolvePreviewAsset },
    }).then(async result => {
      if (!current) return;
      host.replaceChildren(result.svg);
      await globalThis.document.fonts.ready;
      await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
      if (!current) return;
      const overflowing = [...result.svg.querySelectorAll<HTMLElement>("[data-overflow-policy]")]
        .filter(element => element.scrollWidth > element.clientWidth + 1 || element.scrollHeight > element.clientHeight + 1);
      setOverflowIds([...new Set(overflowing.map(element => element.closest("[data-element-id]")?.getAttribute("data-element-id")).filter((id): id is string => Boolean(id)))]);
      setStatus(overflowing.length > 0 ? `ردیف ${rowIndex + 1}: متن از محدودهٔ طراحی بیرون می‌زند.` : "");
    }).catch(reason => {
      if (current) setStatus(reason instanceof Error ? `پیش‌نمایش آماده نشد: ${reason.message}` : "پیش‌نمایش آماده نشد.");
    });
    return () => { current = false; };
  }, [dataset, document, mappings, rowIndex, variables]);

  if (rowIndices.length === 0) return <p dir="rtl" role="status">برای پیش‌نمایش دست‌کم یک ردیف انتخاب کنید.</p>;
  return <section className="wizard-rendered-preview"><h2 className="wizard-sr-only">پیش‌نمایش طولانی‌ترین ردیف</h2>
    <div className="generation-preview" ref={hostRef} role="img" aria-label={`پیش‌نمایش ردیف ${(rowIndex ?? 0) + 1}`} />
    {(status || overflowIds.length > 0) && <div className="wizard-preview-caption" dir="rtl">
      {status && <p aria-live="polite">{status}</p>}
      {overflowIds.length > 0 && <ul>{overflowIds.map(id => <li key={id}>سرریز متن در ردیف {(rowIndex ?? 0) + 1} · <Link href={`/workspace/documents/${document.id}/edit?elementId=${encodeURIComponent(id)}`}>ویرایش {findElement(document.design.elements, id)?.name ?? "کادر متن"}</Link></li>)}</ul>}
    </div>}
  </section>;
}

export function GenerationSetupPage() {
  const router = useRouter();
  const [step, setStep] = useState(0);
  const submission = useRef<{ key: string; body: GenerationValidationRequest } | null>(null);
  const sending = useRef(false);
  const [uncertain, setUncertain] = useState(false);
  const [acknowledged, setAcknowledged] = useState(false);
  const [documents, setDocuments] = useState<Array<{ id: string; title: string }>>([]);
  const [documentId, setDocumentId] = useState("");
  const [datasetId, setDatasetId] = useState("");
  const [document, setDocument] = useState<PersistedDocument | null>(null);
  const [dataset, setDataset] = useState<DatasetDocument | null>(null);
  const [mappings, setMappings] = useState<Record<string, Mapping>>({});
  const [allRows, setAllRows] = useState(true);
  const [selectedRows, setSelectedRows] = useState<Set<number>>(new Set());
  const [format, setFormat] = useState<"pdf" | "png" | "jpeg">("pdf");
  const [dpi, setDpi] = useState(150);
  const [jpegBackground, setJpegBackground] = useState("#FFFFFF");
  const [filenameColumnId, setFilenameColumnId] = useState("");
  const [filenameTemplate, setFilenameTemplate] = useState<FilenamePart[] | null>(null);
  const filenameTooLong = filenameTemplate !== null && (filenameTemplate.length > 32 || filenameTemplate.reduce((sum, part) => sum + (part.text?.length ?? 0), 0) > 120);
  const [validation, setValidation] = useState<GenerationValidation | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [recipientMode, setRecipientMode] = useState<"create" | "paste" | null>(null);
  const [recipientName, setRecipientName] = useState("");
  const [recipientText, setRecipientText] = useState("");
  const [hasHeader, setHasHeader] = useState(true);
  const [recipientError, setRecipientError] = useState("");
  const [recipientBusy, setRecipientBusy] = useState(false);
  const createdRecipient = useRef<DatasetDocument | null>(null);
  const recipientDialog = useRef<HTMLDialogElement>(null);
  useEffect(() => { if (recipientMode) recipientDialog.current?.showModal(); }, [recipientMode]);

  function openRecipient(mode: "create" | "paste") {
    setRecipientName(""); setRecipientText(""); setHasHeader(true); setRecipientError("");
    createdRecipient.current = null; setRecipientMode(mode);
  }
  async function createRecipient(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault(); setRecipientError("");
    const pasted = recipientMode === "paste" ? parseClipboardTable(recipientText) : [];
    const width = Math.max(0, ...pasted.map(row => row.length));
    const rows = hasHeader ? pasted.slice(1) : pasted;
    if (recipientMode === "paste" && (!recipientText.trim() || width > maxDatasetColumns || rows.length > maxDatasetRows)) {
      setRecipientError("داده‌ها را وارد کنید و سقف ۱۰۰ ستون و ۵۰۰ ردیف را رعایت کنید."); return;
    }
    const headers = hasHeader ? pasted[0] ?? [] : [];
    const columns = Array.from({ length: width }, (_, i) => createColumn(headers[i] ?? "", i));
    if (recipientMode === "paste" && new Set(columns.map(c => c.header.normalize("NFKC").toLowerCase())).size !== columns.length) {
      setRecipientError("نام ستون‌ها باید یکتا باشد."); return;
    }
    setRecipientBusy(true);
    try {
      const created = createdRecipient.current ?? await createDataset(recipientName.trim());
      createdRecipient.current = created;
      if (recipientMode === "paste") {
        const data = { schemaVersion: 1 as const, columns, rows: rows.map(row => Array.from({ length: width }, (_, i) => row[i] ?? "")) };
        await saveDataset(created.id, data, created.eTag, crypto.randomUUID());
      }
      selectDataset(created); setRecipientMode(null); createdRecipient.current = null;
    } catch (reason) { setRecipientError(reason instanceof Error ? reason.message : "ساخت مجموعه‌داده انجام نشد."); }
    finally { setRecipientBusy(false); }
  }
  const [rerunSetup, setRerunSetup] = useState<{
    batchId: string; documentId: string; documentRevisionId: string; datasetId: string; datasetRevisionId: string;
    selectedRows: number[]; bindings: GenerationBinding[]; output: { format: "pdf" | "png" | "jpeg"; dpi: number | null; jpegBackground: string | null; filenameColumnId: string | null; filenameTemplate?: FilenamePart[] | null };
  } | null>(null);
  const [revisionMode, setRevisionMode] = useState<"original" | "latest">("original");
  const [revisionConfirmed, setRevisionConfirmed] = useState(false);
  const [originalColumns, setOriginalColumns] = useState<DatasetDocument["data"]["columns"]>([]);
  const [revisionDates, setRevisionDates] = useState<{ document: string; dataset: string } | null>(null);

  useEffect(() => {
    if (!rerunSetup) return;
    let current = true;
    void fetch(`/api/v1/datasets/${encodeURIComponent(rerunSetup.datasetId)}/revisions/${encodeURIComponent(rerunSetup.datasetRevisionId)}`, { credentials: "include", cache: "no-store" })
      .then(async response => { if (!response.ok) throw new Error(); return await response.json() as { data: DatasetDocument["data"] }; })
      .then(revision => { if (current) setOriginalColumns(revision.data.columns); })
      .catch(() => { if (current) setError("ستون‌های نسخهٔ پیشین بارگیری نشدند."); });
    return () => { current = false; };
  }, [rerunSetup]);

  useEffect(() => {
    const query = new URLSearchParams(window.location.search);
    const batchId = query.get("rerunBatchId");
    if (!batchId) {
      setDocumentId(query.get("documentId") ?? "");
      setDatasetId(query.get("datasetId") ?? "");
      const rows = query.get("rows");
      if (rows !== null) {
        setAllRows(false); setSelectedRows(new Set(rows.split(",").filter(value => /^\d{1,3}$/.test(value)).map(Number).filter(index => index < maxDatasetRows)));
      }
      if (query.get("documentId")) setStep(1);
    }
    if (batchId) setStep(1);
    if (!batchId) return;
    let current = true;
    void fetch(`/api/v1/batches/${encodeURIComponent(batchId)}/rerun-setup`, { credentials: "include", cache: "no-store" })
      .then(async response => { if (!response.ok) throw new Error("نسخه‌های ذخیره‌شده برای تنظیم اجرای تازه در دسترس نیستند."); return await response.json() as NonNullable<typeof rerunSetup>; })
      .then(setup => {
        if (!current) return;
        setRerunSetup(setup); setDocumentId(setup.documentId); setDatasetId(setup.datasetId);
        setAllRows(false); setSelectedRows(new Set(setup.selectedRows)); setFormat(setup.output.format);
        setDpi(setup.output.dpi ?? 150); setJpegBackground(setup.output.jpegBackground ?? "#FFFFFF");
        setFilenameColumnId(setup.output.filenameColumnId ?? "");
        setFilenameTemplate(setup.output.filenameTemplate ?? null);
      }).catch(reason => { if (current) setError(reason instanceof Error ? reason.message : "تنظیم اجرای تازه بارگیری نشد."); });
    return () => { current = false; };
  }, []);

  useEffect(() => {
    void fetch("/api/v1/documents?limit=100", { credentials: "include", cache: "no-store" }).then(async response => {
        if (!response.ok) throw new Error("سندها بارگیری نشدند.");
        const body = await response.json() as { items: Array<{ id: string; title: string }> };
        setDocuments(body.items);
      }).catch(reason => setError(reason instanceof Error ? reason.message : "بارگیری انجام نشد."));
  }, []);

  useEffect(() => {
    let current = true;
    setDocument(null); setDataset(null); setValidation(null); setMappings({});
    if (documentId) void (async () => {
      const value = await loadDocument(documentId);
      if (rerunSetup?.documentId === documentId && revisionMode === "original") {
        const revisionResponse = await fetch(`/api/v1/documents/${encodeURIComponent(documentId)}/revisions/${encodeURIComponent(rerunSetup.documentRevisionId)}`, { credentials: "include", cache: "no-store" });
        if (!revisionResponse.ok) throw new Error();
        const revision = await revisionResponse.json() as { id: string; design: DocresaDocumentV1; createdAt: string };
        value.currentRevisionId = revision.id; value.design = revision.design;
        if (current) setRevisionDates(previous => ({ document: revision.createdAt, dataset: previous?.dataset ?? "" }));
      } else if (current && rerunSetup?.documentId === documentId) {
        const date = await revisionDate("documents", documentId, value.currentRevisionId);
        if (current) setRevisionDates(previous => ({ document: date, dataset: previous?.dataset ?? "" }));
      }
      if (current) setDocument(value);
    })().catch(() => { if (current) setError("سند انتخاب‌شده بارگیری نشد."); });
    if (datasetId) void loadDataset(datasetId).then(value => {
      if (!current) return;
      if (rerunSetup?.datasetId === datasetId && revisionMode === "original") {
        void fetch(`/api/v1/datasets/${encodeURIComponent(datasetId)}/revisions/${encodeURIComponent(rerunSetup.datasetRevisionId)}`, { credentials: "include", cache: "no-store" })
          .then(async response => { if (!response.ok) throw new Error(); return await response.json() as { id: string; data: DatasetDocument["data"]; createdAt: string }; })
          .then(revision => { if (current) { setDataset({ ...value, currentRevisionId: revision.id, data: revision.data }); setSelectedRows(new Set(rerunSetup.selectedRows)); setRevisionDates(previous => ({ document: previous?.document ?? "", dataset: revision.createdAt })); } })
          .catch(() => { if (current) setError("نسخهٔ مجموعه‌داده برای اجرای تازه بارگیری نشد."); });
      } else { setDataset(value); if (rerunSetup?.datasetId === datasetId) {
        void revisionDate("datasets", datasetId, value.currentRevisionId).then(date => { if (current) setRevisionDates(previous => ({ document: previous?.document ?? "", dataset: date })); })
          .catch(() => { if (current) setError("تاریخ نسخهٔ داده بارگیری نشد."); });
        setSelectedRows(new Set(rerunSetup.selectedRows.filter(index => index < value.data.rows.length)));
      } else { setSelectedRows(previous => new Set([...previous].filter(index => index < value.data.rows.length))); setFilenameColumnId(""); } }
    }).catch(() => { if (current) setError("مجموعه‌دادهٔ انتخاب‌شده بارگیری نشد."); });
    return () => { current = false; };
  }, [documentId, datasetId, rerunSetup, revisionMode]);

  const variables = useMemo(() => document ? referencedVariables(document.design) : [], [document]);

  useEffect(() => {
    if (!dataset || variables.length === 0) return;
    if (rerunSetup?.documentId === documentId && rerunSetup.datasetId === datasetId) {
      const saved = new Map(rerunSetup.bindings.map(binding => [binding.variableId, binding]));
      setMappings(Object.fromEntries(variables.map(variable => {
        const binding = saved.get(variable.id);
        const column = dataset.data.columns.find(item => item.id === binding?.columnId);
        const old = originalColumns.find(item => item.id === binding?.columnId);
        const suggested = !column && binding?.source === "column" ? suggest(variable, dataset) : null;
        const unchanged = revisionMode === "original" || (Boolean(column) && column?.header === old?.header);
        return [variable.id, binding?.source === "column" && column
          ? { source: "column", columnId: column.id, confirmed: unchanged }
          : suggested ? { source: "column", columnId: suggested, confirmed: false }
          : { source: "default", columnId: null, confirmed: revisionMode === "original" && binding?.source === "default" }];
      })));
      return;
    }
    setMappings(Object.fromEntries(variables.map(variable => {
      const columnId = suggest(variable, dataset);
      return [variable.id, columnId ? { source: "column", columnId, confirmed: false } :
        { source: "default", columnId: null, confirmed: false }];
    })));
  }, [dataset, variables, rerunSetup, documentId, datasetId, revisionMode, originalColumns]);

  function updateMapping(variableId: string, next: Mapping) {
    setMappings(current => ({ ...current, [variableId]: next })); setValidation(null);
  }

  function requestBody(): GenerationValidationRequest | null {
    if (!document || !dataset) return null;
    const bindings: GenerationBinding[] = variables.map(variable => {
      const mapping = mappings[variable.id];
      return mapping?.source === "column" && mapping.columnId
        ? { variableId: variable.id, source: "column", columnId: mapping.columnId }
        : { variableId: variable.id, source: "default" };
    });
    return {
      documentRevisionId: document.currentRevisionId, datasetRevisionId: dataset.currentRevisionId,
      rowSelection: allRows ? { kind: "all" } : { kind: "indices", indices: [...selectedRows].sort((a, b) => a - b) },
      bindings, output: { format, dpi: format === "pdf" ? null : dpi, jpegBackground: format === "jpeg" ? jpegBackground : null, filenameColumnId: filenameColumnId || null,
        filenameTemplate: filenameColumnId ? null : filenameTemplate?.length === 0 ? null : filenameTemplate ?? [{ text: document.title.slice(0, 120), variableId: null }] },
      acknowledgedWarningCodes: [],
    };
  }

  async function validate() {
    const body = requestBody();
    if (!body) return;
    setBusy(true); setError(""); setAcknowledged(false);
    try {
      const result = await validateGeneration(body);
      setValidation(result);
    } catch (reason) { setError(reason instanceof Error ? reason.message : "اعتبارسنجی انجام نشد."); }
    finally { setBusy(false); }
  }

  async function submitBatch() {
    if (sending.current) return;
    if (!submission.current) {
      const body = requestBody();
      if (!body || !validation?.canGenerate || (validation.warningCodes.length > 0 && !acknowledged)) return;
      submission.current = { key: crypto.randomUUID(), body: { ...body, acknowledgedWarningCodes: validation.warningCodes } };
    }
    const pending = submission.current;
    sending.current = true; setBusy(true); setError("");
    try {
      const response = await csrfFetch("/api/v1/batches", {
        method: "POST", headers: { "Content-Type": "application/json", "Idempotency-Key": pending.key },
        body: JSON.stringify(pending.body),
      });
      if (!response.ok) {
        if (response.status < 500) {
          submission.current = null; setUncertain(false); setValidation(null);
          const problem = await response.json().catch(() => null) as { detail?: string } | null;
          setError(problem?.detail ?? "درخواست تولید پذیرفته نشد. تنظیمات را بررسی کنید.");
          return;
        }
        throw new Error("پاسخ قطعی از سرویس دریافت نشد.");
      }
      const result = await response.json() as { id: string };
      router.push("/workspace/generation/progress?batchId=" + encodeURIComponent(result.id));
    } catch {
      setUncertain(true);
      setError("نتیجهٔ ارسال مشخص نیست. برای جلوگیری از تولید تکراری، همین درخواست را دوباره بررسی کنید.");
    } finally { sending.current = false; setBusy(false); }
  }

  function selectDataset(item: DatasetSummary) {
    if (item.id !== datasetId) {
      const restore = rerunSetup?.datasetId === item.id && rerunSetup.documentId === documentId;
      setDatasetId(item.id); setAllRows(!restore); setSelectedRows(new Set(restore ? rerunSetup.selectedRows : [])); setFilenameColumnId("");
    }
    setValidation(null);
  }
  function toggleRow(index: number, checked: boolean) {
    if (!dataset) return;
    const next = allRows ? new Set(dataset.data.rows.map((_, i) => i)) : new Set(selectedRows);
    if (checked) next.add(index); else next.delete(index);
    setAllRows(next.size === dataset.data.rows.length); setSelectedRows(next); setValidation(null);
  }
  function toggleAllRows() {
    setAllRows(!allRows); setSelectedRows(new Set()); setValidation(null);
  }
  function editDatasetHref() {
    const query = new URLSearchParams({ documentId });
    if (!allRows) query.set("rows", [...selectedRows].sort((a, b) => a - b).join(","));
    return `/workspace/datasets/${encodeURIComponent(datasetId)}?${query}`;
  }

  const preview = step === 1
    ? document ? <div className="wizard-editable-preview">
      <WizardDocumentPreview design={document.design} />
      <Link className="wizard-edit-overlay" href={`/workspace/documents/${encodeURIComponent(document.id)}/edit`}><span className="button primary">ویرایش سند</span></Link>
    </div> : <p role="status">در حال بارگیری سند…</p>
    : step === 2 && document && dataset
      ? <GenerationPreview document={document} dataset={dataset} variables={variables} mappings={mappings}
          rowIndices={allRows ? dataset.data.rows.map((_, index) => index) : [...selectedRows].sort((a, b) => a - b)} />
      : undefined;
  const footer = step === 1 ? <div className="wizard-actions">
    <button className="button primary" type="button" disabled={!document || !dataset || !dataset.data.rows.length || (!allRows && !selectedRows.size) || busy} onClick={() => setStep(2)}>ادامه به تنظیم پردازش</button>
    <button className="button" type="button" onClick={() => setStep(0)}>بازگشت</button>
  </div> : step === 2 ? <div className="wizard-actions">
    <button className="button primary" type="button"
      disabled={busy || (!uncertain && (!document || !dataset || (Boolean(rerunSetup) && revisionMode === "latest" && !revisionConfirmed) ||
        variables.some(variable => !mappings[variable.id]?.confirmed) || filenameTooLong || (!allRows && selectedRows.size === 0) ||
        (Boolean(validation?.canGenerate && validation.warningCodes.length) && !acknowledged)))}
      onClick={() => { if (uncertain || validation?.canGenerate) void submitBatch(); else void validate(); }}>
      {busy ? "در حال بررسی…" : uncertain ? "بررسی دوبارهٔ همان درخواست" : validation?.canGenerate ? "ادامه و شروع تولید" : "ادامه به پردازش"}
    </button>
    {!uncertain && <button className="button" type="button" disabled={busy} onClick={() => setStep(1)}>بازگشت به تنظیم داده‌ها</button>}
  </div> : undefined;
  return <WizardFrame step={step} preview={step === 1 || step === 2 ? preview ?? <p role="status">در حال آماده‌سازی پیش‌نمایش…</p> : undefined} footer={footer}>
    <Heading title={step === 0 ? "انتخاب سند" : step === 1 ? "تنظیم داده‌ها" : "تنظیم پردازش"} description={step === 1 ? "طرح سند را بررسی و داده‌های تولید را انتخاب کنید." : step === 2 ? "اتصال متغیرها و تنظیمات خروجی را بررسی کنید." : "یک سند ذخیره‌شده برای تولید انتخاب کنید."} />
    <div className="generation-form">
      {error && <Notice error>{error}</Notice>}
      <fieldset className="generation-fields" disabled={busy || uncertain}>
      {step > 0 && rerunSetup && <section className="generation-section"><h2>نسخه‌های اجرای تازه</h2>
        <label><input type="radio" name="revisionMode" checked={revisionMode === "original"} onChange={() => { setRevisionMode("original"); setRevisionConfirmed(false); }} /> اجرای دوباره با داده‌های قبلی</label>
        <label><input type="radio" name="revisionMode" checked={revisionMode === "latest"} onChange={() => { setRevisionMode("latest"); setRevisionConfirmed(false); }} /> استفاده از آخرین داده‌ها</label>
        {revisionDates && <p>تاریخ نسخهٔ سند: {formatRevisionDate(revisionDates.document)} · تاریخ نسخهٔ داده: {formatRevisionDate(revisionDates.dataset)}</p>}
        {revisionMode === "latest" && <>
          <p>ردیف‌های پیشین بر اساس شمارهٔ ردیف انتخاب می‌شوند. ترتیب و نام‌ها را پیش از تولید بررسی کنید.</p>
          <ul>{originalColumns.map(old => {
            const next = dataset?.data.columns.find(column => column.id === old.id);
            return !next || next.header !== old.header ? <li key={old.id}>{old.header} · {next ? `نام تازه ${next.header}` : "ستون حذف شده است"}</li> : null;
          })}</ul>
          <label className="generation-confirm"><input type="checkbox" checked={revisionConfirmed} onChange={event => { setRevisionConfirmed(event.target.checked); setValidation(null); }} /> نسخه‌ها و ردیف‌های تازه را بررسی کردم</label>
        </>}
      </section>}
      {step === 0 && <section className="generation-section"><h2>سندهای ذخیره‌شده</h2>
        <label>سند<select value={documentId} onChange={event => { setDocumentId(event.target.value); setFilenameTemplate(null); setFilenameColumnId(""); }}><option value="">انتخاب سند</option>{documents.map(item => <option key={item.id} value={item.id}>{item.title}</option>)}</select></label>
        <button className="button primary" type="button" disabled={!document} onClick={() => setStep(1)}>ادامه</button>
      </section>}
      {step === 1 && <>
      <section className="generation-section"><div className="dataset-section-heading"><h2>مجموعه‌داده‌ها</h2>
        <div className="dataset-header-actions"><Link className="button dataset-small-action" href={`/workspace/datasets/new?documentId=${encodeURIComponent(documentId)}`}>وارد کردن</Link>
          <button type="button" className="button dataset-small-action" onClick={() => openRecipient("paste")}>چسباندن</button>
          <button type="button" className="button dataset-small-action" onClick={() => openRecipient("create")}>ساخت</button></div></div>
        <GenerationDatasetPicker selected={dataset} onSelect={selectDataset} />
      </section>
      {dataset && <><GenerationDatasetTable key={dataset.currentRevisionId} data={dataset.data} allRows={allRows} selectedRows={selectedRows}
        onToggle={toggleRow} onToggleAll={toggleAllRows} />
        <div><Link className="button dataset-small-action" href={editDatasetHref()}>ویرایش داده‌ها</Link></div></>}
      {dataset && !allRows && !selectedRows.size && <p role="status">برای ادامه دست‌کم یک ردیف را انتخاب کنید.</p>}
      </>}
      {step === 2 && document && dataset && <>
        <section className="generation-section generation-connection-section"><h2>اتصال متغیرها</h2>{variables.length === 0 ? <p>این سند متغیر مرجع ندارد و برای هر ردیف مقدار متنی لازم نیست.</p> : <div className="generation-mapping" role="table" aria-label="اتصال متغیرها">
          <div className="generation-map-heading" role="row"><span role="columnheader">متغیر سند</span><span role="columnheader">متغیر مجموعه‌داده</span><span role="columnheader">بررسی اتصال</span></div>
          {variables.map(variable => {
          const mapping = mappings[variable.id] ?? { source: "default" as const, columnId: null, confirmed: false };
          return <div className="generation-map-row" role="row" id={`mapping-${variable.id}`} key={variable.id}>
            <div role="cell" data-label="متغیر سند"><strong>{variable.label}</strong><div className="muted"><bdi>{variable.key}</bdi>{variable.required ? " · الزامی" : " · اختیاری"}</div></div>
            <div role="cell" data-label="متغیر مجموعه‌داده"><select aria-label={`اتصال ${variable.label}`} value={mapping.source === "column" ? mapping.columnId ?? "" : "default"} onChange={event => updateMapping(variable.id, event.target.value === "default" ? { source: "default", columnId: null, confirmed: false } : { source: "column", columnId: event.target.value, confirmed: false })}>
              <option value="default">فقط مقدار پیش‌فرض</option>{dataset.data.columns.map(column => <option key={column.id} value={column.id}>{column.header}</option>)}
            </select></div>
            <div role="cell" data-label="بررسی اتصال"><button type="button" className="generation-confirm-toggle" aria-label={`تأیید اتصال ${variable.label}`} aria-pressed={mapping.confirmed} onClick={() => updateMapping(variable.id, { ...mapping, confirmed: !mapping.confirmed })}>
              <svg aria-hidden="true" width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round">{mapping.confirmed ? <path d="m3 8 3 3 7-7" /> : <circle cx="8" cy="8" r="5" />}</svg>تأیید اتصال
            </button></div>
          </div>;
        })}</div>}</section>
        <section className="generation-section"><h2>خروجی</h2><div className="generation-output">
          <div className="generation-format"><span id="output-format-label">نوع فایل</span>
            <div className="generation-format-options" role="group" aria-labelledby="output-format-label">
              {(["pdf", "png", "jpeg"] as const).map(value => <button key={value} type="button" aria-pressed={format === value}
                onClick={() => { setFormat(value); setValidation(null); }}>{value.toUpperCase()}</button>)}
            </div>
          </div>
          {format !== "pdf" && <div className="generation-format"><span id="output-dpi-label">وضوح</span>
            <div className="generation-format-options" role="group" aria-labelledby="output-dpi-label" dir="ltr">
              {[72, 96, 150, 300].map(value => <button key={value} type="button" aria-pressed={dpi === value}
                onClick={() => { setDpi(value); setValidation(null); }}>{value}</button>)}
            </div>
          </div>}
          {format === "jpeg" && <label className="generation-color-field">پس‌زمینهٔ JPEG
            <span><input type="color" value={jpegBackground} onChange={event => { setJpegBackground(event.target.value); setValidation(null); }} />
              <bdi>{jpegBackground.toUpperCase()}</bdi></span>
          </label>}
          <div><span className="filename-label">قالب نام فایل‌ها</span>
            <FilenameTemplateEditor parts={filenameTemplate ?? [{ text: (filenameColumnId ? dataset.data.columns.find(column => column.id === filenameColumnId)?.header ?? document.title : document.title).slice(0, 120), variableId: null }]}
              variables={variables} onChange={parts => { setFilenameTemplate(parts); setFilenameColumnId(""); setValidation(null); }} />
            {filenameTooLong && <p role="alert">قالب نام فایل می‌تواند حداکثر ۱۲۰ نویسه و ۳۲ بخش داشته باشد.</p>}
          </div>
        </div></section>
        {variables.filter(variable => !mappings[variable.id]?.confirmed).map(variable => <p key={variable.id}><a href={`#mapping-${variable.id}`}>برای ادامه، اتصال {variable.label} را تأیید کنید.</a></p>)}
        {validation && <section className="generation-section" aria-live="polite"><h2>{validation.canGenerate ? "اعتبارسنجی کامل شد" : "موارد نیازمند اصلاح"}</h2><p>{validation.validRows} ردیف معتبر از {validation.selectedRows} ردیف انتخاب‌شده · {validation.errorCount} خطا</p>
          {validation.layoutValidation === "previewed_rows_only" && <p>چیدمان متن در این بررسی اجرا نمی‌شود؛ پیش‌نمایش ردیف‌ها در مرحلهٔ بعد چیدمان را می‌سنجد.</p>}
          <ul className="generation-diagnostics">{[...new Map(validation.diagnostics.map(item => [`${item.code}:${item.variableId ?? ""}:${item.columnId ?? ""}:${item.code === "default_substitution" ? "" : item.rowIndex ?? ""}`, item])).values()].map((item, index) => <li key={`${item.code}-${index}`}>{item.code === "unused_column" ? unusedColumnMessage(item.columnId, dataset?.data.columns ?? []) : messages[item.code] ?? item.code}{item.variableId && <> · <a href={`#mapping-${item.variableId}`}>اتصال {variables.find(variable => variable.id === item.variableId)?.label ?? "متغیر"}</a></>}{item.rowIndex !== null && item.code !== "default_substitution" ? ` · ردیف ${Number(item.rowIndex) + 1}` : ""}</li>)}</ul>
          {validation.diagnosticsTruncated && <Notice inline>تعداد زیادی نتیجه وجود دارد؛ جمع تفکیکی: {validation.aggregateCounts.map(item => `${messages[item.code] ?? item.code}: ${item.count}`).join("، ")}</Notice>}
          {validation.warningCodes.length > 0 && <p>هشدارها: {validation.warningCodes.map(code => messages[code] ?? code).join(" · ")}</p>}
          {validation.warningCodes.length > 0 && <label className="generation-confirm"><input type="checkbox" checked={acknowledged} onChange={event => setAcknowledged(event.target.checked)} />هشدارها را بررسی کردم</label>}
          {validation.canGenerate && <Notice inline>این بررسی همهٔ مقادیر را پوشش می‌دهد. چیدمان هر پیش‌نمایش در مرورگر سنجیده می‌شود؛ ردیف‌های پیش‌نمایش‌نشده هنوز از نظر چیدمان تأیید نشده‌اند.</Notice>}
        </section>}
      </>}
      </fieldset>
      {recipientMode && <dialog ref={recipientDialog} className="confirm-dialog" onCancel={() => { if (!recipientBusy) setRecipientMode(null); }}>
        <form className="stack-form" onSubmit={event => void createRecipient(event)}><h2>{recipientMode === "paste" ? "چسباندن داده‌ها" : "ساخت مجموعه‌داده"}</h2>
          <label>نام مجموعه‌داده<input required maxLength={200} value={recipientName} onChange={event => setRecipientName(event.target.value)} /></label>
          {recipientMode === "paste" && <><label>داده‌های صفحه‌گسترده<textarea required rows={6} value={recipientText} onChange={event => setRecipientText(event.target.value)} /></label>
            <label className="generation-confirm"><input type="checkbox" checked={hasHeader} onChange={event => setHasHeader(event.target.checked)} />ردیف نخست نام ستون‌هاست</label></>}
          {recipientError && <Notice error>{recipientError}</Notice>}
          <div className="actions"><button className="button primary" disabled={recipientBusy}>ساخت و انتخاب</button><button type="button" className="button" disabled={recipientBusy} onClick={() => setRecipientMode(null)}>لغو</button></div>
        </form></dialog>}
    </div>
  </WizardFrame>;
}
