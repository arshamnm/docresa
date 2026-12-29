"use client";

import { useEffect, useRef, useState } from "react";
import type { Variable } from "../../../../../packages/document-schema/src/generated/document-v1";
import { EditorIcon, IconButton } from "./editor-icon";
import { nextVariableKey, validateVariableKey } from "./variable-editing";
import styles from "./editor.module.css";

export function VariableEditor({ variables, referencedIds, sampleValues, samplePreview, save, remove, insert, setSampleValue, setSamplePreview }: {
  variables: Variable[];
  referencedIds: Set<string>;
  sampleValues: Record<string, string>;
  samplePreview: boolean;
  save: (variable: Variable) => void;
  remove: (variable: Variable) => void;
  insert: (variable: Variable) => void;
  setSampleValue: (id: string, value: string) => void;
  setSamplePreview: (enabled: boolean) => void;
}) {
  const [draft, setDraft] = useState<Variable | null>(null);
  const [sample, setSample] = useState<string | null>(null);
  const [error, setError] = useState("");
  const dialog = useRef<HTMLDialogElement>(null);
  const editing = draft !== null;
  useEffect(() => { if (editing && !dialog.current?.open) dialog.current?.showModal(); }, [editing]);
  function open(variable: Variable) {
    setDraft({ ...variable }); setSample(sampleValues[variable.id] ?? null); setError("");
  }
  function close() { dialog.current?.close(); setDraft(null); setError(""); }
  function submit(event: React.FormEvent) {
    event.preventDefault();
    if (!draft) return;
    const problem = validateVariableKey(draft.key, variables, draft.id);
    if (problem || !draft.label.trim()) { setError(problem ?? "برچسب متغیر را وارد کنید."); return; }
    save({ ...draft, label: draft.label.trim() });
    if (sample !== null) setSampleValue(draft.id, sample);
    close();
  }
  return <section className={styles.layers} aria-label="متغیرهای سند">
    <div className={styles.layerRow}><h2 className={styles.variableName}>متغیرها</h2>
      <button className="button" type="button" disabled={variables.length >= 100} onClick={() => open({
        id: crypto.randomUUID(), key: nextVariableKey(variables), label: "", required: false, defaultValue: null,
      })}><EditorIcon name="plus" /> افزودن متغیر</button>
    </div>
    {variables.length === 0 && <p className="muted">هنوز متغیری تعریف نشده است.</p>}
    {variables.map(variable => {
      const used = referencedIds.has(variable.id);
      const status = `کلید پایدار: ${variable.key} · ${used ? "در متن استفاده شده" : "هنوز در متن نیست"}`;
      return <div className={styles.variableRow} key={variable.id}>
        <span className={styles.variableStatus} data-used={used} title={status} role="img" tabIndex={0} aria-label={status}><EditorIcon name={used ? "link" : "unlink"} /></span>
        <span className={styles.variableName} title={variable.label}>{variable.label}</span>
        <button className={styles.variableInsert} type="button" aria-label={`افزودن متن با ${variable.label}`} onClick={() => insert(variable)}><EditorIcon name="textAdd" /> افزودن به متن</button>
        <IconButton icon="edit" label={`ویرایش ${variable.label}`} onClick={() => open(variable)} />
        <IconButton icon="trash" label={`حذف ${variable.label}`} onClick={() => remove(variable)} />
      </div>;
    })}
    <label><input type="checkbox" checked={samplePreview} onChange={event => setSamplePreview(event.currentTarget.checked)} /> نمایش مقدار آزمایشی در ویرایشگر</label>
    <p className="muted">مقدار آزمایشی فقط در ویرایشگر نمایش داده می‌شود. سرریز جای‌نگهدار لزوماً سرریز دادهٔ واقعی نیست.</p>
    {draft && <dialog ref={dialog} className={styles.variableDialog} aria-labelledby="variable-dialog-title" onCancel={event => { event.preventDefault(); close(); }}>
      <form onSubmit={submit}>
        <h2 id="variable-dialog-title">{variables.some(item => item.id === draft.id) ? "ویرایش متغیر" : "متغیر تازه"}</h2>
        <label className={styles.propertyField}>نام متغیر<input autoFocus placeholder="مثلاً نام گیرنده" value={draft.label} maxLength={120} required onChange={event => setDraft({ ...draft, label: event.target.value })} /></label>
        <details><summary>تنظیمات پیشرفته</summary><label className={styles.propertyField}>کلید پایدار<input dir="ltr" value={draft.key} maxLength={64} required onChange={event => setDraft({ ...draft, key: event.target.value })} /></label></details>
        <label className={styles.propertyField}>مقدار پیش‌فرض<input value={draft.defaultValue ?? ""} maxLength={1000} onChange={event => setDraft({ ...draft, defaultValue: event.target.value || null })} /></label>
        <label><input type="checkbox" checked={draft.required} onChange={event => setDraft({ ...draft, required: event.target.checked })} /> مقدار الزامی است</label>
        <label className={styles.propertyField}>مقدار آزمایشی<input value={sample ?? draft.defaultValue ?? ""} maxLength={1000} onChange={event => setSample(event.target.value)} /></label>
        {error && <p className={styles.dialogError} role="alert">{error}</p>}
        <footer><button className="button" type="button" onClick={close}>انصراف</button><button className="button primary" type="submit">ذخیره</button></footer>
      </form>
    </dialog>}
  </section>;
}
