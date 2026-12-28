"use client";

import { useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";
import fontManifest from "../../../../../packages/renderer/fonts/manifest.json";
import type { Text } from "../../../../../packages/document-schema/src/generated/document-v1";
import type { Variable } from "../../../../../packages/document-schema/src/generated/document-v1";
import { expandSelectionOverTokens, parseTextProjection, projectTextSegments } from "./text-editing";
import { insertVariableAt } from "./variable-editing";
import { ColorField } from "./color-field";
import styles from "./editor.module.css";

const curatedFonts = fontManifest.fonts.filter(font => font.id === "vazirmatn" || font.id === "noto-sans");

export function TextProperties({ text, variables, update }: { text: Text; variables: Variable[]; update: (next: Text) => void }) {
  const projection = useMemo(() => projectTextSegments(text.segments), [text.segments]);
  const [draft, setDraft] = useState(projection.value);
  const composing = useRef(false);
  const textarea = useRef<HTMLTextAreaElement>(null);
  const pendingCaret = useRef<number | null>(null);

  useEffect(() => setDraft(projection.value), [projection.value]);
  useLayoutEffect(() => {
    if (pendingCaret.current === null) return;
    const caret = pendingCaret.current;
    pendingCaret.current = null;
    textarea.current?.setSelectionRange(caret, caret);
  }, [draft]);
  function commit(value = textarea.current?.value ?? draft) {
    if (composing.current) return;
    update({ ...text, segments: parseTextProjection(value, projection.tokens) });
  }
  function change(value: string) {
    setDraft(value);
  }
  function insertVariable(variableId: string) {
    const input = textarea.current;
    if (!input) return;
    const inserted = insertVariableAt(parseTextProjection(draft, projection.tokens), input.selectionStart, input.selectionEnd, variableId);
    const nextProjection = projectTextSegments(inserted.segments);
    pendingCaret.current = Math.min(inserted.caret, nextProjection.value.length);
    setDraft(nextProjection.value);
    update({ ...text, segments: inserted.segments });
    input.focus();
  }

  return <>
    <label className={styles.propertyField}>متن<textarea ref={textarea} aria-label="متن" value={draft} rows={3}
      onChange={event => change(event.currentTarget.value)}
      onCompositionStart={() => { composing.current = true; }}
      onCompositionEnd={event => { composing.current = false; const value = event.currentTarget.value; setDraft(value); commit(value); }}
      onBlur={() => commit()}
      onPaste={event => {
        const input = event.currentTarget;
        const range = expandSelectionOverTokens(input.selectionStart, input.selectionEnd, projection.tokens);
        if (range.start !== input.selectionStart || range.end !== input.selectionEnd) input.setSelectionRange(range.start, range.end);
      }}
      onKeyDown={event => {
        if (composing.current || event.nativeEvent.isComposing) return;
        if (event.key.length !== 1 && event.key !== "Backspace" && event.key !== "Delete" && event.key !== "Enter") return;
        const input = event.currentTarget;
        const range = expandSelectionOverTokens(input.selectionStart, input.selectionEnd, projection.tokens);
        if (range.start !== input.selectionStart || range.end !== input.selectionEnd) {
          input.setSelectionRange(range.start, range.end);
        }
        if (range.start === range.end || (event.key !== "Backspace" && event.key !== "Delete")) return;
        event.preventDefault();
        const value = `${draft.slice(0, range.start)}${draft.slice(range.end)}`;
        setDraft(value);
        commit(value);
        requestAnimationFrame(() => { input.setSelectionRange(range.start, range.start); });
      }} />
    </label>
    {variables.length > 0 && <div className={styles.layerActions} aria-label="افزودن متغیر به متن">
      {variables.map(variable => <button className="button" type="button" key={variable.id} onMouseDown={event => event.preventDefault()} onClick={() => insertVariable(variable.id)}>＋ {variable.label}</button>)}
    </div>}
    {projection.tokens.length > 0 && <p className="muted">متغیرها به‌شکل نشانهٔ ⟦شناسه⟧ نمایش داده می‌شوند و ویرایش یا حذف آن‌ها یکپارچه است.</p>}
    <div className={styles.propertyGrid}>
      <label className={styles.propertyField}>قلم سند<select aria-label="قلم سند" value={text.fontId} onChange={event => update({ ...text, fontId: event.currentTarget.value })}>
        {curatedFonts.map(font => <option key={font.id} value={font.id}>{font.family}</option>)}
        {!curatedFonts.some(font => font.id === text.fontId) && <option value={text.fontId}>{text.fontId}</option>}
      </select></label>
      <label className={styles.propertyField}>اندازهٔ قلم<input aria-label="اندازهٔ قلم" type="number" min="1" max="1000" value={text.fontSize} onChange={event => { const value = Number(event.currentTarget.value); if (value >= 1 && value <= 1000) update({ ...text, fontSize: value }); }} /></label>
      <label className={styles.propertyField}>وزن قلم<select aria-label="وزن قلم" value={text.fontWeight} onChange={event => update({ ...text, fontWeight: Number(event.currentTarget.value) as 400 | 700 })}><option value="400">معمولی</option><option value="700">پررنگ</option></select></label>
      <ColorField label="رنگ متن" value={text.color} onChange={color => { if (color) update({ ...text, color }); }} />
      <label className={styles.propertyField}>جهت متن<select aria-label="جهت متن" value={text.direction} onChange={event => update({ ...text, direction: event.currentTarget.value as Text["direction"] })}><option value="rtl">راست‌به‌چپ</option><option value="ltr">چپ‌به‌راست</option><option value="auto">خودکار</option></select></label>
      <label className={styles.propertyField}>تراز متن<select aria-label="تراز متن" value={text.alignment} onChange={event => update({ ...text, alignment: event.currentTarget.value as Text["alignment"] })}><option value="start">آغاز</option><option value="center">میانه</option><option value="end">پایان</option></select></label>
      <label className={styles.propertyField}>فاصلهٔ خط<input aria-label="فاصلهٔ خط" type="number" min="0.1" max="10" step="0.1" value={text.lineHeight} onChange={event => { const value = Number(event.currentTarget.value); if (value > 0 && value <= 10) update({ ...text, lineHeight: value }); }} /></label>
      <label className={styles.propertyField}>شکستن سطر<select aria-label="شکستن سطر" value={text.wrap} onChange={event => update({ ...text, wrap: event.currentTarget.value as Text["wrap"] })}><option value="word">در مرز واژه</option><option value="none">بدون شکستن</option></select></label>
      <label className={styles.propertyField}>سرریز متن<select aria-label="سرریز متن" value={text.overflow} onChange={event => update({ ...text, overflow: event.currentTarget.value as Text["overflow"] })}><option value="clip">برش</option><option value="error">خطا</option></select></label>
    </div>
  </>;
}
