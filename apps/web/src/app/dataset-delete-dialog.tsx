"use client";

import { useEffect, useRef } from "react";

export function DatasetDeleteDialog({ name, busy, error, dirty = false, onCancel, onConfirm }: {
  name: string; busy: boolean; error: string; dirty?: boolean; onCancel: () => void; onConfirm: () => void;
}) {
  const dialog = useRef<HTMLDialogElement>(null);
  useEffect(() => { if (!dialog.current?.open) dialog.current?.showModal(); }, []);
  return <dialog ref={dialog} className="confirm-dialog" aria-labelledby="dataset-delete-title"
    onCancel={event => { event.preventDefault(); if (!busy) onCancel(); }}>
    <h2 id="dataset-delete-title">حذف مجموعه‌داده؟</h2>
    <p>«{name}» از فضای کار حذف می‌شود. نسخه‌های استفاده‌شده در پردازش‌های قبلی ممکن است در تاریخچه باقی بمانند.</p>
    {dirty && <p>تغییرهای ذخیره‌نشده نیز از دست می‌روند.</p>}
    {error && <p role="alert">{error}</p>}
    <div className="actions"><button className="button danger" type="button" disabled={busy} onClick={onConfirm}>{busy ? "در حال حذف…" : "حذف مجموعه‌داده"}</button>
      <button className="button" type="button" autoFocus disabled={busy} onClick={onCancel}>انصراف</button></div>
  </dialog>;
}
