"use client";

import { useEffect, useRef, useState } from "react";
import { listDatasets, type DatasetSummary } from "../api/datasets";

export function GenerationDatasetPicker({ selected, onSelect }: {
  selected: DatasetSummary | null; onSelect: (dataset: DatasetSummary) => void;
}) {
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState("");
  const [items, setItems] = useState<DatasetSummary[]>([]);
  const [cursor, setCursor] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState("");
  const [active, setActive] = useState(-1);
  const request = useRef<AbortController | null>(null);
  const input = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (!open) return;
    const controller = new AbortController();
    request.current = controller;
    setLoading(true); setError(""); setItems([]); setCursor(null); setActive(-1);
    const timer = window.setTimeout(() => {
      void listDatasets(query, undefined, controller.signal).then(page => {
        if (!controller.signal.aborted) { setItems(page.items); setCursor(page.nextCursor); }
      }).catch(() => { if (!controller.signal.aborted) setError("فهرست مجموعه‌داده‌ها بارگیری نشد."); })
        .finally(() => { if (!controller.signal.aborted) setLoading(false); });
    }, 200);
    return () => { window.clearTimeout(timer); controller.abort(); };
  }, [open, query]);

  function choose(item: DatasetSummary) { onSelect(item); setOpen(false); setQuery(""); input.current?.blur(); }
  async function more() {
    if (!cursor || loading || !request.current) return;
    const controller = request.current;
    setLoading(true); setError("");
    try {
      const page = await listDatasets(query, cursor, controller.signal);
      if (!controller.signal.aborted) { setItems(current => [...current, ...page.items]); setCursor(page.nextCursor); }
    } catch { if (!controller.signal.aborted) setError("فهرست مجموعه‌داده‌ها بارگیری نشد."); }
    finally { if (!controller.signal.aborted) setLoading(false); }
  }
  return <div className="dataset-picker" onBlur={event => { if (!event.currentTarget.contains(event.relatedTarget as Node | null)) setOpen(false); }}>
    <label htmlFor="generation-dataset-search">جست‌وجو و انتخاب مجموعه‌داده</label>
    <input ref={input} id="generation-dataset-search" type="search" role="combobox" aria-expanded={open} aria-controls="generation-dataset-options"
      aria-activedescendant={open && active >= 0 ? `dataset-option-${active}` : undefined}
      placeholder="نام مجموعه‌داده را جست‌وجو کنید" value={open ? query : selected?.name ?? ""}
      onFocus={() => { setQuery(""); setOpen(true); }} onChange={event => { setQuery(event.target.value); setOpen(true); }}
      onKeyDown={event => {
        if (event.key === "Escape") { event.preventDefault(); setOpen(false); input.current?.blur(); }
        if ((event.key === "ArrowDown" || event.key === "ArrowUp") && items.length > 0) {
          event.preventDefault(); setOpen(true);
          setActive(index => Math.max(0, Math.min(items.length - 1, index + (event.key === "ArrowDown" ? 1 : -1))));
        }
        if (event.key === "Enter" && open && active >= 0 && items[active]) { event.preventDefault(); choose(items[active]); }
      }} />
    {open && <div className="dataset-picker-popup">
      <div id="generation-dataset-options" role="listbox" aria-label="مجموعه‌داده‌های موجود" className="dataset-picker-options">
        {items.map((item, index) => <div key={item.id} id={`dataset-option-${index}`} role="option" aria-selected={active === index}
          className={active === index ? "active" : ""} onMouseDown={event => event.preventDefault()} onClick={() => choose(item)}>
          <strong>{item.name}</strong><small>نسخهٔ {new Intl.NumberFormat("fa-IR").format(Number(item.version))}</small>
        </div>)}
      </div>
      {loading && <p role="status">در حال بارگیری…</p>}
      {!loading && error && <p role="alert">{error}</p>}
      {!loading && !error && items.length === 0 && <p>مجموعه‌داده‌ای پیدا نشد.</p>}
      {cursor && <button className="text-button" type="button" disabled={loading} onMouseDown={event => event.preventDefault()} onClick={() => void more()}>نمایش بیشتر</button>}
    </div>}
  </div>;
}
