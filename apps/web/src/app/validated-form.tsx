"use client";

import { useId, useRef, useState, type ComponentPropsWithoutRef, type FormEvent } from "react";
import { createPortal } from "react-dom";

type Field = HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement;
type ErrorEntry = { field: Field; label: HTMLLabelElement; id: string; message: string };

function messageFor(field: Field) {
  const validity = field.validity;
  if (validity.customError) return field.validationMessage;
  if (validity.valueMissing) return "این فیلد را تکمیل کنید.";
  if (validity.typeMismatch && field instanceof HTMLInputElement && field.type === "email") return "نشانی ایمیل معتبر وارد کنید.";
  if (validity.tooShort && field instanceof HTMLInputElement) return `دست‌کم ${new Intl.NumberFormat("fa-IR").format(field.minLength)} نویسه وارد کنید.`;
  if (validity.tooLong && field instanceof HTMLInputElement) return `حداکثر ${new Intl.NumberFormat("fa-IR").format(field.maxLength)} نویسه وارد کنید.`;
  if (validity.rangeUnderflow || validity.rangeOverflow || validity.stepMismatch || validity.badInput) return "عدد معتبری در بازهٔ مجاز وارد کنید.";
  return "مقدار واردشده معتبر نیست.";
}

function isField(target: EventTarget): target is Field {
  return target instanceof HTMLInputElement || target instanceof HTMLSelectElement || target instanceof HTMLTextAreaElement;
}

export function ValidatedForm(props: ComponentPropsWithoutRef<"form">) {
  const prefix = useId();
  const sequence = useRef(0);
  const entries = useRef(new Map<Field, ErrorEntry>());
  const [errors, setErrors] = useState<ErrorEntry[]>([]);

  function clearField(entry: ErrorEntry) {
    entry.field.removeAttribute("aria-invalid");
    const ids = (entry.field.getAttribute("aria-describedby") ?? "").split(/\s+/).filter(id => id && id !== entry.id);
    if (ids.length) entry.field.setAttribute("aria-describedby", ids.join(" "));
    else entry.field.removeAttribute("aria-describedby");
  }

  function invalid(event: FormEvent<HTMLFormElement>) {
    const field = event.target;
    if (!isField(field)) return;
    event.preventDefault();
    const label = field.closest("label");
    if (!label) return;
    const message = messageFor(field);
    const existing = entries.current.get(field);
    if (existing) entries.current.set(field, { ...existing, message });
    else {
      const id = `${prefix}-error-${sequence.current++}`;
      field.setAttribute("aria-invalid", "true");
      field.setAttribute("aria-describedby", [field.getAttribute("aria-describedby"), id].filter(Boolean).join(" "));
      entries.current.set(field, { field, label, id, message });
    }
    setErrors([...entries.current.values()]);
    if (event.currentTarget.querySelector(":invalid") === field) field.focus();
  }

  function input(event: FormEvent<HTMLFormElement>) {
    // A cross-field error may become valid when a different field changes.
    for (const field of Array.from(event.currentTarget.elements)) {
      if (isField(field) && field.validity.customError) field.setCustomValidity("");
    }
    for (const [field, entry] of entries.current) {
      if (field.validity.valid || !field.isConnected) { clearField(entry); entries.current.delete(field); }
    }
    setErrors([...entries.current.values()]);
  }

  return <form {...props} onInvalidCapture={invalid} onInputCapture={input}>
    {props.children}
    {errors.map(entry => createPortal(<small id={entry.id} className="field-error" role="alert">{entry.message}</small>, entry.label, entry.id))}
  </form>;
}
