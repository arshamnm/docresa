"use client";

import Link from "next/link";
import Image from "next/image";
import { useRouter } from "next/navigation";
import { useEffect, useRef, useState, type MouseEventHandler } from "react";
import { csrfFetch } from "../api/csrf";
import { ToastNotice } from "./toasts";
import { requestLeave } from "./leave-guard";

export function Brand({ onClick }: { onClick?: MouseEventHandler<HTMLAnchorElement> }) {
  return <Link className="brand" href="/" onClick={onClick} aria-label="داک‌رسا، صفحهٔ آغاز"><Image src="/logo.svg" alt="" width={40} height={40} priority />داک‌رسا</Link>;
}

export function PublicFrame({ children }: { children: React.ReactNode }) {
  return <main className="public-frame"><header className="public-top"><Brand /></header><section className="public-content">{children}</section></main>;
}

const workspaceIcons = {
  documents: "M6 3h8l4 4v14H6z M14 3v5h4 M9 12h6 M9 16h6",
  datasets: "M4 5h16v14H4z M4 10h16 M4 15h16 M10 5v14",
  generation: "M12 3l2.4 6.6L21 12l-6.6 2.4L12 21l-2.4-6.6L3 12l6.6-2.4z",
  batches: "M3 12a9 9 0 1 0 3-6.7 M3 4v5h5 M12 7v5l3 2",
  account: "M16 8a4 4 0 1 1-8 0 4 4 0 0 1 8 0z M4 21v-2a8 8 0 0 1 16 0v2",
  rail: "M3 5h18v14H3z M15 5v14",
} as const;

function WorkspaceIcon({ name }: { name: keyof typeof workspaceIcons }) {
  return <svg aria-hidden="true" width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round"><path d={workspaceIcons[name]} /></svg>;
}

export function WorkspaceFrame({ children, active = "documents" }: { children: React.ReactNode; active?: string }) {
  const router = useRouter();
  const [busy, setBusy] = useState(false);
  const [logoutError, setLogoutError] = useState("");
  const [collapsed, setCollapsed] = useState<boolean | null>(null);
  const railPreference = useRef<boolean | null>(null);
  useEffect(() => {
    const media = matchMedia("(max-width: 760px)");
    try {
      const value = localStorage.getItem("docresa-rail");
      railPreference.current = value === "collapsed" ? true : value === "expanded" ? false : null;
    } catch { /* Storage may be unavailable. */ }
    const sync = () => setCollapsed(railPreference.current ?? media.matches);
    const onStorage = (event: StorageEvent) => {
      if (event.key !== "docresa-rail" && event.key !== null) return;
      railPreference.current = event.newValue === "collapsed" ? true : event.newValue === "expanded" ? false : null;
      sync();
    };
    sync();
    media.addEventListener("change", sync);
    window.addEventListener("storage", onStorage);
    return () => { media.removeEventListener("change", sync); window.removeEventListener("storage", onStorage); };
  }, []);
  function toggleRail() {
    const next = !(collapsed ?? matchMedia("(max-width: 760px)").matches);
    railPreference.current = next;
    setCollapsed(next);
    try { localStorage.setItem("docresa-rail", next ? "collapsed" : "expanded"); } catch { /* Storage may be unavailable. */ }
  }
  async function logout() {
    if (!await requestLeave()) return;
    setBusy(true);
    try {
      const response = await csrfFetch("/auth/logout", { method: "POST" });
      if (response.ok) router.replace("/login");
      else { setLogoutError("خروج انجام نشد. اتصال را بررسی کنید و دوباره تلاش کنید."); setBusy(false); }
    } catch { setLogoutError("خروج انجام نشد. اتصال را بررسی کنید و دوباره تلاش کنید."); setBusy(false); }
  }
  const nav = [
    ["documents", "/workspace", "سندها"],
    ["datasets", "/workspace/datasets", "مجموعه‌داده‌ها"],
    ["generation", "/workspace/generation", "تنظیم تولید"],
    ["batches", "/workspace/batches", "تاریخچهٔ تولید"],
    ["account", "/workspace/account", "حساب کاربری"],
  ] as const;
  return <main className="app-frame">
    <header className="app-top"><Brand /><div className="top-actions"><Link href="/workspace/account" className="account-chip"><span className="avatar">د</span><span>حساب کاربری</span></Link><button className="text-button" onClick={logout} disabled={busy}>{busy ? "در حال خروج…" : "خروج"}</button></div></header>
    {logoutError && <div className="shell-notice"><Notice error>{logoutError}</Notice></div>}
    <div className="workspace-layout" data-rail={collapsed === null ? "auto" : collapsed ? "collapsed" : "expanded"}>
      <nav className="side-nav" aria-label="بخش‌های فضای کار">
        <button className="rail-toggle" type="button" onClick={toggleRail} aria-expanded={collapsed === null ? undefined : !collapsed} aria-label={collapsed ? "باز کردن نوار کناری" : "جمع کردن نوار کناری"} title={collapsed ? "باز کردن نوار کناری" : "جمع کردن نوار کناری"}><WorkspaceIcon name="rail" /><span className="rail-label">نوار کناری</span></button>
        {nav.map(([key, href, label]) => <Link key={key} className={active === key ? "selected" : ""} href={href} aria-label={label} aria-current={active === key ? "page" : undefined} title={label} onClick={() => { if (!collapsed && matchMedia("(max-width: 760px)").matches) toggleRail(); }}><WorkspaceIcon name={key} /><span className="rail-label">{label}</span></Link>)}
      </nav>
      <section className="workspace-main">{children}</section>
    </div>
  </main>;
}

export function Notice({ children, error = false, inline = false }: { children: React.ReactNode; error?: boolean; inline?: boolean }) {
  if (inline || error) return <div className={`notice${error ? " error" : ""}`} role={error ? "alert" : undefined}>{children}</div>;
  return <ToastNotice error={error}>{children}</ToastNotice>;
}

export function Heading({ title, description }: { title: string; description?: string }) {
  return <div className="page-heading"><div><h1>{title}</h1>{description && <p>{description}</p>}</div></div>;
}

export function PrimaryButton({ children, disabled, type = "submit", onClick }: { children: React.ReactNode; disabled?: boolean; type?: "button" | "submit"; onClick?: () => void }) {
  return <button className="button primary" type={type} disabled={disabled} onClick={onClick}>{children}</button>;
}
