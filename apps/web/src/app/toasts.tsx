"use client";

import { Children, createContext, isValidElement, useCallback, useContext, useEffect, useRef, useState, type ReactNode } from "react";
import { toastDuration } from "./toast-timing";

type Toast = { id: number; content: ReactNode; length: number; error: boolean };
const ToastContext = createContext<{ add: (toast: Omit<Toast, "id">) => number; remove: (id: number) => void } | null>(null);

function textLength(content: ReactNode): number {
  return Children.toArray(content).reduce<number>((length, child) => {
    if (typeof child === "string" || typeof child === "number") return length + String(child).length;
    if (isValidElement<{ children?: ReactNode }>(child)) return length + textLength(child.props.children);
    return length;
  }, 0);
}

function ToastItem({ toast, remove }: { toast: Toast; remove: (id: number) => void }) {
  const [paused, setPaused] = useState(false);
  useEffect(() => {
    if (paused) return;
    const timer = window.setTimeout(() => remove(toast.id), toastDuration(toast.length));
    return () => window.clearTimeout(timer);
  }, [paused, remove, toast.id, toast.length]);
  return <div className={`toast${toast.error ? " toast-error" : ""}`}
    onMouseEnter={() => setPaused(true)} onMouseLeave={() => setPaused(false)}
    onFocus={() => setPaused(true)} onBlur={event => { if (!event.currentTarget.contains(event.relatedTarget)) setPaused(false); }}>
    <div role={toast.error ? "alert" : "status"}>{toast.content}</div>
    <button type="button" aria-label="بستن پیام" onClick={() => remove(toast.id)}>×</button>
  </div>;
}

export function ToastProvider({ children }: { children: ReactNode }) {
  const [toasts, setToasts] = useState<Toast[]>([]);
  const nextId = useRef(0);
  const add = useCallback((toast: Omit<Toast, "id">) => {
    const id = ++nextId.current;
    setToasts(current => [...current, { ...toast, id }]);
    return id;
  }, []);
  const remove = useCallback((id: number) => setToasts(current => current.filter(toast => toast.id !== id)), []);
  return <ToastContext.Provider value={{ add, remove }}>{children}
    <div className="toast-stack" dir="rtl">{toasts.map(toast => <ToastItem key={toast.id} toast={toast} remove={remove} />)}</div>
  </ToastContext.Provider>;
}

export function ToastNotice({ children, error }: { children: ReactNode; error: boolean }) {
  const context = useContext(ToastContext);
  const add = context?.add, remove = context?.remove;
  const contentRef = useRef(children);
  contentRef.current = children;
  const length = textLength(children);
  // Text changes should issue a fresh toast even when their lengths match.
  const signature = Children.toArray(children).map(child => typeof child === "string" || typeof child === "number" ? String(child) : String(child)).join("");
  useEffect(() => {
    if (!add || !remove) return;
    const id = add({ content: contentRef.current, length, error });
    return () => remove(id);
  }, [add, remove, signature, length, error]);
  return null;
}
