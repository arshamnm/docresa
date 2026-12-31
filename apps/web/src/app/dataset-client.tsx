"use client";
import { ValidatedForm } from "./validated-form";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useCallback, useEffect, useMemo, useRef, useState, type ClipboardEvent, type KeyboardEvent } from "react";
import { useVirtualizer } from "@tanstack/react-virtual";
import { createDataset, deleteDataset, DatasetApiError, listDatasets, loadDataset, renameDataset, saveDataset, type DatasetDocument, type DatasetSummary, type DatasetTable } from "../api/datasets";
import { DatasetDeleteDialog } from "./dataset-delete-dialog";
import { Heading, Notice, WorkspaceFrame } from "./components";
import { createColumn, headerIssues, maxDatasetColumns, maxDatasetRows, parseClipboardTable, pasteRectangle } from "./datasets/dataset-grid";
import { EditorIcon, type EditorIconName } from "./editor/editor-icon";
import { useLeaveGuard } from "./leave-guard";

const dateFormatter = new Intl.DateTimeFormat("fa-IR", { dateStyle: "medium" });

export function DatasetListPage() {
  const router = useRouter();
  const [items, setItems] = useState<DatasetSummary[]>([]);
  const [search, setSearch] = useState("");
  const [appliedSearch, setAppliedSearch] = useState("");
  const [cursor, setCursor] = useState<string | null>(null);
  const [name, setName] = useState("");
  const [creating, setCreating] = useState(false);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [deleteTarget, setDeleteTarget] = useState<DatasetSummary | null>(null);
  const [deleting, setDeleting] = useState(false);
  const [deleteError, setDeleteError] = useState("");

  const load = useCallback(async (query = "", next?: string, append = false) => {
    setLoading(true); setError("");
    try {
      const page = await listDatasets(query, next);
      setItems(current => append ? [...current, ...page.items] : page.items);
      setCursor(page.nextCursor);
    } catch (reason) {
      if (reason instanceof Error && "status" in reason && reason.status === 401) router.replace(`/login?returnTo=${encodeURIComponent(window.location.pathname)}`);
      else setError(reason instanceof Error ? reason.message : "بارگیری انجام نشد.");
    } finally { setLoading(false); }
  }, [router]);
  useEffect(() => { void load(""); }, [load]);

  async function create(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault(); setCreating(true); setError("");
    try { const dataset = await createDataset(name.trim()); router.push(`/workspace/datasets/${dataset.id}`); }
    catch (reason) { setError(reason instanceof Error ? reason.message : "ساخت مجموعه‌داده انجام نشد."); }
    finally { setCreating(false); }
  }

  async function remove() {
    if (!deleteTarget || deleting) return;
    setDeleting(true); setDeleteError("");
    try {
      await deleteDataset(deleteTarget.id, deleteTarget.eTag);
      setItems(current => current.filter(item => item.id !== deleteTarget.id)); setDeleteTarget(null);
    } catch (reason) {
      if (reason instanceof DatasetApiError && (reason.status === 412 || reason.status === 404)) {
        setDeleteTarget(null); await load(appliedSearch); setError(reason.message);
      } else setDeleteError(reason instanceof Error ? reason.message : "حذف مجموعه‌داده انجام نشد.");
    } finally { setDeleting(false); }
  }

  return <WorkspaceFrame active="datasets">
    <div className="workspace-heading"><Heading title="مجموعه‌داده‌های من" description="جدول‌های مستقل برای استفاده در چند طرح" /><div className="actions"><Link className="button" href="/workspace/datasets/new">وارد کردن داده و قالب‌ها</Link><Link className="button" href="/workspace">بازگشت به سندها</Link></div></div>
    {error && <Notice error>{error}</Notice>}
    <ValidatedForm className="stack-form dataset-create setup-card" onSubmit={create}>
      <label>نام مجموعه‌داده<input value={name} onChange={event => setName(event.target.value)} required maxLength={200} placeholder="مثلاً دریافت‌کنندگان گواهی" /></label>
      <button className="button primary" disabled={creating}>{creating ? "در حال ساخت…" : "ساخت مجموعه‌داده"}</button>
    </ValidatedForm>
    <ValidatedForm className="search-row" onSubmit={event => { event.preventDefault(); setAppliedSearch(search); void load(search); }}>
      <label className="search-box"><span aria-hidden="true">⌕</span><input aria-label="جست‌وجوی مجموعه‌داده" placeholder="جست‌وجوی نام مجموعه‌داده" value={search} onChange={event => setSearch(event.target.value)} /></label>
      <button className="button" type="submit">جست‌وجو</button>
      {appliedSearch && <button className="text-button" type="button" onClick={() => { setSearch(""); setAppliedSearch(""); void load(""); }}>پاک‌کردن</button>}
    </ValidatedForm>
    {loading && <p role="status" className="muted">در حال بارگیری…</p>}
    {!loading && !error && items.length === 0 && <div className="empty-state"><span className="empty-icon" aria-hidden="true">▦</span><h2>{appliedSearch ? "مجموعه‌داده‌ای با این نام پیدا نشد." : "هنوز مجموعه‌داده‌ای ندارید."}</h2><p>یک جدول بسازید و آن را در چند طرح به کار ببرید.</p></div>}
    {items.length > 0 && <div className="dataset-list" aria-label="مجموعه‌داده‌ها">{items.map(dataset => <article className="dataset-card" key={dataset.id}>
      <span className="dataset-icon" aria-hidden="true">▦</span><div className="dataset-card-main"><Link href={`/workspace/datasets/${dataset.id}`}>{dataset.name}</Link><p>آخرین تغییر: <time dateTime={dataset.updatedAt}>{dateFormatter.format(new Date(dataset.updatedAt))}</time></p></div>
      <span className="dataset-version">نسخهٔ {new Intl.NumberFormat("fa-IR").format(Number(dataset.version))}</span><button className="button danger-outline" type="button" aria-label={`حذف ${dataset.name}`} onClick={() => { setDeleteError(""); setDeleteTarget(dataset); }}>حذف</button>
    </article>)}</div>}
    {cursor && <div className="load-more"><button className="button" disabled={loading} onClick={() => void load(appliedSearch, cursor, true)}>بارگیری بیشتر</button></div>}
    {deleteTarget && <DatasetDeleteDialog name={deleteTarget.name} busy={deleting} error={deleteError}
      onCancel={() => setDeleteTarget(null)} onConfirm={() => void remove()} />}
  </WorkspaceFrame>;
}

type CellLocation = { row: number; column: number };

export function DatasetEditorPage({ datasetId }: { datasetId: string }) {
  const router = useRouter();
  const [returnDocumentId, setReturnDocumentId] = useState("");
  const [returnRows, setReturnRows] = useState<string | null>(null);
  useEffect(() => {
    const query = new URLSearchParams(window.location.search);
    const id = query.get("documentId") ?? "";
    if (/^[0-9a-f-]{36}$/i.test(id)) setReturnDocumentId(id);
    const rows = query.get("rows");
    if (rows !== null && rows.length <= 2000 && /^(?:\d{1,3}(?:,\d{1,3})*)?$/.test(rows)) setReturnRows(rows);
  }, []);
  const [dataset, setDataset] = useState<DatasetDocument | null>(null);
  const [table, setTable] = useState<DatasetTable | null>(null);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [dirty, setDirty] = useState(false);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [conflict, setConflict] = useState(false);
  const [undoReady, setUndoReady] = useState(false);
  const [redoReady, setRedoReady] = useState(false);
  const [activeCell, setActiveCell] = useState<CellLocation | null>(null);
  const [pasteText, setPasteText] = useState("");
  const [pasteHeaders, setPasteHeaders] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const [deleting, setDeleting] = useState(false);
  const [deleteError, setDeleteError] = useState("");
  const deleteIntent = useRef(false);
  const deleted = useRef(false);
  const pendingFocus = useRef<CellLocation | null>(null);
  const gridScroll = useRef<HTMLDivElement>(null);
  const history = useRef<DatasetTable[]>([]);
  const future = useRef<DatasetTable[]>([]);
  const inFlight = useRef(false);
  const pendingSave = useRef<{ id: string; data: DatasetTable } | null>(null);
  const etagRef = useRef("");
  const tableRef = useRef<DatasetTable | null>(null);
  const savedTable = useRef<DatasetTable | null>(null);
  const virtualizer = useVirtualizer({ count: table?.rows.length ?? 0, getScrollElement: () => gridScroll.current, estimateSize: () => 44, overscan: 8 });
  const columnVirtualizer = useVirtualizer({ count: table?.columns.length ?? 0, getScrollElement: () => gridScroll.current,
    estimateSize: () => 160, horizontal: true, isRtl: true, paddingStart: 48, paddingEnd: 52, overscan: 2 });
  const virtualColumns = (table?.columns.length ?? 0) > 12
    ? columnVirtualizer.getVirtualItems().map(item => item.index)
    : Array.from({ length: table?.columns.length ?? 0 }, (_, index) => index);

  const accept = useCallback((next: DatasetDocument) => {
    setDataset(next); setTable(next.data); tableRef.current = next.data; savedTable.current = next.data; etagRef.current = next.eTag;
    setDirty(false); setConflict(false); setError(""); setNotice(""); history.current = []; future.current = []; setUndoReady(false); setRedoReady(false); pendingSave.current = null;
  }, []);
  const refresh = useCallback(async () => {
    setLoading(true); setError("");
    try { accept(await loadDataset(datasetId)); }
    catch (reason) {
      const status = reason && typeof reason === "object" && "status" in reason ? Number(reason.status) : 0;
      if (status === 401) router.replace(`/login?returnTo=${encodeURIComponent(window.location.pathname)}`);
      else setError(reason instanceof Error ? reason.message : "بارگیری انجام نشد.");
    } finally { setLoading(false); }
  }, [accept, datasetId, router]);
  useEffect(() => { void refresh(); }, [refresh]);

  function change(next: DatasetTable) {
    const current = tableRef.current;
    if (!current) return;
    history.current.push(current); if (history.current.length > 100) history.current.shift();
    future.current = []; setUndoReady(true); setRedoReady(false); setTable(next); tableRef.current = next; setDirty(true); setError(""); setNotice(""); pendingSave.current = null;
  }

  function undo() {
    const previous = history.current.pop(); const current = tableRef.current;
    if (!previous || !current) return;
    future.current.push(current); setTable(previous); tableRef.current = previous; setDirty(true); setUndoReady(history.current.length > 0); setRedoReady(true); pendingSave.current = null;
  }
  function redo() {
    const next = future.current.pop(); const current = tableRef.current;
    if (!next || !current) return;
    history.current.push(current); setTable(next); tableRef.current = next; setDirty(true); setUndoReady(history.current.length > 0); setRedoReady(future.current.length > 0); pendingSave.current = null;
  }

  const persist = useCallback(async () => {
    const snapshot = tableRef.current;
    if (!snapshot || snapshot === savedTable.current || conflict || inFlight.current || deleteIntent.current) return false;
    const work = pendingSave.current?.data === snapshot ? pendingSave.current : { id: crypto.randomUUID(), data: snapshot };
    pendingSave.current = work; inFlight.current = true; setSaving(true); setError("");
    try {
      const result = await saveDataset(datasetId, work.data, etagRef.current, work.id);
      etagRef.current = result.eTag;
      savedTable.current = work.data;
      if (tableRef.current === work.data) { setDirty(false); setNotice("همهٔ تغییرها ذخیره شد."); }
      pendingSave.current = null;
      return tableRef.current === work.data;
    } catch (reason) {
      const status = reason && typeof reason === "object" && "status" in reason ? Number(reason.status) : 0;
      if (status === 412) { setConflict(true); setError("نسخهٔ ذخیره‌شده در جای دیگری تغییر کرده است. نسخهٔ تازه را بارگیری کنید یا تغییرهای خود را کپی کنید."); }
      else setError(reason instanceof Error ? reason.message : "ذخیره انجام نشد. تغییرها در این صفحه نگه داشته شده‌اند.");
      return false;
    } finally { inFlight.current = false; setSaving(false); }
  }, [conflict, datasetId]);

  const leaveGuard = useLeaveGuard(
    () => !deleted.current && tableRef.current !== savedTable.current,
    async () => {
      while (inFlight.current) await new Promise(resolve => window.setTimeout(resolve, 50));
      while (tableRef.current !== savedTable.current) {
        if (!await persist()) return false;
      }
      return true;
    },
  );

  useEffect(() => {
    if (!dirty || conflict || confirmDelete) return;
    const timeout = window.setTimeout(() => { void persist(); }, 1800);
    return () => window.clearTimeout(timeout);
  }, [dirty, conflict, confirmDelete, persist, table]);

  async function remove() {
    if (!dataset || deleting) return;
    setDeleting(true); setDeleteError("");
    try {
      while (inFlight.current) await new Promise(resolve => window.setTimeout(resolve, 50));
      await deleteDataset(dataset.id, etagRef.current);
      deleted.current = true; router.replace("/workspace/datasets");
    } catch (reason) {
      setDeleteError(reason instanceof Error ? reason.message : "حذف مجموعه‌داده انجام نشد.");
      if (reason instanceof DatasetApiError && reason.status === 412) setConflict(true);
    } finally { setDeleting(false); }
  }

  function focusCell(row: number, column: number) {
    const safeRow = Math.max(0, Math.min((table?.rows.length ?? 1) - 1, row));
    const safeColumn = Math.max(0, Math.min((table?.columns.length ?? 1) - 1, column));
    const input = gridScroll.current?.querySelector<HTMLInputElement>(`input[data-cell="${safeRow}:${safeColumn}"]`);
    if (input) { input.focus(); return; }
    pendingFocus.current = { row: safeRow, column: safeColumn };
    virtualizer.scrollToIndex(safeRow, { align: "auto" });
    if ((table?.columns.length ?? 0) > 12) columnVirtualizer.scrollToIndex(safeColumn, { align: "auto" });
  }

  useEffect(() => {
    const target = pendingFocus.current;
    if (!target) return;
    const input = gridScroll.current?.querySelector<HTMLInputElement>(`input[data-cell="${target.row}:${target.column}"]`);
    if (input) { pendingFocus.current = null; input.focus(); }
    else if (table && target.row < table.rows.length) {
      virtualizer.scrollToIndex(target.row, { align: "auto" });
      if (table.columns.length > 12) columnVirtualizer.scrollToIndex(target.column, { align: "auto" });
    }
  });

  function paste(event: ClipboardEvent<HTMLInputElement>, location: CellLocation) {
    const pasted = parseClipboardTable(event.clipboardData.getData("text/plain"));
    if (pasted.length === 1 && pasted[0].length === 1) return;
    event.preventDefault();
    const next = table && pasteRectangle(table, location.row, location.column, pasted);
    if (!next) { setError(`این چسباندن از سقف ${new Intl.NumberFormat("fa-IR").format(maxDatasetRows)} ردیف یا ${new Intl.NumberFormat("fa-IR").format(maxDatasetColumns)} ستون عبور می‌کند.`); return; }
    change(next);
  }

  function navigate(event: KeyboardEvent<HTMLInputElement>, location: CellLocation) {
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "z") { event.preventDefault(); if (event.shiftKey) redo(); else undo(); return; }
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "y") { event.preventDefault(); redo(); return; }
    if (event.key === "Enter" && table && location.row === table.rows.length - 1) {
      event.preventDefault();
      if (table.rows.length >= maxDatasetRows) { setError("سقف ۵۰۰ ردیف تکمیل شده است."); return; }
      pendingFocus.current = { row: table.rows.length, column: location.column };
      change({ ...table, rows: [...table.rows, Array(table.columns.length).fill("")] }); return;
    }
    if (event.key === "ArrowDown" || event.key === "Enter") { event.preventDefault(); focusCell(location.row + 1, location.column); }
    else if (event.key === "ArrowUp") { event.preventDefault(); focusCell(location.row - 1, location.column); }
    else if (event.key === "ArrowLeft" && event.currentTarget.selectionStart === event.currentTarget.value.length) { event.preventDefault(); focusCell(location.row, location.column + 1); }
    else if (event.key === "ArrowRight" && event.currentTarget.selectionStart === 0) { event.preventDefault(); focusCell(location.row, location.column - 1); }
  }

  const templateColumns = useMemo(() => `48px repeat(${table?.columns.length ?? 1}, minmax(160px, 1fr)) 52px`, [table?.columns.length]);
  const countText = (value: number) => new Intl.NumberFormat("fa-IR").format(value);
  function pasteIntoEmpty(event: React.FormEvent) {
    event.preventDefault();
    if (!table || !pasteText.trim()) return;
    const parsed = parseClipboardTable(pasteText);
    const headers = pasteHeaders ? parsed.shift() : undefined;
    const width = Math.max(headers?.length ?? 0, ...parsed.map(row => row.length));
    if (!parsed.length || width > maxDatasetColumns || parsed.length > maxDatasetRows || parsed.some(row => row.some(cell => cell.length > 1000))) {
      setError("داده‌ها باید حداکثر ۵۰۰ ردیف و ۱۰۰ ستون داشته باشند و هر خانه حداکثر ۱۰۰۰ نویسه باشد."); return;
    }
    const columns = headers ? Array.from({ length: width }, (_, index) => ({ ...(table.columns[index] ?? createColumn("", index)), header: headers[index]?.trim() ?? "" })) : table.columns.slice();
    while (columns.length < width) columns.push(createColumn("", columns.length));
    if (headerIssues(columns).length) { setError("نام ستون‌های ردیف نخست باید یکتا و غیرخالی باشد."); return; }
    const rows = parsed.map(row => Array.from({ length: columns.length }, (_, index) => row[index] ?? ""));
    change({ ...table, columns, rows }); setPasteText("");
    pendingFocus.current = { row: 0, column: 0 };
  }
  async function rename() {
    const name = window.prompt("نام مجموعه‌داده", dataset?.name)?.trim();
    if (!dataset || !name || name === dataset.name) return;
    setError(""); setNotice("");
    try {
      const updated = await renameDataset(dataset.id, name, etagRef.current);
      setDataset(current => current ? { ...current, name: updated.name, eTag: updated.eTag, version: updated.version, updatedAt: updated.updatedAt } : current);
      etagRef.current = updated.eTag;
      setNotice("نام مجموعه‌داده تغییر کرد.");
    } catch (reason) {
      const status = reason && typeof reason === "object" && "status" in reason ? Number(reason.status) : 0;
      if (status === 412) setConflict(true);
      setError(reason instanceof Error ? reason.message : "تغییر نام انجام نشد.");
    }
  }
  async function copyDraftForRecovery() {
    if (!table) return;
    try { await navigator.clipboard.writeText(JSON.stringify(table)); setNotice("نسخهٔ بازیابی در کلیپ‌بورد کپی شد."); }
    catch { setError("دسترسی به کلیپ‌بورد ممکن نشد. همهٔ خانه‌ها را انتخاب و کپی کنید."); }
  }
  if (loading) return <WorkspaceFrame active="datasets"><p role="status" className="muted">در حال بارگیری مجموعه‌داده…</p></WorkspaceFrame>;
  if (!table || !dataset) return <WorkspaceFrame active="datasets"><Notice error>{error || "مجموعه‌داده پیدا نشد."}</Notice><Link className="button" href="/workspace/datasets">بازگشت به فهرست</Link></WorkspaceFrame>;

  return <WorkspaceFrame active="datasets">
    {leaveGuard}
    <div className="workspace-heading"><div><Link className="quiet-link" href={returnDocumentId
      ? `/workspace/generation?documentId=${encodeURIComponent(returnDocumentId)}&datasetId=${encodeURIComponent(datasetId)}${returnRows === null ? "" : `&rows=${encodeURIComponent(returnRows)}`}`
      : "/workspace/datasets"}>{returnDocumentId ? "بازگشت به تولید" : "← مجموعه‌داده‌ها"}</Link>
      <div className="page-heading"><div><div className="dataset-title">
        <DatasetIconButton icon="edit" label="تغییر نام" disabled={dirty || saving} onClick={() => void rename()} /><h1>{dataset.name}</h1>
      </div><p>{`نسخهٔ ${countText(Number(dataset.version))} · ${countText(table.rows.length)} ردیف · ${countText(table.columns.length)} ستون`}</p></div></div>
    </div><div className="dataset-editor-actions">
      <DatasetIconButton icon="undo" label="واگرد" disabled={!undoReady} onClick={undo} /><DatasetIconButton icon="redo" label="ازنو" disabled={!redoReady} onClick={redo} />
      <button className="button primary" type="button" disabled={saving || !dirty || conflict} onClick={() => void persist()}>{saving ? "در حال ذخیره…" : dirty ? "ذخیرهٔ تغییرها" : "ذخیره شد"}</button>
      <button className="button danger-outline" type="button" onClick={() => { deleteIntent.current = true; setDeleteError(""); setConfirmDelete(true); }}>حذف مجموعه‌داده</button>
    </div></div>
    {confirmDelete && <DatasetDeleteDialog name={dataset.name} busy={deleting} error={deleteError} dirty={dirty}
      onCancel={() => { deleteIntent.current = false; setConfirmDelete(false); }} onConfirm={() => void remove()} />}
    {error && <Notice error>{error}</Notice>}{notice && <Notice>{notice}</Notice>}
    {conflict && <div className="dataset-conflict"><p>نسخهٔ سرور تغییر کرده است. نسخهٔ تازه تغییرهای ذخیره‌نشده را جایگزین می‌کند؛ ابتدا نسخهٔ بازیابی را کپی کنید.</p><div className="dataset-editor-actions"><button className="button" type="button" onClick={() => void copyDraftForRecovery()}>کپی نسخهٔ بازیابی</button><button className="button" type="button" onClick={() => void refresh()}>بارگیری نسخهٔ تازه</button></div></div>}
    <section className="dataset-toolbar" aria-label="ابزارهای جدول">
      <span className="muted">برای چسباندن، یک محدودهٔ سلولی را از صفحه‌گسترده کپی کنید.</span>
      <span className={`save-indicator${dirty ? " pending" : ""}`} role="status">{saving ? "در حال ذخیرهٔ خودکار…" : dirty ? "تغییر ذخیره‌نشده" : "ذخیره شده"}</span>
    </section>
    <div className="dataset-grid" role="grid" aria-label={`جدول ${dataset.name}`}>
      <div ref={gridScroll} className="dataset-grid-scroll" role="rowgroup">
        <div className="dataset-grid-content" style={{ width: `max(100%, ${48 + table.columns.length * 160 + 52}px)` }}>
        <div className="dataset-grid-head" style={{ gridTemplateColumns: templateColumns }}>
          <span className="grid-index-head" style={{ gridColumn: 1 }}>ردیف</span>
          {virtualColumns.map(columnIndex => { const column = table.columns[columnIndex]; return <label key={column.id} data-column={columnIndex} style={{ gridColumn: columnIndex + 2 }} className={`grid-column-head${activeCell?.column === columnIndex ? " grid-active" : ""}`}><span>ستون {countText(columnIndex + 1)}</span><input aria-label={`سرستون ${countText(columnIndex + 1)}`} onFocus={() => setActiveCell({ row: -1, column: columnIndex })} value={column.header} onChange={event => change({ ...table, columns: table.columns.map((item, index) => index === columnIndex ? { ...item, header: event.target.value } : item) })} /><button type="button" aria-label={`حذف ستون ${column.header}`} disabled={table.columns.length <= 1} onClick={() => change({ ...table, columns: table.columns.filter((_, index) => index !== columnIndex), rows: table.rows.map(row => row.filter((_, index) => index !== columnIndex)) })}>×</button></label>; })}
          <button style={{ gridColumn: table.columns.length + 2 }} className="grid-add-button" type="button" aria-label="افزودن ستون" title="افزودن ستون" disabled={table.columns.length >= maxDatasetColumns} onClick={() => change({ ...table, columns: [...table.columns, createColumn("", table.columns.length)], rows: table.rows.map(row => [...row, ""]) })}><EditorIcon name="plus" /></button>
        </div>
        <div style={{ height: virtualizer.getTotalSize(), position: "relative", width: "100%" }}>
          {virtualizer.getVirtualItems().map(virtualRow => {
            const rowIndex = virtualRow.index;
            const row = table.rows[rowIndex];
            return <div role="row" className="dataset-grid-row" key={rowIndex} style={{ gridTemplateColumns: templateColumns, transform: `translateY(${virtualRow.start}px)` }}>
              <span style={{ gridColumn: 1 }} className={`grid-row-number${activeCell?.row === rowIndex ? " grid-active" : ""}`}>{countText(rowIndex + 1)}</span>
              {virtualColumns.map(columnIndex => { const column = table.columns[columnIndex]; return <input key={column.id} style={{ gridColumn: columnIndex + 2 }} data-cell={`${rowIndex}:${columnIndex}`} aria-label={`ردیف ${countText(rowIndex + 1)}، ${column.header}`} onFocus={() => setActiveCell({ row: rowIndex, column: columnIndex })} value={row[columnIndex] ?? ""} onPaste={event => paste(event, { row: rowIndex, column: columnIndex })} onKeyDown={event => navigate(event, { row: rowIndex, column: columnIndex })} onChange={event => { const rows = table.rows.map((cells, index) => index === rowIndex ? cells.map((value, cellIndex) => cellIndex === columnIndex ? event.target.value : value) : cells); change({ ...table, rows }); }} />; })}
              <button style={{ gridColumn: table.columns.length + 2 }} type="button" className="grid-delete-row" aria-label={`حذف ردیف ${countText(rowIndex + 1)}`} onClick={() => change({ ...table, rows: table.rows.filter((_, index) => index !== rowIndex) })}>×</button>
            </div>;
          })}
        </div>
        {table.rows.length === 0 && <form className="dataset-grid-empty stack-form" onSubmit={pasteIntoEmpty}>
          <p>هنوز ردیفی ندارید. داده‌های صفحه‌گسترده را اینجا بچسبانید یا ردیف اضافه کنید.</p>
          <label>داده‌های چسباندنی<textarea value={pasteText} onChange={event => setPasteText(event.target.value)} rows={3} /></label>
          <label className="generation-confirm"><input type="checkbox" checked={pasteHeaders} onChange={event => setPasteHeaders(event.target.checked)} />ردیف نخست نام ستون‌هاست و جایگزین سرستون‌ها می‌شود</label>
          <button type="submit" className="button" disabled={!pasteText.trim()}>چسباندن در جدول</button>
        </form>}
        <div className="dataset-grid-add-row"><button className="button" type="button" disabled={table.rows.length >= maxDatasetRows} onClick={() => {
          pendingFocus.current = { row: table.rows.length, column: 0 };
          change({ ...table, rows: [...table.rows, Array(table.columns.length).fill("")] });
        }}><EditorIcon name="plus" /> افزودن ردیف</button></div>
        </div>
      </div>
    </div>
    <div className="dataset-footer"><span>{countText(table.rows.length)} ردیف از حداکثر {countText(maxDatasetRows)}</span><span>{countText(table.columns.length)} ستون از حداکثر {countText(maxDatasetColumns)}</span><span>{dirty ? "ذخیرهٔ خودکار فعال است" : "تمام تغییرها ذخیره شده‌اند"}</span></div>
  </WorkspaceFrame>;
}

function DatasetIconButton({ icon, label, disabled, onClick }: { icon: EditorIconName; label: string; disabled: boolean; onClick: () => void }) {
  return <button className="dataset-icon-button" type="button" aria-label={label} title={label} disabled={disabled} onClick={onClick}><EditorIcon name={icon} /></button>;
}
