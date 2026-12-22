"use client";

import type { Variable } from "../../../../../packages/document-schema/src/generated/document-v1";
import styles from "./editor.module.css";

export function VariableEditor({ variables, referencedIds, sampleValues, samplePreview, add, update, remove, setSampleValue, setSamplePreview }: {
  variables: Variable[];
  referencedIds: Set<string>;
  sampleValues: Record<string, string>;
  samplePreview: boolean;
  add: () => void;
  update: (id: string, next: Partial<Variable>) => void;
  remove: (variable: Variable) => void;
  setSampleValue: (id: string, value: string) => void;
  setSamplePreview: (enabled: boolean) => void;
}) {
  return <section className={styles.layers} aria-label="متغیرهای سند">
    <h2>متغیرهای سند</h2>
    {variables.length === 0 && <p className="muted">هنوز متغیری تعریف نشده است.</p>}
    {variables.map(variable => <div className={styles.propertyField} key={variable.id}>
      <label>کلید «{variable.label}»<input aria-label={`کلید ${variable.label}`} key={`${variable.id}-key`} defaultValue={variable.key} onBlur={event => update(variable.id, { key: event.currentTarget.value })} /></label>
      <label>برچسب نمایشی<input aria-label={`برچسب ${variable.label}`} key={`${variable.id}-label`} defaultValue={variable.label} maxLength={120} onBlur={event => update(variable.id, { label: event.currentTarget.value })} /></label>
      <label>مقدار پیش‌فرض<input aria-label={`پیش‌فرض ${variable.label}`} key={`${variable.id}-default`} defaultValue={variable.defaultValue ?? ""} maxLength={1000} onBlur={event => update(variable.id, { defaultValue: event.currentTarget.value || null })} /></label>
      <label><input aria-label={`الزامی بودن ${variable.label}`} type="checkbox" key={`${variable.id}-required`} defaultChecked={variable.required} onChange={event => update(variable.id, { required: event.currentTarget.checked })} /> مقدار الزامی است</label>
      <label>مقدار آزمایشی<input aria-label={`مقدار آزمایشی ${variable.label}`} value={sampleValues[variable.id] ?? variable.defaultValue ?? ""} onChange={event => setSampleValue(variable.id, event.currentTarget.value)} /></label>
      <p className="muted">کلید پایدار: {variable.key} · {referencedIds.has(variable.id) ? "در متن استفاده شده" : "هنوز در متن نیست"}</p>
      <button className="text-button danger-text" type="button" onClick={() => remove(variable)}>حذف متغیر</button>
    </div>)}
    <button className="button" type="button" disabled={variables.length >= 100} onClick={add}>＋ افزودن متغیر</button>
    <label><input aria-label="پیش‌نمایش مقدار آزمایشی" type="checkbox" checked={samplePreview} onChange={event => setSamplePreview(event.currentTarget.checked)} /> پیش‌نمایش مقدار آزمایشی</label>
    <p className="muted">مقادیر آزمایشی فقط برای نشست فعلی‌اند و در سند ذخیره نمی‌شوند.</p>
  </section>;
}
