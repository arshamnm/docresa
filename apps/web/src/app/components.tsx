"use client";

import Link from "next/link";
import Image from "next/image";
import { useRouter } from "next/navigation";
import { useState, type MouseEventHandler } from "react";
import { csrfFetch } from "../api/csrf";
import { ToastNotice } from "./toasts";
import { requestLeave } from "./leave-guard";

export function Brand({ onClick }: { onClick?: MouseEventHandler<HTMLAnchorElement> }) {
  return <Link className="brand" href="/" onClick={onClick} aria-label="داک‌رسا، صفحهٔ آغاز"><Image src="/logo.svg" alt="" width={40} height={40} priority />داک‌رسا</Link>;
}

export function PublicFrame({ children }: { children: React.ReactNode }) {
  return <main className="public-frame"><header className="public-top"><Brand /></header><section className="public-content">{children}</section></main>;
}

export function WorkspaceFrame({ children, active = "documents" }: { children: React.ReactNode; active?: string }) {
  const router = useRouter();
  const [busy, setBusy] = useState(false);
  const [logoutError, setLogoutError] = useState("");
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
    ["documents", "/workspace", "▤", "سندها"],
    ["datasets", "/workspace/datasets", "▦", "مجموعه‌داده‌ها"],
    ["generation", "/workspace/generation", "◇", "تنظیم تولید"],
    ["batches", "/workspace/batches", "◷", "تاریخچهٔ تولید"],
    ["account", "/workspace/account", "◉", "حساب کاربری"],
  ];
  return <main className="app-frame"><header className="app-top"><Brand /><div className="top-actions"><Link href="/workspace/account" className="account-chip"><span className="avatar">د</span><span>حساب کاربری</span></Link><button className="text-button" onClick={logout} disabled={busy}>{busy ? "در حال خروج…" : "خروج"}</button></div></header>{logoutError && <div className="shell-notice"><Notice error>{logoutError}</Notice></div>}<div className="workspace-layout"><nav className="side-nav" aria-label="بخش‌های فضای کار">{nav.map(([key, href, icon, label]) => <Link key={key} className={active === key ? "selected" : ""} href={href}><span aria-hidden="true">{icon}</span>{label}</Link>)}</nav><section className="workspace-main">{children}</section></div></main>;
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
