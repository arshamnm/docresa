"use client";

import Link from "next/link";
import { useEffect, useState } from "react";
import { Brand, Notice, PrimaryButton } from "./components";

export default function HomePage() {
  const [state, setState] = useState<"checking" | "authenticated" | "anonymous" | "error">("checking");
  async function checkSession() {
    setState("checking");
    try {
      const response = await fetch("/api/v1/documents?limit=1", { credentials: "include", cache: "no-store" });
      setState(response.ok ? "authenticated" : response.status === 401 || response.status === 403 ? "anonymous" : "error");
    } catch { setState("error"); }
  }
  useEffect(() => { void checkSession(); }, []);
  const destination = state === "authenticated" ? "/workspace" : "/login?returnTo=%2Fworkspace";
  return <main className="landing-page"><header><Brand /></header><section className="landing-content"><div className="landing-mark" aria-hidden="true"><span>د</span></div><h1>داک‌رسا</h1><p>طرح‌های خود را بسازید و آمادهٔ استفاده کنید.</p>{state === "error" && <Notice error>بررسی نشست انجام نشد. اتصال را بررسی کنید و دوباره تلاش کنید.</Notice>}{state === "checking" ? <PrimaryButton disabled>در حال بررسی نشست…</PrimaryButton> : state === "error" ? <button className="button primary" onClick={() => void checkSession()}>تلاش دوباره</button> : <Link className="button primary start-button" href={destination}>شروع طراحی</Link>}</section></main>;
}
