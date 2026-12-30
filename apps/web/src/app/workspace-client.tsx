"use client";
import { ValidatedForm } from "./validated-form";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { type FormEvent, type MouseEvent, type ReactNode, useCallback, useEffect, useMemo, useRef, useState } from "react";
import { csrfFetch } from "../api/csrf";
import { DocumentApiError, loadDocument, renameDocument, saveDocumentRevision, type DocumentDesign } from "../api/documents";
import { redoTransaction, reopenEditorState, transactDocument, undoTransaction, updateEditorSession, type EditorState } from "./editor/editor-state";
import { createAssetElement, createElement } from "./editor/element-factory";
import { EditorCanvas } from "./editor/editor-canvas";
import { TextProperties } from "./editor/text-properties";
import { VariableEditor } from "./editor/variable-editor";
import { EditorIcon, IconButton } from "./editor/editor-icon";
import { DocumentPreview } from "./editor/document-preview";
import { DocumentThumbnail } from "./document-thumbnail";
import { TemplateMarketplace } from "./template-marketplace";
import { ColorField } from "./editor/color-field";
import { SliderField } from "./editor/slider-field";
import { referencedVariableIds, replaceVariableInElements, resolveVariablePreview, validateVariableKey } from "./editor/variable-editing";
import { deleteElements, duplicateElementsInTree, findElement, groupElementsInTree, moveLayerRelative, reorderLayer, ungroupElementInTree, updateElementInTree, type DuplicateResult, type GroupResult, type LayerOperation } from "./editor/layer-tree";
import { validateEditorDocument } from "./editor/editor-validation";
import { editorShortcut, isEditableShortcutTarget } from "./editor/editor-shortcuts";
import { alignSelection, distributeSiblings, rotateAroundCenter, snapTranslation, translateMatrix, unionBounds, worldBounds, zoomAtPoint, type Alignment, type SnapTarget } from "./editor/geometry";
import type { Element, Variable } from "../../../../packages/document-schema/src/generated/document-v1";
import editorStyles from "./editor/editor.module.css";
import { Brand, Heading, Notice, PrimaryButton, WorkspaceFrame } from "./components";
import { requestLeave, useLeaveGuard } from "./leave-guard";
import { displayDimension, parseDimension, unitFactor, type PageUnit } from "./page-dimensions";

type DocumentSummary = { id: string; title: string; currentRevisionId: string; version: number; updatedAt: string; eTag: string };
type DocumentList = { items: DocumentSummary[]; nextCursor: string | null };

function roundField(value: number) { return Math.round(value * 100) / 100; }
function changedField(input: HTMLInputElement): number | null {
  if (!input.value || input.value === input.defaultValue || !Number.isFinite(input.valueAsNumber)) return null;
  const value = roundField(input.valueAsNumber);
  input.value = String(value);
  return value;
}

async function getDocuments(search = "", cursor?: string): Promise<DocumentList> {
  const query = new URLSearchParams({ limit: "20" });
  if (search.trim()) query.set("search", search.trim());
  if (cursor) query.set("cursor", cursor);
  const response = await fetch(`/api/v1/documents?${query}`, { credentials: "include", cache: "no-store" });
  if (response.status === 401 || response.status === 403) { window.location.assign(`/login?returnTo=${encodeURIComponent(window.location.pathname + window.location.search)}`); throw new Error("redirecting"); }
  if (!response.ok) throw new Error("فهرست سندها بارگیری نشد. دوباره تلاش کنید.");
  return await response.json() as DocumentList;
}

async function mutate(url: string, method: string, body?: unknown, eTag?: string) {
  const headers = new Headers({ "Content-Type": "application/json" });
  if (eTag) headers.set("If-Match", eTag);
  const response = await csrfFetch(url, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
  if (!response.ok) {
    if (response.status === 412) throw new Error("این سند در نشست دیگری تغییر کرده است. فهرست را تازه کنید و دوباره بررسی کنید.");
    if (response.status === 404) throw new Error("سند دیگر در دسترس نیست.");
    throw new Error("عملیات انجام نشد. دوباره تلاش کنید.");
  }
  return response.status === 204 ? undefined : await response.json();
}

const dateFormatter = new Intl.DateTimeFormat("fa-IR", { dateStyle: "medium" });

export function WorkspacePage() {
  const [items, setItems] = useState<DocumentSummary[]>([]);
  const [cursor, setCursor] = useState<string | null>(null);
  const [search, setSearch] = useState("");
  const [appliedSearch, setAppliedSearch] = useState("");
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [pending, setPending] = useState<string | null>(null);
  const [confirmDelete, setConfirmDelete] = useState<DocumentSummary | null>(null);
  const [openMenuId, setOpenMenuId] = useState<string | null>(null);
  const menuRef = useRef<HTMLDivElement>(null);
  const menuTriggerRef = useRef<HTMLButtonElement>(null);
  useEffect(() => {
    if (!openMenuId) return;
    function dismissOutside(event: Event) {
      if (event.target instanceof Node && !menuRef.current?.contains(event.target)) setOpenMenuId(null);
    }
    function dismissOnEscape(event: KeyboardEvent) {
      if (event.key !== "Escape") return;
      event.preventDefault(); menuTriggerRef.current?.focus(); setOpenMenuId(null);
    }
    document.addEventListener("pointerdown", dismissOutside, true);
    document.addEventListener("focusin", dismissOutside);
    document.addEventListener("keydown", dismissOnEscape);
    return () => {
      document.removeEventListener("pointerdown", dismissOutside, true);
      document.removeEventListener("focusin", dismissOutside);
      document.removeEventListener("keydown", dismissOnEscape);
    };
  }, [openMenuId]);
  async function load(query = appliedSearch, next?: string, append = false) {
    setLoading(true); setError(""); setOpenMenuId(null);
    try { const page = await getDocuments(query, next); setItems(current => append ? [...current, ...page.items] : page.items); setCursor(page.nextCursor); }
    catch (reason) { if (!(reason instanceof Error && reason.message === "redirecting")) setError(reason instanceof Error ? reason.message : "بارگیری انجام نشد."); }
    finally { setLoading(false); }
  }
  useEffect(() => { void load(""); }, []);

  async function duplicate(doc: DocumentSummary) {
    setPending(doc.id); setError("");
    try { await mutate(`/api/v1/documents/${doc.id}/duplicate`, "POST", { title: `${doc.title} ـ رونوشت`, sourceRevisionId: doc.currentRevisionId }); setNotice("یک رونوشت از سند ساخته شد."); await load(); }
    catch (reason) { setError(reason instanceof Error ? reason.message : "تکثیر سند انجام نشد."); }
    finally { setPending(null); }
  }
  async function remove() {
    if (!confirmDelete) return;
    const doc = confirmDelete; setPending(doc.id); setError("");
    try { await mutate(`/api/v1/documents/${doc.id}`, "DELETE", undefined, doc.eTag); setConfirmDelete(null); setNotice("سند از فضای کار حذف شد. نسخه‌های نگهداری‌شده ممکن است در تاریخچهٔ پردازش باقی بمانند."); await load(); }
    catch (reason) { setError(reason instanceof Error ? reason.message : "حذف سند انجام نشد."); }
    finally { setPending(null); }
  }
  const emptyMessage = appliedSearch ? "سندی با این عنوان پیدا نشد." : "هنوز سندی ندارید.";

  return <WorkspaceFrame>
    <TemplateMarketplace />
    <section className={`recent-section${!loading && !error && items.length === 0 ? " is-empty" : ""}`} aria-labelledby="recent-title">
      <div className="gallery-heading recent-heading">
        <h2 id="recent-title">سندهای اخیر</h2>
        <ValidatedForm className="search-row" onSubmit={event => { event.preventDefault(); setAppliedSearch(search); void load(search); }}>
          <label className="search-box"><span aria-hidden="true">⌕</span><input aria-label="جست‌وجوی عنوان سند" placeholder="جست‌وجوی عنوان سند" value={search} onChange={event => setSearch(event.target.value)} /></label>
          <button className="button" type="submit">جست‌وجو</button>
          {appliedSearch && <button className="text-button" type="button" onClick={() => { setSearch(""); setAppliedSearch(""); void load(""); }}>پاک‌کردن</button>}
        </ValidatedForm>
      </div>
    {error && <Notice error>{error}</Notice>}{notice && <Notice>{notice}</Notice>}
    {loading && <p className="muted" role="status">در حال بارگیری سندها…</p>}
    {!loading && !error && items.length === 0 && <p className="gallery-empty">{emptyMessage}</p>}
    {!!items.length && <div className="document-gallery">{items.map(doc => <article className="gallery-card" key={doc.id}>
      <Link className="gallery-open" href={`/workspace/generation?documentId=${encodeURIComponent(doc.id)}`} aria-label={`باز کردن ${doc.title}`}><DocumentThumbnail id={doc.id} /></Link>
      <div className="gallery-card-info">
      <Link className="gallery-card-title" href={`/workspace/generation?documentId=${encodeURIComponent(doc.id)}`}>{doc.title}</Link>
        <div className="gallery-card-bottom"><time dateTime={doc.updatedAt}>{dateFormatter.format(new Date(doc.updatedAt))}</time>
          <div className="gallery-menu" ref={openMenuId === doc.id ? menuRef : undefined}>
            <button className="gallery-menu-trigger" type="button" ref={openMenuId === doc.id ? menuTriggerRef : undefined}
              aria-label={`عملیات ${doc.title}`} title="عملیات سند" aria-expanded={openMenuId === doc.id}
              aria-controls={openMenuId === doc.id ? `document-menu-${doc.id}` : undefined}
              onClick={() => setOpenMenuId(current => current === doc.id ? null : doc.id)}>⋮</button>
            {openMenuId === doc.id && <div className="gallery-menu-items" id={`document-menu-${doc.id}`}>
              <Link href={`/workspace/documents/${encodeURIComponent(doc.id)}/edit`} onClick={() => setOpenMenuId(null)}>ویرایش</Link>
              <button type="button" disabled={pending === doc.id} onClick={() => { setOpenMenuId(null); void duplicate(doc); }}>تکثیر</button>
              <button type="button" className="danger-text" disabled={pending === doc.id} onClick={() => { setOpenMenuId(null); setConfirmDelete(doc); }}>حذف</button>
            </div>}
          </div>
        </div>
      </div>
    </article>)}</div>}
    {cursor && <div className="load-more"><PrimaryButton type="button" disabled={loading} onClick={() => void load(appliedSearch, cursor, true)}>نمایش سندهای بیشتر</PrimaryButton></div>}
    {confirmDelete && <div className="dialog-backdrop" role="presentation"><section className="confirm-dialog" role="dialog" aria-modal="true" aria-labelledby="delete-title"><h2 id="delete-title">حذف سند؟</h2><p>«{confirmDelete.title}» از فضای کار شما برداشته می‌شود. نسخه‌ای که پردازش‌های قبلی استفاده کرده‌اند ممکن است در تاریخچه باقی بماند.</p><div className="actions"><button className="button" type="button" onClick={() => setConfirmDelete(null)}>انصراف</button><button className="button danger" type="button" disabled={pending === confirmDelete.id} onClick={() => void remove()}>{pending === confirmDelete.id ? "در حال حذف…" : "حذف سند"}</button></div></section></div>}
    </section>
  </WorkspaceFrame>;
}

export function NewDocumentPage() {
  const [preset, setPreset] = useState("a4-portrait");
  const [width, setWidth] = useState("210");
  const [height, setHeight] = useState("297");
  const [unit, setUnit] = useState<PageUnit>("mm");
  const physical = useRef<{ width: number | null; height: number | null }>({ width: 210, height: 297 });
  const [dimensionErrors, setDimensionErrors] = useState({ width: false, height: false });
  const [title, setTitle] = useState("");
  const [background, setBackground] = useState("#ffffff");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const router = useRouter();
  function choosePreset(value: string) {
    setPreset(value);
    const sizes: Record<string, [string, string]> = { "a4-portrait": ["210", "297"], "a4-landscape": ["297", "210"], "a5-portrait": ["148", "210"], "a5-landscape": ["210", "148"] };
    if (sizes[value]) { setUnit("mm"); setWidth(sizes[value][0]); setHeight(sizes[value][1]);
      physical.current = { width: Number(sizes[value][0]), height: Number(sizes[value][1]) }; setDimensionErrors({ width: false, height: false }); }
  }
  function changeDimension(field: "width" | "height", value: string) {
    setPreset("custom"); (field === "width" ? setWidth : setHeight)(value);
    const parsed = parseDimension(value);
    physical.current[field] = parsed === null ? null : parsed * unitFactor[unit];
    const mm = physical.current[field];
    setDimensionErrors(current => ({ ...current, [field]: mm === null || mm < 10 || mm > 2000 }));
  }
  function changeUnit(next: PageUnit) {
    setWidth(displayDimension(physical.current.width, next)); setHeight(displayDimension(physical.current.height, next)); setUnit(next);
  }
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); setError("");
    const { width: widthMm, height: heightMm } = physical.current;
    const invalid = (mm: number | null) => mm === null || mm < 10 || mm > 2000;
    setDimensionErrors({ width: invalid(widthMm), height: invalid(heightMm) });
    if (widthMm === null || heightMm === null || invalid(widthMm) || invalid(heightMm)) return;
    setBusy(true);
    try {
      const response = await csrfFetch("/api/v1/documents", { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ title: title.trim(), widthMm, heightMm, backgroundColor: background }) });
      if (response.status === 401) { router.replace(`/login?returnTo=${encodeURIComponent(window.location.pathname)}`); return; }
      if (!response.ok) throw new Error(response.status === 413 ? "فضای ذخیره‌سازی کافی نیست." : "ساخت سند انجام نشد. عنوان و اندازه‌ها را بررسی کنید.");
      const document = await response.json() as { id: string };
      router.push(window.matchMedia("(max-width: 1000px)").matches ? "/workspace" : `/workspace/documents/${document.id}/edit`);
    } catch (reason) { setError(reason instanceof Error ? reason.message : "ساخت سند انجام نشد."); }
    finally { setBusy(false); }
  }
  return <WorkspaceFrame><div className="workspace-heading"><Heading title="سند خالی جدید" description="اندازه و پس‌زمینهٔ صفحه را پیش از ورود به ویرایشگر انتخاب کنید." /></div>
    <div className="narrow-only setup-card"><p>ویرایشگر به نمایشگر بزرگ‌تر از ۱۰۰۰ پیکسل نیاز دارد. می‌توانید سند را برای ویرایش روی رایانه ذخیره کنید.</p>
      <div className="actions"><Link className="button" href="/workspace">بازگشت به سندها</Link><Link className="button" href="/workspace/datasets">مجموعه‌داده‌ها</Link><Link className="button" href="/workspace/batches">دریافت‌ها</Link></div></div>
    {error && <Notice error>{error}</Notice>}
    <ValidatedForm className="setup-card stack-form" onSubmit={submit}><label>عنوان سند<input name="title" required maxLength={200} value={title} onChange={event => setTitle(event.target.value)} placeholder="مثلاً گواهی حضور" /></label>
      <label>اندازهٔ صفحه<select value={preset} onChange={event => choosePreset(event.target.value)}><option value="a4-portrait">A4 عمودی</option><option value="a4-landscape">A4 افقی</option><option value="a5-portrait">A5 عمودی</option><option value="a5-landscape">A5 افقی</option><option value="custom">اندازهٔ دلخواه</option></select></label>
      <div className="dimension-grid">{([ ["width", "عرض", width], ["height", "ارتفاع", height] ] as const).map(([field, label, value]) => <label key={field}>{label}<input aria-label={label} type="text" inputMode="decimal" required value={value} aria-invalid={dimensionErrors[field]} aria-describedby={dimensionErrors[field] ? `${field}-limit` : undefined} onChange={event => changeDimension(field, event.target.value)} />
        {dimensionErrors[field] && <small id={`${field}-limit`} role="alert">مقدار باید بین {displayDimension(10, unit)} و {displayDimension(2000, unit)} در واحد انتخاب‌شده باشد.</small>}</label>)}
        <label>واحد<select value={unit} onChange={event => changeUnit(event.target.value as PageUnit)}><option value="mm">میلی‌متر</option><option value="cm">سانتی‌متر</option><option value="in">اینچ</option></select></label></div>
      <label className="color-field">پس‌زمینهٔ صفحه<input type="color" value={background} onChange={event => setBackground(event.target.value)} /><span>{background.toUpperCase()}</span></label>
      <div className="form-actions"><Link className="button" href="/workspace">انصراف</Link><span className="wide-only"><PrimaryButton disabled={busy}>{busy ? "در حال ساخت…" : "ساخت و ورود به ویرایشگر"}</PrimaryButton></span><span className="narrow-only"><PrimaryButton disabled={busy}>{busy ? "در حال ساخت…" : "ذخیره برای ویرایش روی رایانه"}</PrimaryButton></span></div>
    </ValidatedForm>
  </WorkspaceFrame>;
}

export function AccountPage() {
  const [ready, setReady] = useState(false);
  const [error, setError] = useState("");
  const [profile, setProfile] = useState<{ email: string; displayName: string; emailConfirmed: boolean } | null>(null);
  const [notice, setNotice] = useState("");
  const [busy, setBusy] = useState(false);
  useEffect(() => { fetch("/api/v1/account", { credentials: "include", cache: "no-store" }).then(async response => { if (response.status === 401 || response.status === 403) window.location.replace(`/login?returnTo=${encodeURIComponent(window.location.pathname)}`); else if (!response.ok) setError("وضعیت حساب دریافت نشد."); else { setProfile(await response.json()); setReady(true); } }).catch(() => setError("اتصال به سرویس حساب برقرار نشد.")); }, []);
  async function submit(event: FormEvent<HTMLFormElement>, path = "", method = "PUT") {
    event.preventDefault(); setBusy(true); setError(""); setNotice("");
    const form = event.currentTarget;
    const data = new FormData(form);
    const body = path === "/password" ? { currentPassword: data.get("currentPassword"), newPassword: data.get("newPassword") } : path === "" ? { displayName: data.get("displayName") } : { password: data.get("deletePassword") };
    try {
      const route = path === "/delete" ? "" : path;
      const response = await csrfFetch(`/api/v1/account${route}`, { method, headers: { "Content-Type": "application/json" }, body: JSON.stringify(body) });
      if (response.status === 401) { window.location.replace(`/login?returnTo=${encodeURIComponent(window.location.pathname)}`); return; }
      if (!response.ok) throw new Error(path === "" ? "تغییر نام حساب ذخیره نشد." : path === "/password" ? "گذرواژهٔ فعلی معتبر نیست یا گذرواژهٔ تازه شرایط لازم را ندارد." : "درخواست حذف انجام نشد. گذرواژه را بررسی کنید.");
      if (path === "/password") { form.reset(); setNotice("گذرواژه با موفقیت تغییر کرد."); }
      else if (path === "/delete") { setNotice("درخواست حذف ثبت شد و دسترسی حساب غیرفعال شد. پاک‌سازی پس از دورهٔ نگهداری انجام می‌شود."); setTimeout(() => window.location.replace("/login"), 1800); }
      else { setProfile(await response.json()); setNotice("نام نمایشی ذخیره شد."); }
    } catch (reason) { setError(reason instanceof Error ? reason.message : "درخواست انجام نشد."); }
    finally { setBusy(false); }
  }
  return <WorkspaceFrame active="account"><Heading title="حساب کاربری" description="اطلاعات ورود و نگهداری حساب شخصی" />{error && <Notice error>{error}</Notice>}{notice && <Notice>{notice}</Notice>}{!ready && !error && <p role="status">در حال بررسی حساب…</p>}{ready && profile && <div className="account-settings stack-form"><section className="setup-card"><h2>اطلاعات حساب</h2><p>{profile.email} · {profile.emailConfirmed ? "ایمیل تأیید شده" : "ایمیل تأیید نشده"}</p><ValidatedForm className="stack-form" onSubmit={event => void submit(event)}><label>نام نمایشی<input name="displayName" required maxLength={100} defaultValue={profile.displayName} /></label><PrimaryButton disabled={busy}>{busy ? "در حال ذخیره…" : "ذخیرهٔ نام"}</PrimaryButton></ValidatedForm></section><section className="setup-card"><h2>تغییر گذرواژه</h2><ValidatedForm className="stack-form" onSubmit={event => void submit(event, "/password", "POST")}><label>گذرواژهٔ فعلی<input name="currentPassword" type="password" required minLength={12} maxLength={128} autoComplete="current-password" /></label><label>گذرواژهٔ تازه<input name="newPassword" type="password" required minLength={12} maxLength={128} autoComplete="new-password" /></label><PrimaryButton disabled={busy}>{busy ? "در حال ذخیره…" : "تغییر گذرواژه"}</PrimaryButton></ValidatedForm></section><section className="setup-card danger-zone"><h2>حذف حساب</h2><p>برای ثبت درخواست حذف، گذرواژه را دوباره وارد کنید. دسترسی حساب فوراً غیرفعال و پاک‌سازی پس از دورهٔ نگهداری اجرا می‌شود.</p><ValidatedForm className="stack-form" onSubmit={event => { if (window.confirm("پس از ثبت، دسترسی حساب فوراً غیرفعال می‌شود. حساب حذف شود؟")) void submit(event, "/delete", "DELETE"); else event.preventDefault(); }}><label>گذرواژه<input name="deletePassword" type="password" required minLength={12} maxLength={128} autoComplete="current-password" /></label><button className="button danger" disabled={busy}>{busy ? "در حال ثبت…" : "درخواست حذف حساب"}</button></ValidatedForm></section><Link className="text-button" href="/forgot-password">بازیابی گذرواژه</Link><Link className="text-button" href="/workspace">بازگشت به سندها</Link></div>}</WorkspaceFrame>;
}

export function CreatedDocumentPage({ documentId }: { documentId: string }) {
  const router = useRouter();
  const [document, setDocument] = useState<{ title: string } | null>(null);
  const [editingTitle, setEditingTitle] = useState(false);
  const [titleDraft, setTitleDraft] = useState("");
  const [titleError, setTitleError] = useState("");
  const [renaming, setRenaming] = useState(false);
  const renameInFlightRef = useRef(false);
  const [editorState, setEditorState] = useState<EditorState | null>(null);
  const design = editorState?.document ?? null;
  const [saveState, setSaveState] = useState<"loading" | "clean" | "dirty" | "saving" | "error" | "conflict" | "reauthentication_required">("loading");
  const [savedAt, setSavedAt] = useState<string | null>(null);
  const [error, setError] = useState("");
  const [assetBusy, setAssetBusy] = useState(false);
  const assetDialog = useRef<HTMLDialogElement>(null);
  useEffect(() => {
    const dialog = assetDialog.current;
    if (!dialog) return;
    if (assetBusy && !dialog.open) dialog.showModal();
    if (!assetBusy && dialog.open) dialog.close();
  }, [assetBusy]);
  const [expandedGroups, setExpandedGroups] = useState<Set<string>>(() => new Set());
  const [draggedLayerId, setDraggedLayerId] = useState<string | null>(null);
  const [layerDrop, setLayerDrop] = useState<{ id: string; side: "top" | "bottom" } | null>(null);
  const [guidePosition, setGuidePosition] = useState("100");
  const [alignmentTarget, setAlignmentTarget] = useState<"page" | "selection">("page");
  const [samplePreview, setSamplePreview] = useState(true);
  const [previewOpen, setPreviewOpen] = useState(false);
  const [conflictDismissed, setConflictDismissed] = useState(false);
  const designRef = useRef<DocumentDesign | null>(null);
  const savedDesignRef = useRef<DocumentDesign | null>(null);
  const etagRef = useRef("");
  const pendingSaveRef = useRef<{ clientSaveId: string; design: DocumentDesign; eTag: string } | null>(null);
  const saveInFlightRef = useRef(false);
  const flushRequestedRef = useRef(false);
  const conflictRef = useRef(false);
  const dirtySinceRef = useRef<number | null>(null);
  const automaticRetriesRef = useRef(0);
  const retryTimerRef = useRef<number | null>(null);
  const editorRootRef = useRef<HTMLDivElement | null>(null);
  const hasUnsavedChanges = renaming || (Boolean(design) && ["dirty", "saving", "error", "conflict", "reauthentication_required"].includes(saveState));

  async function load() {
    setSaveState("loading"); setError("");
    try {
      const current = await loadDocument(documentId);
      setDocument({ title: current.title });
      etagRef.current = current.eTag;
      designRef.current = current.design;
      savedDesignRef.current = current.design;
      const reopened = reopenEditorState(current.design, { revisionId: current.currentRevisionId, eTag: current.eTag, saveState: "clean" });
      const elementId = new URLSearchParams(window.location.search).get("elementId");
      setEditorState(elementId && findElement(current.design.elements, elementId)
        ? updateEditorSession(reopened, session => ({ ...session, selectedElementIds: [elementId] })) : reopened);
      pendingSaveRef.current = null;
      conflictRef.current = false;
      flushRequestedRef.current = false;
      setConflictDismissed(false);
      dirtySinceRef.current = null;
      automaticRetriesRef.current = 0;
      if (retryTimerRef.current !== null) { window.clearTimeout(retryTimerRef.current); retryTimerRef.current = null; }
      setSaveState("clean");
    } catch (reason) {
      if (reason instanceof DocumentApiError && reason.status === 401) {
        setSaveState("reauthentication_required");
        setError("نشست شما پایان یافته است. برای ادامه دوباره وارد شوید.");
      } else {
        setSaveState("error");
        setError(reason instanceof Error ? reason.message : "بارگیری سند انجام نشد.");
      }
    }
  }

  useEffect(() => { void load(); }, [documentId]);

  const save = useCallback(async () => {
    if (renameInFlightRef.current) return;
    if (saveInFlightRef.current) { flushRequestedRef.current = true; return; }
    if (!designRef.current || !etagRef.current || conflictRef.current) return;
    const pending = pendingSaveRef.current ?? {
      clientSaveId: crypto.randomUUID(),
      design: designRef.current,
      eTag: etagRef.current,
    };
    pendingSaveRef.current = pending;
    saveInFlightRef.current = true;
    setSaveState("saving"); setError("");
    try {
      const result = await saveDocumentRevision(documentId, pending.design, pending.eTag, pending.clientSaveId);
      etagRef.current = result.eTag;
      savedDesignRef.current = pending.design;
      pendingSaveRef.current = null;
      if (retryTimerRef.current !== null) { window.clearTimeout(retryTimerRef.current); retryTimerRef.current = null; }
      setSavedAt(result.savedAt);
      setEditorState(previous => previous ? { ...previous, remote: { ...previous.remote, revisionId: result.revisionId, eTag: result.eTag, savedAt: result.savedAt } } : previous);
      const savedSnapshotIsCurrent = JSON.stringify(designRef.current) === JSON.stringify(pending.design);
      automaticRetriesRef.current = 0;
      if (savedSnapshotIsCurrent) dirtySinceRef.current = null;
      setSaveState(savedSnapshotIsCurrent ? "clean" : "dirty");
      return savedSnapshotIsCurrent;
    } catch (reason) {
      if (reason instanceof DocumentApiError && reason.status === 401) {
        setSaveState("reauthentication_required");
        setError("نشست شما پایان یافته است. تغییرهای این برگه حفظ شده‌اند؛ دوباره وارد شوید و ذخیره را دوباره امتحان کنید.");
      } else if (reason instanceof DocumentApiError && reason.status === 412) {
        conflictRef.current = true;
        setConflictDismissed(false);
        setSaveState("conflict");
        setError("این سند در برگه یا نشست دیگری تغییر کرده است. بارگذاری نسخهٔ سرور، تغییرهای محلی را کنار می‌گذارد.");
      } else {
        setSaveState("error");
        const transient = !(reason instanceof DocumentApiError) || reason.status >= 500;
        if (transient && automaticRetriesRef.current < 3) {
          const delay = [2_000, 5_000, 10_000][automaticRetriesRef.current++];
          setError(`ذخیره انجام نشد؛ تلاش خودکار بعدی تا ${Math.round(delay / 1000)} ثانیهٔ دیگر انجام می‌شود. تغییرها در همین برگه حفظ شده‌اند.`);
          retryTimerRef.current = window.setTimeout(() => { if (pendingSaveRef.current && !saveInFlightRef.current) void save(); }, delay);
        } else {
          setError(transient ? "ذخیره پس از سه تلاش خودکار انجام نشد. تغییرها حفظ شده‌اند؛ برای تلاش دوباره ذخیرهٔ دستی را بزنید." : "سند با اعتبارسنجی سرور سازگار نیست؛ تغییرهای محلی حفظ شده‌اند.");
        }
      }
    } finally {
      saveInFlightRef.current = false;
      if (flushRequestedRef.current && !pendingSaveRef.current) {
        flushRequestedRef.current = false;
        queueMicrotask(() => { void save(); });
      } else if (pendingSaveRef.current) flushRequestedRef.current = false;
    }
  }, [documentId]);

  const leaveGuard = useLeaveGuard(
    () => designRef.current !== savedDesignRef.current || renameInFlightRef.current,
    async () => {
      while (saveInFlightRef.current || renameInFlightRef.current) await new Promise(resolve => window.setTimeout(resolve, 50));
      while (designRef.current !== savedDesignRef.current) {
        if (!await save()) return false;
      }
      return true;
    },
  );

  async function commitTitle() {
    if (!document || !editingTitle || renameInFlightRef.current || renaming) return;
    const title = titleDraft.trim();
    if (!title || title.length > 200) { setTitleError("عنوان باید بین ۱ تا ۲۰۰ نویسه باشد."); return; }
    if (title === document.title) { setEditingTitle(false); setTitleError(""); return; }
    if (saveInFlightRef.current) { setTitleError("پس از پایان ذخیره، عنوان را دوباره ثبت کنید."); return; }
    setRenaming(true); setTitleError("");
    try {
      if (pendingSaveRef.current) {
        await save();
        if (pendingSaveRef.current || saveInFlightRef.current) {
          setTitleError("ابتدا ذخیرهٔ تغییرهای سند را تکمیل کنید.");
          return;
        }
      }
      renameInFlightRef.current = true;
      const result = await renameDocument(documentId, title, etagRef.current);
      etagRef.current = result.eTag;
      setDocument({ title: result.title });
      setEditorState(previous => previous ? { ...previous, remote: { ...previous.remote, eTag: result.eTag } } : previous);
      setEditingTitle(false);
    } catch (reason) {
      setTitleError(reason instanceof DocumentApiError && reason.status === 412
        ? "سند در نشست دیگری تغییر کرده است. پیش از تغییر عنوان، نسخهٔ سند را بررسی کنید."
        : "تغییر عنوان انجام نشد. دوباره تلاش کنید.");
    } finally {
      renameInFlightRef.current = false;
      setRenaming(false);
    }
  }

  async function openGeneration() {
    if (!designRef.current || !await requestLeave()) return;
    router.push("/workspace/generation?documentId=" + encodeURIComponent(documentId));
  }

  useEffect(() => {
    if (saveState !== "dirty" || conflictRef.current || renaming) return;
    if (retryTimerRef.current !== null) { window.clearTimeout(retryTimerRef.current); retryTimerRef.current = null; }
    if (dirtySinceRef.current === null) dirtySinceRef.current = Date.now();
    const remaining = Math.max(0, 10_000 - (Date.now() - dirtySinceRef.current));
    const timer = window.setTimeout(() => { void save(); }, Math.min(2_000, remaining));
    return () => window.clearTimeout(timer);
  }, [design, save, saveState, renaming]);

  useEffect(() => () => { if (retryTimerRef.current !== null) window.clearTimeout(retryTimerRef.current); }, []);

  async function saveAsCopy() {
    if (!designRef.current || !editorState?.remote.revisionId) return;
    setSaveState("saving"); setError("");
    try {
      const copy = await mutate(`/api/v1/documents/${documentId}/duplicate`, "POST", {
        title: `${document?.title ?? "سند"} ـ نسخهٔ تغییرهای محلی`, sourceRevisionId: editorState.remote.revisionId,
      }) as { id: string; eTag: string };
      const result = await saveDocumentRevision(copy.id, designRef.current, copy.eTag, crypto.randomUUID());
      etagRef.current = result.eTag;
      router.push(`/workspace/documents/${copy.id}/edit`);
    } catch (reason) {
      setSaveState("conflict");
      setError(reason instanceof Error ? `نسخهٔ تازه ساخته نشد یا ذخیرهٔ آن کامل نشد: ${reason.message}` : "ساخت نسخهٔ تازه انجام نشد؛ تغییرهای محلی حفظ شده‌اند.");
    }
  }

  useEffect(() => {
    const warnBeforeLeave = (event: BeforeUnloadEvent) => {
      if (!hasUnsavedChanges) return;
      event.preventDefault();
      event.returnValue = "";
    };
    window.addEventListener("beforeunload", warnBeforeLeave);
    return () => window.removeEventListener("beforeunload", warnBeforeLeave);
  }, [hasUnsavedChanges]);

  function changeBackground(color: string) {
    const current = designRef.current;
    if (!current) return;
    setEditorState(previous => {
      if (!previous) return previous;
      const next = transactDocument(previous, draft => { draft.page.background = { kind: "color", color }; });
      designRef.current = next.document;
      return next;
    });
    setSaveState("dirty"); setError("");
  }

  function undoEdit() {
    setEditorState(previous => {
      if (!previous) return previous;
      const next = undoTransaction(previous);
      designRef.current = next.document;
      return next;
    });
    setSaveState("dirty"); setError("");
  }

  function redoEdit() {
    setEditorState(previous => {
      if (!previous) return previous;
      const next = redoTransaction(previous);
      designRef.current = next.document;
      return next;
    });
    setSaveState("dirty"); setError("");
  }

  const selectElement = useCallback((id: string | null, additive: boolean) => {
    setEditorState(previous => previous ? updateEditorSession(previous, session => {
      if (!id) return { ...session, selectedElementIds: [] };
      if (additive && session.selectedElementIds.includes(id)) return { ...session, selectedElementIds: session.selectedElementIds.filter(item => item !== id) };
      return { ...session, selectedElementIds: additive ? [...session.selectedElementIds, id] : [id] };
    }) : previous);
  }, []);

  function addElement(element: Element) {
    setEditorState(previous => {
      if (!previous) return previous;
      const next = transactDocument(previous, draft => { draft.elements.push(element); });
      designRef.current = next.document;
      return updateEditorSession(next, session => ({ ...session, selectedElementIds: [element.id] }));
    });
    setSaveState("dirty"); setError("");
  }

  function updateSelectedElement(update: (element: Element) => Element) {
    const selectedId = editorState?.session.selectedElementIds.at(-1);
    const current = designRef.current;
    if (!selectedId || !current) return;
    if (!findElement(current.elements, selectedId)) return;
    const nextElements = updateElementInTree(current.elements, selectedId, update);
    const candidate = { ...current, elements: nextElements };
    const validationError = validateEditorDocument(candidate);
    if (validationError) {
      setError("این مقدار با ساختار سند سازگار نیست؛ مقدار پیشین نگه داشته شد.");
      return;
    }
    setEditorState(previous => {
      if (!previous) return previous;
      const next = transactDocument(previous, draft => {
        draft.elements = nextElements;
      });
      if (next !== previous) designRef.current = next.document;
      return next;
    });
    setSaveState("dirty"); setError("");
  }

  function commitDesign(nextDesign: DocumentDesign) {
    const validationError = validateEditorDocument(nextDesign);
    if (validationError) { setError("تغییر متغیر با ساختار سند سازگار نیست؛ مقدار پیشین نگه داشته شد."); return; }
    setEditorState(previous => {
      if (!previous) return previous;
      const next = transactDocument(previous, draft => {
        draft.variables = nextDesign.variables;
        draft.elements = nextDesign.elements;
      });
      if (next !== previous) designRef.current = next.document;
      return next;
    });
    setSaveState("dirty"); setError("");
  }

  function saveVariable(next: Variable) {
    if (!design) return;
    const keyError = validateVariableKey(next.key, design.variables, next.id);
    if (keyError) { setError(keyError); return; }
    if (!next.label.trim() || next.label.length > 120) { setError("برچسب متغیر باید بین ۱ تا ۱۲۰ نویسه باشد."); return; }
    if ((next.defaultValue?.length ?? 0) > 1000) { setError("مقدار پیش‌فرض نمی‌تواند بیش از ۱۰۰۰ نویسه باشد."); return; }
    const exists = design.variables.some(variable => variable.id === next.id);
    if (!exists && design.variables.length >= 100) return;
    commitDesign({ ...design, variables: exists ? design.variables.map(variable => variable.id === next.id ? next : variable) : [...design.variables, next] });
  }

  function removeVariable(variable: Variable) {
    if (!design) return;
    const used = referencedVariableIds(design.elements).has(variable.id);
    if (used && !window.confirm(`متغیر «${variable.label}» در متن استفاده شده است. همهٔ نشانه‌ها با مقدار پیش‌فرض آن جایگزین شوند؟`)) return;
    const elements = used ? replaceVariableInElements(design.elements, variable.id, variable.defaultValue ?? "") : design.elements;
    commitDesign({ ...design, elements, variables: design.variables.filter(item => item.id !== variable.id) });
  }

  function setSampleValue(id: string, value: string) {
    setEditorState(previous => previous ? updateEditorSession(previous, session => ({ ...session, sampleValues: { ...session.sampleValues, [id]: value } })) : previous);
  }

  function applyLayerTree(nextElements: Element[], selectedIds?: string[]) {
    setEditorState(previous => {
      if (!previous) return previous;
      const candidate = { ...previous.document, elements: nextElements };
      const validationError = validateEditorDocument(candidate);
      if (validationError) {
        setError("این عملیات با ساختار سند سازگار نیست؛ سند تغییر نکرد.");
        return previous;
      }
      const next = transactDocument(previous, draft => { draft.elements = nextElements; });
      designRef.current = next.document;
      return selectedIds ? updateEditorSession(next, session => ({ ...session, selectedElementIds: selectedIds })) : next;
    });
    setSaveState("dirty"); setError("");
  }

  function runLayerOperation<T>(operation: LayerOperation<T>, onSuccess: (value: T) => void) {
    if (!operation.ok) {
      setError(operation.reason === "reset_group_opacity_before_ungroup" ? "برای بازکردن گروه، شفافیت آن را به ۱ برگردانید." : operation.reason === "selection_not_siblings" ? "لایه‌های انتخاب‌شده باید هم‌سطح باشند." : "برای گروه‌بندی دست‌کم دو لایه انتخاب کنید.");
      return;
    }
    onSuccess(operation.value);
  }

  const translateSelection = useCallback((ids: string[], dx: number, dy: number) => {
    setEditorState(previous => {
      if (!previous) return previous;
      const selectedSet = new Set(ids);
      const next = transactDocument(previous, draft => {
        const moveSelected = (elements: Element[]): Element[] => elements.map(element => {
          if (selectedSet.has(element.id)) return { ...element, transform: translateMatrix(element.transform, dx, dy) };
          return element.kind === "group" ? { ...element, children: moveSelected(element.children) } : element;
        });
        draft.elements = moveSelected(draft.elements);
      });
      if (next !== previous) designRef.current = next.document;
      return next;
    });
    setSaveState("dirty"); setError("");
  }, []);

  const snapMovement = useCallback((ids: string[], dx: number, dy: number, disabled: boolean) => {
    const current = designRef.current;
    if (!current || disabled || !editorState?.session.snappingEnabled) return { dx, dy };
    const selected = current.elements.filter(element => ids.includes(element.id));
    if (selected.length !== ids.length || !selected.length) return { dx, dy };
    const pageWidth = current.page.unit === "mm" ? current.page.width * 96 / 25.4 : current.page.width;
    const pageHeight = current.page.unit === "mm" ? current.page.height * 96 / 25.4 : current.page.height;
    const targets: SnapTarget[] = [];
    for (const guide of current.guides) targets.push({ category: "guide", axis: guide.axis, position: guide.position });
    for (const [axis, positions] of [["x", [0, pageWidth / 2, pageWidth]], ["y", [0, pageHeight / 2, pageHeight]]] as const)
      for (const position of positions) targets.push({ category: "page", axis, position });
    const selectedSet = new Set(ids);
    for (const element of current.elements) {
      if (selectedSet.has(element.id) || !element.visible || element.locked) continue;
      const box = worldBounds(element);
      for (const [axis, positions] of [["x", [box.left, (box.left + box.right) / 2, box.right]], ["y", [box.top, (box.top + box.bottom) / 2, box.bottom]]] as const)
        for (const position of positions) targets.push({ category: "sibling", axis, position });
    }
    return snapTranslation(unionBounds(selected.map(element => worldBounds(element))), dx, dy, targets, editorState.session.zoom);
  }, [editorState?.session.snappingEnabled, editorState?.session.zoom]);

  function alignSelected(alignment: Alignment) {
    if (!design || !editorState?.session.selectedElementIds.length) return;
    const pageWidth = design.page.unit === "mm" ? design.page.width * 96 / 25.4 : design.page.width;
    const pageHeight = design.page.unit === "mm" ? design.page.height * 96 / 25.4 : design.page.height;
    const target = alignmentTarget === "page" ? { left: 0, top: 0, right: pageWidth, bottom: pageHeight } : "selection";
    const elements = alignSelection(design.elements, new Set(editorState.session.selectedElementIds), alignment, target);
    applyLayerTree(elements);
  }

  function distributeSelected(axis: "x" | "y") {
    if (!design || !editorState) return;
    const result = distributeSiblings(design.elements, new Set(editorState.session.selectedElementIds), axis);
    if (!result) { setError("توزیع به دست‌کم سه لایهٔ هم‌سطح نیاز دارد."); return; }
    applyLayerTree(result);
  }

  function changeGuides(update: (current: DocumentDesign["guides"]) => DocumentDesign["guides"]) {
    setEditorState(previous => {
      if (!previous) return previous;
      const guides = update(previous.document.guides);
      const next = transactDocument(previous, draft => { draft.guides = guides; });
      designRef.current = next.document;
      return next;
    });
    setSaveState("dirty"); setError("");
  }

  function placeGuide(index: number | null, axis: "x" | "y", position: number | null) {
    if (!design) return;
    const size = (axis === "x" ? design.page.width : design.page.height) * (design.page.unit === "mm" ? 96 / 25.4 : 1);
    if (position !== null && (!Number.isFinite(position) || position < 0 || position > size)) return;
    changeGuides(guides => {
      if (index === null) return position === null || guides.length >= 500 ? guides : [...guides, { axis, position }];
      return position === null ? guides.filter((_, i) => i !== index) : guides.map((guide, i) => i === index ? { axis, position } : guide);
    });
    if (index === null && position !== null) {
      setEditorState(previous => previous ? updateEditorSession(previous, session => ({ ...session, guidesVisible: true })) : previous);
    }
  }

  function resizeSelected(id: string, element: Element) {
    if (!design) return;
    applyLayerTree(updateElementInTree(design.elements, id, () => element));
  }

  const updateViewport = useCallback((update: (viewport: { zoom: number; pan: { x: number; y: number } }) => { zoom: number; pan: { x: number; y: number } }) => {
    setEditorState(previous => previous ? updateEditorSession(previous, session => ({ ...session, ...update({ zoom: session.zoom, pan: session.pan }) })) : previous);
  }, []);

  useEffect(() => {
    const root = editorRootRef.current;
    if (!root) return;
    const onEditorKeyDown = (event: KeyboardEvent) => {
      if (!root.contains(event.target as Node) || event.isComposing || event.keyCode === 229) return;
      const selectedIds = editorState?.session.selectedElementIds ?? [];
      const shortcut = editorShortcut(event, selectedIds.length);
      if (!shortcut || (shortcut.action !== "save" && isEditableShortcutTarget(event.target))) return;
      event.preventDefault();
      switch (shortcut.action) {
        case "save":
          automaticRetriesRef.current = 0;
          if (retryTimerRef.current !== null) { window.clearTimeout(retryTimerRef.current); retryTimerRef.current = null; }
          void save();
          break;
        case "undo": if (editorState?.history.undo.length) undoEdit(); break;
        case "redo": if (editorState?.history.redo.length) redoEdit(); break;
        case "select-all": {
          const ids: string[] = [];
          const collect = (elements: Element[]) => { for (const element of elements) { ids.push(element.id); if (element.kind === "group") collect(element.children); } };
          collect(designRef.current?.elements ?? []);
          setEditorState(previous => previous ? updateEditorSession(previous, session => ({ ...session, selectedElementIds: ids })) : previous);
          break;
        }
        case "escape":
          setEditorState(previous => previous ? updateEditorSession(previous, session => ({ ...session, selectedElementIds: [], activeTool: "select" })) : previous);
          break;
        case "nudge": translateSelection(selectedIds, shortcut.dx, shortcut.dy); break;
        case "pan": updateViewport(current => ({ ...current, pan: { x: current.pan.x + shortcut.dx, y: current.pan.y + shortcut.dy } })); break;
        case "zoom-in": updateViewport(current => zoomAtPoint(current, current.zoom * 1.2, { x: 0, y: 0 }, { x: 0, y: 0 })); break;
        case "zoom-out": updateViewport(current => zoomAtPoint(current, current.zoom / 1.2, { x: 0, y: 0 }, { x: 0, y: 0 })); break;
        case "delete": applyLayerTree(deleteElements(designRef.current?.elements ?? [], new Set(selectedIds)), []); break;
        case "duplicate": {
          const current = designRef.current;
          if (!current || !selectedIds.length) break;
          const result = duplicateElementsInTree(current.elements, new Set(selectedIds));
          runLayerOperation<DuplicateResult>(result, value => applyLayerTree(value.elements, value.ids));
          break;
        }
        case "group": {
          const current = designRef.current;
          if (!current) break;
          const result = groupElementsInTree(current.elements, new Set(selectedIds), crypto.randomUUID());
          runLayerOperation<GroupResult>(result, value => applyLayerTree(value.elements, [value.groupId]));
          break;
        }
        case "ungroup": {
          const current = designRef.current;
          const id = selectedIds.at(-1);
          const element = current && id ? findElement(current.elements, id) : null;
          if (!current || !id || element?.kind !== "group") break;
          const result = ungroupElementInTree(current.elements, id);
          runLayerOperation<Element[]>(result, elements => applyLayerTree(elements, []));
          break;
        }
      }
    };
    root.addEventListener("keydown", onEditorKeyDown);
    return () => root.removeEventListener("keydown", onEditorKeyDown);
  }, [applyLayerTree, design, editorState, save, translateSelection, updateViewport]);

  async function uploadEditorAsset(file: File | undefined) {
    if (!file) return;
    setAssetBusy(true); setError("");
    try {
      const svg = file.type.toLowerCase() === "image/svg+xml" || /\.svg$/i.test(file.name);
      const response = await csrfFetch("/api/v1/assets", { method: "POST", headers: { "Content-Type": svg ? "image/svg+xml" : file.type || "application/octet-stream" }, body: file });
      if (!response.ok) {
        const problem = await response.json().catch(() => null) as { title?: string } | null;
        throw new Error(problem?.title || "بارگذاری تصویر انجام نشد؛ نوع و اندازهٔ فایل را بررسی کنید.");
      }
      const asset = await response.json() as { id: string };
      addElement(createAssetElement(asset.id, svg ? "svg" : "image"));
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : "بارگذاری تصویر انجام نشد.");
    } finally {
      setAssetBusy(false);
    }
  }

  function leaveWorkspace(event: MouseEvent<HTMLAnchorElement>) {
    if (renameInFlightRef.current) { event.preventDefault(); return; }
    if (hasUnsavedChanges && !window.confirm("تغییرهای ذخیره‌نشده را ترک می‌کنید؟")) event.preventDefault();
  }

  const selectedId = editorState?.session.selectedElementIds.at(-1) ?? null;
  const selected = design && selectedId ? findElement(design.elements, selectedId) : null;
  const sampleValues = editorState?.session.sampleValues ?? {};
  const variableReferences = useMemo(() => design ? referencedVariableIds(design.elements) : new Set<string>(), [design?.elements]);
  const previewValues = useMemo(() => design ? resolveVariablePreview(design.variables, sampleValues, samplePreview) : {}, [design?.variables, sampleValues, samplePreview]);
  const rotationDegrees = selected ? Number((Math.atan2(selected.transform[1], selected.transform[0]) * 180 / Math.PI).toFixed(2)) : 0;
  const statusLabel = {
    loading: "در حال بارگیری سند…",
    clean: savedAt ? `ذخیره شد · ${new Intl.DateTimeFormat("fa-IR", { timeStyle: "short" }).format(new Date(savedAt))}` : "همهٔ تغییرها ذخیره شده‌اند",
    dirty: "تغییر ذخیره‌نشده",
    saving: "در حال ذخیره…",
    error: "ذخیره ناموفق بود",
    conflict: "ناسازگاری نسخه",
    reauthentication_required: "ورود دوباره لازم است",
  }[saveState];

  function renderLayerRows(elements: Element[], depth = 0): ReactNode[] {
    return [...elements].reverse().flatMap(element => [
      <div className={editorStyles.layerRow} key={element.id} style={{ paddingInlineStart: `${depth * 14}px` }}
        draggable data-drop={layerDrop?.id === element.id ? layerDrop.side : undefined}
        onDragStart={event => {
          event.dataTransfer.effectAllowed = "move";
          event.dataTransfer.setData("text/plain", element.id);
          setDraggedLayerId(element.id);
        }}
        onDragOver={event => {
          if (!draggedLayerId || !moveLayerRelative(design!.elements, draggedLayerId, element.id, "before")) return;
          event.preventDefault();
          event.dataTransfer.dropEffect = "move";
          const rect = event.currentTarget.getBoundingClientRect();
          setLayerDrop({ id: element.id, side: event.clientY < rect.top + rect.height / 2 ? "top" : "bottom" });
        }}
        onDragLeave={event => {
          if (!event.currentTarget.contains(event.relatedTarget as Node | null)) setLayerDrop(null);
        }}
        onDrop={event => {
          if (!draggedLayerId) return;
          event.preventDefault();
          const rect = event.currentTarget.getBoundingClientRect();
          const placement = event.clientY < rect.top + rect.height / 2 ? "after" : "before";
          const next = moveLayerRelative(design!.elements, draggedLayerId, element.id, placement);
          if (next) applyLayerTree(next);
          setDraggedLayerId(null);
          setLayerDrop(null);
        }}
        onDragEnd={() => { setDraggedLayerId(null); setLayerDrop(null); }}>
        {element.kind === "group" && <IconButton icon={expandedGroups.has(element.id) ? "down" : "chevron"}
          label={`${expandedGroups.has(element.id) ? "بستن" : "بازکردن"} ${element.name}`} aria-expanded={expandedGroups.has(element.id)}
          onClick={() => setExpandedGroups(previous => { const next = new Set(previous); if (next.has(element.id)) next.delete(element.id); else next.add(element.id); return next; })} />}
        <button className={editorStyles.layerSelect} data-layer-select data-layer-id={element.id} type="button" aria-pressed={editorState?.session.selectedElementIds.includes(element.id) ?? false} onClick={event => selectElement(element.id, event.shiftKey || event.ctrlKey || event.metaKey)}>{element.name || element.kind}</button>
        <IconButton icon={element.visible ? "eye" : "hidden"} label={`${element.visible ? "پنهان‌کردن" : "نمایش"} ${element.name}`} aria-pressed={!element.visible} onClick={() => applyLayerTree(updateElementInTree(design!.elements, element.id, item => ({ ...item, visible: !item.visible })))} />
        <IconButton icon={element.locked ? "lock" : "unlock"} label={`${element.locked ? "بازکردن قفل" : "قفل‌کردن"} ${element.name}`} aria-pressed={element.locked} onClick={() => applyLayerTree(updateElementInTree(design!.elements, element.id, item => ({ ...item, locked: !item.locked })))} />
      </div>,
      ...(element.kind === "group" && expandedGroups.has(element.id) ? renderLayerRows(element.children, depth + 1) : []),
    ]);
  }

return <main className={editorStyles.studio}>
    {leaveGuard}
    <dialog ref={assetDialog} className={editorStyles.assetDialog} onCancel={event => event.preventDefault()} aria-label="بارگذاری تصویر">
      <div role="status" aria-live="polite"><span className={editorStyles.spinner} aria-hidden="true" /> در حال بارگذاری تصویر…</div>
    </dialog>
    <header className={editorStyles.studioHeader}>
      <Brand onClick={leaveWorkspace} />
      <div className={editorStyles.documentTitle}>
        {editingTitle ? <form className={editorStyles.titleForm} onSubmit={event => { event.preventDefault(); void commitTitle(); }}
          onBlur={event => { if (!event.currentTarget.contains(event.relatedTarget)) void commitTitle(); }}
          onKeyDown={event => {
            if (event.key === "Escape" && !renaming) { event.preventDefault(); event.stopPropagation(); setEditingTitle(false); setTitleError(""); }
          }}>
          <input aria-label="عنوان سند" autoFocus onFocus={event => event.currentTarget.select()} maxLength={200} value={titleDraft}
            disabled={renaming} onChange={event => { setTitleDraft(event.currentTarget.value); setTitleError(""); }} />
          <IconButton icon="check" label="ثبت عنوان" type="submit" disabled={renaming || saveState === "saving"} />
          <IconButton icon="close" label="انصراف از تغییر عنوان" disabled={renaming}
            onClick={() => { setEditingTitle(false); setTitleError(""); }} />
          {titleError && <span className={editorStyles.titleError} role="alert">{titleError}</span>}
        </form> : <div className={editorStyles.titleDisplay}><h1 title={document?.title}>{document?.title || "سند تازه"}</h1>
          <IconButton icon="edit" label="تغییر عنوان سند" disabled={!document || saveState === "conflict" || saveState === "reauthentication_required"}
            onClick={() => { setTitleDraft(document?.title ?? ""); setTitleError(""); setEditingTitle(true); }} /></div>}
      </div>
      <div className={`actions ${editorStyles.headerActions}`}>
        <span role="status" aria-live="polite">{statusLabel}</span>
        <IconButton icon="undo" label="واگرد" disabled={!editorState?.history.undo.length} onClick={undoEdit} />
        <IconButton icon="redo" label="بازانجام" disabled={!editorState?.history.redo.length} onClick={redoEdit} />
        <IconButton icon="eye" label="پیش نمایش" disabled={!design} onClick={() => setPreviewOpen(true)} />
        <IconButton icon="save" label="ذخیرهٔ تغییرها" disabled={renaming || !design || saveState === "loading" || saveState === "saving" || saveState === "clean" || saveState === "conflict" || saveState === "reauthentication_required"} onClick={() => { automaticRetriesRef.current = 0; if (retryTimerRef.current !== null) { window.clearTimeout(retryTimerRef.current); retryTimerRef.current = null; } void save(); }} />
        <button className={`button primary ${editorStyles.generateAction}`} type="button" disabled={renaming || !design || saveState === "saving" || saveState === "conflict" || saveState === "reauthentication_required"} onClick={() => void openGeneration()}>پایان ویرایش و تنظیم تولید</button>
        <Link className="button" href="/workspace" onClick={leaveWorkspace}>بازگشت به سندها</Link>
      </div>
    </header>
    {previewOpen && design && <DocumentPreview design={design} onClose={() => setPreviewOpen(false)} />}
    <div className={editorStyles.desktopNotice}><p>ویرایشگر به نمایشگر بزرگ‌تر از ۱۰۰۰ پیکسل نیاز دارد. سند ذخیره‌شده روی رایانه قابل ویرایش است.</p><div className="actions"><Link className="button" href="/workspace" onClick={leaveWorkspace}>بازگشت به سندها</Link><Link className="button" href="/workspace/datasets" onClick={leaveWorkspace}>مجموعه‌داده‌ها</Link><Link className="button" href="/workspace/batches" onClick={leaveWorkspace}>دریافت‌ها</Link></div></div>
    {error && <Notice error>{error}</Notice>}
    {saveState === "conflict" && !conflictDismissed && <div className="actions"><button className="button" type="button" onClick={() => { if (window.confirm("نسخهٔ سرور جایگزین تغییرهای محلی شود؟")) void load(); }}>بارگذاری نسخهٔ سرور</button><button className="button" type="button" onClick={() => void saveAsCopy()}>ساخت سند از تغییرهای محلی</button><button className="text-button" type="button" onClick={() => setConflictDismissed(true)}>ادامه با تغییرهای محلی</button><span>ذخیرهٔ خودکار تا حل تعارض متوقف است؛ تغییرهای محلی در این برگه باقی می‌مانند.</span></div>}
    {saveState === "reauthentication_required" && <div className="actions"><Link className="button" href={`/login?returnTo=${encodeURIComponent(window.location.pathname)}`} target="_blank">ورود دوباره در برگهٔ تازه</Link><button className="button" type="button" onClick={() => setSaveState("dirty")}>پس از ورود، ذخیره را دوباره امتحان کنید</button></div>}
    {design && <div className={editorStyles.editorLayout} ref={editorRootRef}>
      <section className={editorStyles.editorMain} aria-label="ویرایش سند">
        <div className={editorStyles.toolBar} aria-label="ابزارهای ویرایشگر">
          <div className={editorStyles.toolGroup}>
            <IconButton icon="select" label="انتخاب" aria-pressed={editorState?.session.activeTool !== "pan"} onClick={() => setEditorState(previous => previous ? updateEditorSession(previous, session => ({ ...session, activeTool: "select" })) : previous)} />
            <IconButton icon="pan" label="جابجایی دید" aria-pressed={editorState?.session.activeTool === "pan"} onClick={() => setEditorState(previous => previous ? updateEditorSession(previous, session => ({ ...session, activeTool: session.activeTool === "pan" ? "select" : "pan" })) : previous)} />
          </div>
          <div className={editorStyles.toolGroup}>
            <IconButton icon="text" label="متن" onClick={() => addElement(createElement("text"))} />
            <IconButton icon="rectangle" label="مستطیل" onClick={() => addElement(createElement("rectangle"))} />
            <IconButton icon="ellipse" label="بیضی" onClick={() => addElement(createElement("ellipse"))} />
            <IconButton icon="triangle" label="مثلث" onClick={() => addElement(createElement("triangle"))} />
            <IconButton icon="spline" label="منحنی" onClick={() => addElement(createElement("spline"))} />
            <label className={editorStyles.iconButton} title="تصویر یا SVG" aria-label="تصویر یا SVG" role="button" tabIndex={assetBusy ? -1 : 0} aria-disabled={assetBusy}
              onKeyDown={event => { if (event.key === "Enter" || event.key === " ") { event.preventDefault(); event.currentTarget.querySelector("input")?.click(); } }}>
              <EditorIcon name="image" /><input className={editorStyles.assetPicker} type="file" accept="image/png,image/jpeg,image/svg+xml" disabled={assetBusy} onChange={event => { void uploadEditorAsset(event.currentTarget.files?.[0]); event.currentTarget.value = ""; }} />
            </label>
          </div>
          <div className={editorStyles.toolGroup}>
          </div>
          <div className={editorStyles.toolGroup}>
            <IconButton icon="minus" label="کوچک‌نمایی" onClick={() => updateViewport(current => zoomAtPoint(current, current.zoom / 1.2, { x: 0, y: 0 }, { x: 0, y: 0 }))} />
            <span className={editorStyles.zoomLabel} aria-live="polite">{Math.round((editorState?.session.zoom ?? 1) * 100)}%</span>
            <IconButton icon="plus" label="بزرگ‌نمایی" onClick={() => updateViewport(current => zoomAtPoint(current, current.zoom * 1.2, { x: 0, y: 0 }, { x: 0, y: 0 }))} />
            <IconButton icon="fit" label="جای‌گیری صفحه" onClick={() => updateViewport(() => ({ zoom: 1, pan: { x: 0, y: 0 } }))} />
          </div>
          <details className={editorStyles.shortcutHelp}><summary className={editorStyles.iconButton} title="راهنمای میان‌برها" aria-label="راهنمای میان‌برها"><EditorIcon name="help" /></summary><div id="editor-shortcut-help" className={editorStyles.shortcutHelpPanel} role="region" aria-label="راهنمای میان‌برهای ویرایشگر"><h2>میان‌برهای صفحه‌کلید</h2><ul><li>ذخیره: Ctrl/⌘ + S</li><li>واگرد و بازانجام: Ctrl/⌘ + Z و Ctrl/⌘ + Shift + Z</li><li>تکثیر، انتخاب همه: Ctrl/⌘ + D و Ctrl/⌘ + A</li><li>گروه‌بندی و بازکردن گروه: Ctrl/⌘ + G و Ctrl/⌘ + Shift + G</li><li>حذف انتخاب: Delete یا Backspace</li><li>حرکت انتخاب: کلیدهای جهت‌نما؛ با Shift ده پیکسل</li><li>جابجایی دید بدون انتخاب: کلیدهای جهت‌نما</li></ul></div></details>
        </div>
        <EditorCanvas design={design} values={previewValues} selectedElementIds={editorState?.session.selectedElementIds ?? []} activeTool={editorState?.session.activeTool ?? "select"} viewport={{ zoom: editorState?.session.zoom ?? 1, pan: editorState?.session.pan ?? { x: 0, y: 0 } }} guides={design.guides} guidesVisible={editorState?.session.guidesVisible ?? true} onSelect={selectElement} onTranslate={translateSelection} onSnap={snapMovement} onViewportChange={updateViewport} onGuide={placeGuide} onResize={resizeSelected} />
      </section>
      <aside className={editorStyles.layerPanel} aria-label="لایه‌ها و متغیرها">
        <section className={editorStyles.layers} aria-label="لایه‌ها">
          <h2>لایه‌ها</h2>
          <div>{renderLayerRows(design.elements)}</div>
          <div className={editorStyles.layerActions}>
            <IconButton icon="group" label="گروه‌بندی" disabled={(editorState?.session.selectedElementIds.length ?? 0) < 2} onClick={() => {
              const result = groupElementsInTree(design.elements, new Set(editorState?.session.selectedElementIds ?? []), crypto.randomUUID());
              runLayerOperation<GroupResult>(result, value => applyLayerTree(value.elements, [value.groupId]));
            }} />
            <IconButton icon="ungroup" label="بازکردن گروه" disabled={selected?.kind !== "group"} onClick={() => {
              if (!selected) return;
              const result = ungroupElementInTree(design.elements, selected.id);
              runLayerOperation<Element[]>(result, elements => applyLayerTree(elements, []));
            }} />
            <IconButton icon="copy" label="تکثیر" disabled={!selectedId} onClick={() => {
              const result = duplicateElementsInTree(design.elements, new Set(editorState?.session.selectedElementIds ?? []));
              runLayerOperation<DuplicateResult>(result, value => applyLayerTree(value.elements, value.ids));
            }} />
            <IconButton icon="trash" label="حذف" disabled={!selectedId} onClick={() => applyLayerTree(deleteElements(design.elements, new Set(editorState?.session.selectedElementIds ?? [])), [])} />
            <IconButton icon="up" label="بردن لایه به جلو" disabled={!selectedId} onClick={() => applyLayerTree(reorderLayer(design.elements, selectedId!, 1))} />
            <IconButton icon="down" label="فرستادن لایه به عقب" disabled={!selectedId} onClick={() => applyLayerTree(reorderLayer(design.elements, selectedId!, -1))} />
          </div>
        </section>
        <VariableEditor variables={design.variables} referencedIds={variableReferences} sampleValues={sampleValues} samplePreview={samplePreview} save={saveVariable} remove={removeVariable} insert={variable => {
          const element = createElement("text");
          if (element.kind === "text") addElement({ ...element, name: variable.label, segments: [{ kind: "variable", variableId: variable.id }] });
        }} setSampleValue={setSampleValue} setSamplePreview={setSamplePreview} />
      </aside>
      <aside className={editorStyles.inspector} aria-label="ویژگی‌های انتخاب‌شده">
        <section className={editorStyles.layers} aria-label="تراز و راهنماها">
          <h2>تراز و راهنماها</h2>
          <label className={editorStyles.propertyField}>تراز نسبت به<select value={alignmentTarget} onChange={event => setAlignmentTarget(event.currentTarget.value as "page" | "selection")}><option value="page">صفحه</option><option value="selection">محدودهٔ انتخاب</option></select></label>
          <div className={editorStyles.layerActions}>
            {([["left", "چپ‌چین"], ["center-x", "مرکز افقی"], ["right", "راست‌چین"], ["top", "بالا"], ["center-y", "مرکز عمودی"], ["bottom", "پایین"]] as const).map(([alignment, label]) =>
              <IconButton key={alignment} icon={alignment === "center-x" ? "centerX" : alignment === "center-y" ? "centerY" : alignment} label={label} disabled={!selectedId} onClick={() => alignSelected(alignment)} />)}
            <IconButton icon="distributeX" label="توزیع افقی" disabled={(editorState?.session.selectedElementIds.length ?? 0) < 3} onClick={() => distributeSelected("x")} />
            <IconButton icon="distributeY" label="توزیع عمودی" disabled={(editorState?.session.selectedElementIds.length ?? 0) < 3} onClick={() => distributeSelected("y")} />
          </div>
          <label className={editorStyles.propertyField}>موقعیت راهنما (پیکسل)<input aria-label="موقعیت راهنما" type="number" value={guidePosition} onChange={event => setGuidePosition(event.currentTarget.value)} /></label>
          <div className={editorStyles.layerActions}>
            <IconButton icon="guideX" label="افزودن راهنمای عمودی" onClick={() => placeGuide(null, "x", Number(guidePosition))} />
            <IconButton icon="guideY" label="افزودن راهنمای افقی" onClick={() => placeGuide(null, "y", Number(guidePosition))} />
            <IconButton icon="eye" label="نمایش راهنماها" aria-pressed={editorState?.session.guidesVisible ?? true} onClick={() => setEditorState(previous => previous ? updateEditorSession(previous, session => ({ ...session, guidesVisible: !session.guidesVisible })) : previous)} />
            <IconButton icon="magnet" label="چسباندن هنگام جابه‌جایی" aria-pressed={editorState?.session.snappingEnabled ?? false} onClick={() => setEditorState(previous => previous ? updateEditorSession(previous, session => ({ ...session, snappingEnabled: !session.snappingEnabled })) : previous)} />
          </div>
          {design.guides.map((guide, index) => <div className={editorStyles.variableRow} key={index}><span className={editorStyles.variableName}>{guide.axis === "x" ? "عمودی" : "افقی"} · {Math.round(guide.position)}</span><IconButton icon="trash" label="حذف راهنما" onClick={() => placeGuide(index, guide.axis, null)} /></div>)}
        </section>
        <section className={editorStyles.layers} aria-label="تنظیمات عنصر یا صفحه">
        <h2>{selected ? `ویژگی‌های ${selected.name}` : "تنظیم صفحه"}</h2>
        {!selected && <>
          <p>{design.page.width} × {design.page.height} {design.page.unit}</p>
          <ColorField label="رنگ پس‌زمینه" value={design.page.background.kind === "color" ? design.page.background.color : "#ffffff"} onChange={color => { if (color) changeBackground(color); }} />
        </>}
        {selected && <>
          {(editorState?.session.selectedElementIds.length ?? 0) > 1 && <p>{editorState?.session.selectedElementIds.length} عنصر انتخاب شده‌اند.</p>}
          <label className={editorStyles.propertyField}>نام لایه<input aria-label="نام لایه" key={`${selected.id}-name`} defaultValue={selected.name} maxLength={120} onBlur={event => { const value = event.currentTarget.value; updateSelectedElement(element => ({ ...element, name: value })); }} /></label>
          <div className={editorStyles.propertyGrid}>
            <label className={editorStyles.propertyField}>مکان افقی<input aria-label="مکان افقی" key={`${selected.id}-x-${selected.transform[4]}`} type="number" step="0.01" defaultValue={roundField(selected.transform[4])} onBlur={event => { const value = changedField(event.currentTarget); if (value === null) return; updateSelectedElement(element => { const transform: Element["transform"] = [...element.transform]; transform[4] = value; return { ...element, transform }; }); }} /></label>
            <label className={editorStyles.propertyField}>مکان عمودی<input aria-label="مکان عمودی" key={`${selected.id}-y-${selected.transform[5]}`} type="number" step="0.01" defaultValue={roundField(selected.transform[5])} onBlur={event => { const value = changedField(event.currentTarget); if (value === null) return; updateSelectedElement(element => { const transform: Element["transform"] = [...element.transform]; transform[5] = value; return { ...element, transform }; }); }} /></label>
            <label className={editorStyles.propertyField}>عرض<input aria-label="عرض" key={`${selected.id}-width-${selected.width}`} type="number" min={selected.kind === "spline" ? 1 : 0} max="100000" step="0.01" defaultValue={roundField(selected.width)} onBlur={event => { const value = changedField(event.currentTarget); if (value !== null && value >= (selected.kind === "spline" ? 1 : 0) && value <= 100000) updateSelectedElement(element => ({ ...element, width: value })); }} /></label>
            <label className={editorStyles.propertyField}>ارتفاع<input aria-label="ارتفاع" key={`${selected.id}-height-${selected.height}`} type="number" min={selected.kind === "spline" ? 1 : 0} max="100000" step="0.01" defaultValue={roundField(selected.height)} onBlur={event => { const value = changedField(event.currentTarget); if (value !== null && value >= (selected.kind === "spline" ? 1 : 0) && value <= 100000) updateSelectedElement(element => ({ ...element, height: value })); }} /></label>
          </div>
          <SliderField key={`${selected.id}-rotation`} label="چرخش (درجه)" min={-180} max={180} step={0.1} value={rotationDegrees} onChange={degrees => updateSelectedElement(element => {
            const currentDegrees = Math.atan2(element.transform[1], element.transform[0]) * 180 / Math.PI;
            return { ...element, transform: rotateAroundCenter(element.transform, element.width, element.height, (degrees - currentDegrees) * Math.PI / 180) };
          })} />
          <SliderField key={`${selected.id}-opacity`} label="شفافیت" min={0} max={1} step={0.01} value={selected.opacity} onChange={opacity => updateSelectedElement(element => ({ ...element, opacity }))} />
          {selected.kind === "rectangle" && <SliderField key={`${selected.id}-radius`} label="شعاع گوشه‌ها" min={0} max={Math.max(1, selected.cornerRadius, Math.ceil(Math.max(selected.width, selected.height) / 2))} step={0.1} value={selected.cornerRadius} onChange={cornerRadius => updateSelectedElement(element => element.kind === "rectangle" ? { ...element, cornerRadius } : element)} />}
          {selected.kind === "text" && <TextProperties key={selected.id} text={selected} variables={design.variables} update={next => updateSelectedElement(element => element.kind === "text" ? next : element)} />}
          {(selected.kind === "rectangle" || selected.kind === "ellipse" || selected.kind === "triangle") && <ColorField label="رنگ درون‌مایه" nullable value={selected.fill} onChange={color => updateSelectedElement(element => element.kind === "rectangle" || element.kind === "ellipse" || element.kind === "triangle" ? { ...element, fill: color } : element)} />}
          {(selected.kind === "rectangle" || selected.kind === "ellipse" || selected.kind === "triangle" || selected.kind === "line" || selected.kind === "spline") && <ColorField label="رنگ خط" nullable={selected.kind !== "line" && selected.kind !== "spline"} value={selected.stroke} onChange={color => updateSelectedElement(element => element.kind === "rectangle" || element.kind === "ellipse" || element.kind === "triangle" ? { ...element, stroke: color } : (element.kind === "line" || element.kind === "spline") && color ? { ...element, stroke: color } : element)} />}
          {"strokeWidth" in selected && <>
            <SliderField key={`${selected.id}-stroke-width`} label="ضخامت حاشیه" min={0} max={1000} step={0.1} value={selected.strokeWidth} onChange={strokeWidth => updateSelectedElement(element => "strokeWidth" in element ? { ...element, strokeWidth } : element)} />
            <label className={editorStyles.propertyField}>سبک حاشیه<select value={selected.strokeStyle ?? "solid"} onChange={event => {
              const strokeStyle = event.currentTarget.value as "solid" | "dashed" | "dotted";
              updateSelectedElement(element => "strokeWidth" in element ? { ...element, strokeStyle } : element);
            }}><option value="solid">پیوسته</option><option value="dashed">خط‌چین</option><option value="dotted">نقطه‌چین</option></select></label>
          </>}
          {(selected.kind === "image" || selected.kind === "svg") && <label className={editorStyles.propertyField}>جای‌گیری تصویر<select key={`${selected.id}-fit`} defaultValue={selected.fit} onChange={event => { const value = event.currentTarget.value; updateSelectedElement(element => { if (element.kind === "image") return { ...element, fit: value as typeof element.fit }; if (element.kind === "svg") return { ...element, fit: value === "stretch" ? "stretch" : "contain" }; return element; }); }}><option value="contain">درون کادر</option>{selected.kind === "image" && <option value="cover">پوشاندن کادر</option>}<option value="stretch">کشیدن</option></select></label>}
        </>}
        </section>
      </aside>
    </div>}
  </main>;
}
