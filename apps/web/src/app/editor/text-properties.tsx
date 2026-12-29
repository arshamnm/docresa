"use client";

import { useEffect, useRef, useState } from "react";
import fontManifest from "../../../../../packages/renderer/fonts/manifest.json";
import type { Text, TextSegment, Variable } from "../../../../../packages/document-schema/src/generated/document-v1";
import { ColorField } from "./color-field";
import { RichTextEditor } from "./rich-text-editor";
import { IconButton } from "./editor-icon";
import { textLayerName } from "./variable-editing";
import styles from "./editor.module.css";

const curatedFonts = fontManifest.fonts.filter(font => font.id === "vazirmatn" || font.id === "noto-sans");

export function TextProperties({ text, variables, update }: { text: Text; variables: Variable[]; update: (next: Text) => void }) {
  const [modalSegments, setModalSegments] = useState<TextSegment[] | null>(null);
  const modal = useRef<HTMLDialogElement>(null);
  const open = modalSegments !== null;
  useEffect(() => { if (open && !modal.current?.open) modal.current?.showModal(); }, [open]);
  function close() { modal.current?.close(); setModalSegments(null); }
  function updateSegments(segments: TextSegment[]) {
    const automatic = text.name === "متن تازه" || text.name === textLayerName(text.segments, variables);
    update({ ...text, segments, name: automatic ? textLayerName(segments, variables) : text.name });
  }
  return <>
    <div className={styles.layerRow}><span className={styles.variableName}>متن</span>
      <IconButton icon="fit" label="بازکردن ویرایشگر بزرگ متن" onClick={() => setModalSegments(text.segments)} />
    </div>
    <RichTextEditor text={text} variables={variables} label="متن" onChange={updateSegments} />
    {modalSegments && <dialog ref={modal} className={styles.textDialog} aria-labelledby="text-dialog-title" onCancel={event => { event.preventDefault(); close(); }}>
      <h2 id="text-dialog-title">ویرایش متن</h2>
      <RichTextEditor text={{ ...text, segments: modalSegments }} variables={variables} label="متن در پنجرهٔ ویرایش" onChange={setModalSegments} />
      <footer><button className="button" type="button" onClick={close}>انصراف</button><button className="button primary" type="button" onClick={() => { updateSegments(modalSegments); close(); }}>ذخیره</button></footer>
    </dialog>}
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
