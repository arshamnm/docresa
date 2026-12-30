"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import { renderDocument } from "../../../../packages/renderer/src/index";
import { createDocumentFromTemplate, searchDocumentTemplates, type DocumentTemplate } from "../api/document-templates";
import { renderOptions, resolveOwnedAsset } from "./editor/document-rendering";

function TemplateImage({ template, expanded = false }: { template: DocumentTemplate; expanded?: boolean }) {
  const host = useRef<HTMLDivElement>(null);
  const [failed, setFailed] = useState(false);
  useEffect(() => {
    let active = true;
    const target = host.current;
    if (!target) return;
    void renderDocument(template.design, {}, { ...renderOptions, assets: { resolve: resolveOwnedAsset } })
      .then(({ svg }) => { if (active) { svg.setAttribute("aria-hidden", "true"); svg.setAttribute("preserveAspectRatio", "xMidYMid meet"); target.replaceChildren(svg); } })
      .catch(() => { if (active) setFailed(true); });
    return () => { active = false; target.replaceChildren(); };
  }, [template]);
  return <div className="template-image" style={expanded ? { aspectRatio: `${template.design.page.width} / ${template.design.page.height}` } : undefined} aria-hidden="true"><div ref={host} />{failed && <span>پیش‌نمایش در دسترس نیست</span>}</div>;
}

function TemplateCard({ template, select }: { template: DocumentTemplate; select: (template: DocumentTemplate) => void }) {
  return <button className="template-tile template-choice" type="button" onClick={() => select(template)}>
    <TemplateImage template={template} /><span className="template-caption"><strong>{template.title}</strong></span>
  </button>;
}

function Sparkles() {
  return <svg width="36" height="36" viewBox="0 0 36 36" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d="m16 5 3.3 9.7L29 18l-9.7 3.3L16 31l-3.3-9.7L3 18l9.7-3.3L16 5z M28 3l1.5 4.5L34 9l-4.5 1.5L28 15l-1.5-4.5L22 9l4.5-1.5L28 3z" /></svg>;
}

export function TemplateMarketplace() {
  const router = useRouter();
  const marketDialog = useRef<HTMLDialogElement>(null);
  const previewDialog = useRef<HTMLDialogElement>(null);
  const scrollArea = useRef<HTMLDivElement>(null);
  const sentinel = useRef<HTMLDivElement>(null);
  const [featured, setFeatured] = useState<DocumentTemplate[]>([]);
  const [featuredError, setFeaturedError] = useState("");
  const [marketOpen, setMarketOpen] = useState(false);
  const [selected, setSelected] = useState<DocumentTemplate | null>(null);
  const [search, setSearch] = useState("");
  const [query, setQuery] = useState("");
  const [items, setItems] = useState<DocumentTemplate[]>([]);
  const [next, setNext] = useState<number | null>(null);
  const [loading, setLoading] = useState(false);
  const [marketError, setMarketError] = useState("");
  const [retry, setRetry] = useState(0);
  const [creating, setCreating] = useState(false);
  const [createError, setCreateError] = useState("");

  useEffect(() => {
    const controller = new AbortController();
    void searchDocumentTemplates("", 0, 8, controller.signal).then(page => setFeatured(page.items))
      .catch(error => { if (!controller.signal.aborted) setFeaturedError(error.message); });
    return () => controller.abort();
  }, []);
  useEffect(() => {
    const timer = window.setTimeout(() => setQuery(search.trim()), 250);
    return () => window.clearTimeout(timer);
  }, [search]);
  useEffect(() => {
    if (!marketOpen) return;
    const controller = new AbortController();
    setItems([]); setNext(null); setMarketError(""); setLoading(true);
    void searchDocumentTemplates(query, 0, 12, controller.signal).then(page => {
      setItems(page.items); setNext(page.nextOffset);
    }).catch(error => { if (!controller.signal.aborted) setMarketError(error.message); })
      .finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, [marketOpen, query, retry]);
  useEffect(() => {
    if (!marketOpen || next === null || marketError || !sentinel.current || !scrollArea.current) return;
    const controller = new AbortController();
    const observer = new IntersectionObserver(entries => {
      if (!entries.some(entry => entry.isIntersecting)) return;
      observer.disconnect();
      setLoading(true);
      void searchDocumentTemplates(query, next, 12, controller.signal).then(page => {
        setItems(current => [...current, ...page.items]); setNext(page.nextOffset);
      }).catch(error => { if (!controller.signal.aborted) setMarketError(error.message); })
        .finally(() => { if (!controller.signal.aborted) setLoading(false); });
    }, { root: scrollArea.current });
    observer.observe(sentinel.current);
    return () => { observer.disconnect(); controller.abort(); };
  }, [marketOpen, next, query, marketError]);
  useEffect(() => { if (marketOpen && !marketDialog.current?.open) marketDialog.current?.showModal(); }, [marketOpen]);
  useEffect(() => { if (selected && !previewDialog.current?.open) previewDialog.current?.showModal(); }, [selected]);

  function select(template: DocumentTemplate) { setCreateError(""); setSelected(template); }
  async function create() {
    if (!selected || creating) return;
    setCreating(true); setCreateError("");
    try {
      const id = await createDocumentFromTemplate(selected.id);
      previewDialog.current?.close(); marketDialog.current?.close();
      router.push(`/workspace/generation?documentId=${encodeURIComponent(id)}`);
    } catch (error) { setCreateError(error instanceof Error ? error.message : "ساخت سند انجام نشد."); }
    finally { setCreating(false); }
  }
  return <section className="template-section" aria-labelledby="template-title">
    <div className="gallery-heading"><div><h1 id="template-title">شروع یک سند جدید</h1><p>یک قالب انتخاب کنید یا طرح خود را وارد کنید.</p></div>
      <Link className="button" href="/workspace/imports/new">وارد کردن طرح</Link>
    </div>
    <div className="template-tiles">
      <Link className="template-tile" href="/workspace/documents/new">
        <span className="template-paper" aria-hidden="true"><svg width="36" height="36" viewBox="0 0 36 36" fill="none" stroke="currentColor" strokeWidth="3" strokeLinecap="round"><path d="M18 7v22M7 18h22" /></svg></span>
        <span className="template-caption"><strong>سند خالی</strong><small dir="ltr">A4</small></span>
      </Link>
      <div className="template-tile ai-template"><span className="template-paper" aria-hidden="true"><Sparkles /></span><span className="template-caption"><strong>ساخت با هوش مصنوعی</strong></span></div>
      {featured.map(template => <TemplateCard key={template.id} template={template} select={select} />)}
      {featuredError && <p role="alert">{featuredError}</p>}
      <button className="template-tile more-template" type="button" onClick={() => { setSearch(""); setQuery(""); setMarketOpen(true); }}>
        <span className="template-paper" aria-hidden="true">…</span><span className="template-caption"><strong>بیشتر</strong></span>
      </button>
    </div>
    <dialog ref={marketDialog} className="market-dialog" aria-labelledby="market-title" onClose={() => setMarketOpen(false)}>
      <header className="market-header"><h2 id="market-title">بازارچه قالب‌ها</h2><button type="button" className="button" onClick={() => marketDialog.current?.close()}>بستن</button></header>
      <div className="market-search"><label className="search-box"><span aria-hidden="true">⌕</span><input aria-label="جست‌وجوی قالب" placeholder="جست‌وجوی قالب" maxLength={100} value={search} onChange={event => setSearch(event.target.value)} /></label></div>
      <div className="market-scroll" ref={scrollArea}>
        <div className="market-grid">{items.map(template => <TemplateCard key={template.id} template={template} select={select} />)}</div>
        <div ref={sentinel} className="market-sentinel" />
        {loading && <p role="status">در حال بارگیری قالب‌ها…</p>}
        {marketError && <p role="alert">{marketError} <button type="button" className="button" onClick={() => setRetry(value => value + 1)}>تلاش دوباره</button></p>}
        {!loading && !marketError && items.length === 0 && <p>قالبی پیدا نشد.</p>}
        {next !== null && !loading && !marketError && <button type="button" className="button" onClick={() => sentinel.current?.scrollIntoView({ block: "center" })}>نمایش بیشتر</button>}
      </div>
    </dialog>
    <dialog ref={previewDialog} className="template-preview-dialog" aria-labelledby="template-preview-title" onClose={() => setSelected(null)} onCancel={event => { if (creating) event.preventDefault(); }}>
      {selected && <>
        <header className="market-header"><h2 id="template-preview-title">{selected.title}</h2><button className="button" type="button" disabled={creating} onClick={() => previewDialog.current?.close()}>بستن</button></header>
        <div className="template-preview-stage"><TemplateImage template={selected} expanded /></div>
        <footer className="market-footer">{createError && <p role="alert">{createError}</p>}<button className="button primary" type="button" disabled={creating} onClick={() => void create()}>{creating ? "در حال ساخت…" : "انتخاب"}</button></footer>
      </>}
    </dialog>
  </section>;
}
