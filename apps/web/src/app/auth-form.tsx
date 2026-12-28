"use client";
import { ValidatedForm } from "./validated-form";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { type FormEvent, useEffect, useState } from "react";
import { csrfFetch } from "../api/csrf";
import { Heading, Notice, PrimaryButton, PublicFrame } from "./components";

type Mode = "login" | "signup" | "forgot" | "reset" | "confirm";
type AuthReply = { message?: string; returnTo?: string; confirmationRequired?: boolean };
type Capabilities = { registrationEnabled: boolean; recoveryEnabled: boolean };

function safeDestination(value: string | null) {
  if (!value || !value.startsWith("/") || value.startsWith("//") || value.includes("\\")) return "/workspace";
  try { const url = new URL(value, window.location.origin); return url.origin === window.location.origin ? `${url.pathname}${url.search}${url.hash}` : "/workspace"; }
  catch { return "/workspace"; }
}

async function post(path: string, body: unknown) {
  const response = await csrfFetch(path, { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body) });
  let payload: AuthReply = {};
  try { payload = await response.json(); } catch { /* no body */ }
  if (!response.ok) {
    if (response.status === 429) throw new Error("تعداد درخواست‌ها زیاد است. کمی بعد دوباره تلاش کنید.");
    if (response.status === 401) throw new Error("ایمیل یا گذرواژه معتبر نیست؛ اگر حساب تازه ساخته‌اید، وضعیت تأیید ایمیل را بررسی کنید.");
    if (response.status === 403) throw new Error("این امکان در پیکربندی فعلی فعال نیست.");
    throw new Error(payload.message || "درخواست انجام نشد. دوباره تلاش کنید.");
  }
  return payload;
}

export function AuthForm({ mode }: { mode: Mode }) {
  const router = useRouter();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [returnTo, setReturnTo] = useState("/workspace");
  const [email, setEmail] = useState("");
  const [token, setToken] = useState("");
  const [capabilities, setCapabilities] = useState<Capabilities>({ registrationEnabled: true, recoveryEnabled: true });
  const [resendBusy, setResendBusy] = useState(false);
  const [authChecked, setAuthChecked] = useState(mode !== "login" && mode !== "signup");

  useEffect(() => {
    const query = new URLSearchParams(window.location.search);
    const destination = safeDestination(query.get("returnTo"));
    setReturnTo(destination);
    setEmail(query.get("email") ?? "");
    setToken(query.get("token") ?? "");
    void fetch("/api/v1/capabilities", { cache: "no-store" }).then(response => response.ok ? response.json() as Promise<Capabilities> : null).then(value => { if (value) setCapabilities(value); }).catch(() => undefined);
    if (mode === "login" || mode === "signup") {
      void fetch("/api/v1/documents?limit=1", { credentials: "include", cache: "no-store" }).then(response => {
        if (response.ok) router.replace(destination);
        else setAuthChecked(true);
      }).catch(() => { setAuthChecked(true); setError("بررسی نشست کامل نشد؛ در صورت اختلال، ورود را دوباره امتحان کنید."); });
    }
  }, [mode, router]);

  const config: Record<Mode, { title: string; description?: string }> = {
    login: { title: "ورود به حساب", description: "برای ادامه به فضای شخصی خود وارد شوید." },
    signup: { title: "ساخت حساب", description: "حساب شخصی خود را برای نگهداری طرح‌ها بسازید." },
    forgot: { title: "بازیابی گذرواژه", description: "نشانی ایمیل حساب را وارد کنید." },
    reset: { title: "انتخاب گذرواژهٔ تازه", description: "پیوند بازیابی پس از یک ساعت منقضی می‌شود." },
    confirm: { title: "تأیید ایمیل", description: "وضعیت پیوند تأیید حساب را بررسی کنید." },
  };

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); setBusy(true); setError(""); setNotice("");
    const data = new FormData(event.currentTarget);
    const formEmail = String(data.get("email") ?? email).trim();
    const password = String(data.get("password") ?? "");
    try {
      if (mode === "login") {
        const result = await post("/auth/login", { email: formEmail, password, returnTo });
        router.replace(safeDestination(result.returnTo ?? returnTo));
      } else if (mode === "signup") {
        if (password !== data.get("confirmPassword")) {
          const confirmation = event.currentTarget.elements.namedItem("confirmPassword") as HTMLInputElement;
          confirmation.setCustomValidity("تکرار گذرواژه یکسان نیست.");
          event.currentTarget.reportValidity();
          return;
        }
        const result = await post("/auth/register", { email: formEmail, password, displayName: String(data.get("displayName") ?? "").trim() || null, returnTo });
        if (result.confirmationRequired) setNotice("اگر بتوانیم حساب را ایجاد کنیم، راهنمای تأیید به ایمیل شما فرستاده می‌شود. پس از تأیید می‌توانید وارد شوید.");
        else router.replace(safeDestination(result.returnTo ?? returnTo));
      } else if (mode === "forgot") {
        await post("/auth/password/forgot", { email: formEmail });
        setNotice("اگر حسابی با این نشانی وجود داشته باشد، راهنمای بازیابی ارسال می‌شود.");
      } else if (mode === "reset") {
        if (password !== data.get("confirmPassword")) {
          const confirmation = event.currentTarget.elements.namedItem("confirmPassword") as HTMLInputElement;
          confirmation.setCustomValidity("تکرار گذرواژه یکسان نیست.");
          event.currentTarget.reportValidity();
          return;
        }
        await post("/auth/password/reset", { email: formEmail, token, newPassword: password });
        setNotice("گذرواژه تغییر کرد. اکنون می‌توانید وارد شوید.");
      } else {
        await post("/auth/confirmation/complete", { email: formEmail, token });
        setNotice("نشانی ایمیل تأیید شد. اکنون می‌توانید وارد شوید.");
      }
    } catch (reason) { setError(reason instanceof Error ? reason.message : "درخواست انجام نشد."); }
    finally { setBusy(false); }
  }

  async function resendConfirmation() {
    setResendBusy(true); setError("");
    try { await post("/auth/confirmation/request", { email: email.trim() }); setNotice("اگر حساب تأییدنشده‌ای با این نشانی وجود داشته باشد، راهنمای تازه ارسال می‌شود."); }
    catch (reason) { setError(reason instanceof Error ? reason.message : "ارسال راهنما انجام نشد."); }
    finally { setResendBusy(false); }
  }

  const disabled = (mode === "signup" && !capabilities.registrationEnabled) || ((mode === "forgot" || mode === "reset") && !capabilities.recoveryEnabled);

  return <PublicFrame><div className="auth-card"><Heading title={config[mode].title} description={config[mode].description} />
    {!authChecked && <p className="muted" role="status">در حال بررسی نشست…</p>}
    {error && <Notice error>{error}</Notice>}{notice && <Notice>{notice}</Notice>}
    {disabled && <Notice>این امکان در پیکربندی فعلی فعال نیست. برای ادامه با مسیر ورود اقدام کنید.</Notice>}
    {mode === "confirm" && (!email || !token) && <><Notice error>پیوند تأیید ناقص یا نامعتبر است. برای دریافت راهنمای تازه، نشانی ایمیل را وارد کنید.</Notice><ValidatedForm className="stack-form" onSubmit={event => { event.preventDefault(); void resendConfirmation(); }}><label>ایمیل<input type="email" required maxLength={320} value={email} onChange={event => setEmail(event.target.value)} /></label><PrimaryButton disabled={resendBusy}>{resendBusy ? "در حال ارسال…" : "ارسال راهنمای تازه"}</PrimaryButton></ValidatedForm></>}
    {authChecked && !disabled && (mode !== "confirm" || (email && token)) && <ValidatedForm className="stack-form" onSubmit={submit}>
      {mode === "signup" && <label>نام نمایشی <input name="displayName" maxLength={100} autoComplete="name" /></label>}
      {mode !== "reset" && mode !== "confirm" && <label>ایمیل <input name="email" type="email" required maxLength={320} autoComplete="email" value={email} onChange={event => setEmail(event.target.value)} /></label>}
      {(mode === "reset" || mode === "confirm") && <label>ایمیل <input name="email" type="email" required value={email} onChange={event => setEmail(event.target.value)} /></label>}
      {(mode === "login" || mode === "signup" || mode === "reset") && <label>{mode === "reset" ? "گذرواژهٔ تازه" : "گذرواژه"}<input name="password" type="password" required minLength={12} maxLength={128} autoComplete={mode === "login" ? "current-password" : "new-password"} /><small>گذرواژه باید دست‌کم ۱۲ نویسه داشته باشد.</small></label>}
      {(mode === "signup" || mode === "reset") && <label>تکرار گذرواژه<input name="confirmPassword" type="password" required minLength={12} maxLength={128} autoComplete="new-password" /></label>}
      <PrimaryButton disabled={busy}>{busy ? "در حال انجام…" : ({ login: "ورود", signup: "ساخت حساب", forgot: "ارسال راهنما", reset: "تغییر گذرواژه", confirm: "تأیید ایمیل" } as const)[mode]}</PrimaryButton>
    </ValidatedForm>}
    {mode === "login" && <div className="auth-links">{capabilities.registrationEnabled && <Link href={`/signup?returnTo=${encodeURIComponent(returnTo)}`}>ساخت حساب</Link>}{capabilities.recoveryEnabled && <Link href="/forgot-password">فراموشی گذرواژه</Link>}</div>}
    {mode === "signup" && <p className="form-foot">حساب دارید؟ <Link href={`/login?returnTo=${encodeURIComponent(returnTo)}`}>وارد شوید</Link></p>}
    {mode === "signup" && notice && email && <button className="text-button" type="button" disabled={resendBusy} onClick={() => void resendConfirmation()}>{resendBusy ? "در حال ارسال…" : "ارسال دوبارهٔ راهنمای تأیید"}</button>}
    {(mode === "forgot" || mode === "reset" || mode === "confirm") && <p className="form-foot"><Link href={`/login?returnTo=${encodeURIComponent(returnTo)}`}>بازگشت به ورود</Link></p>}
    {mode === "signup" && <p className="form-foot"><Link href="/privacy">حریم خصوصی</Link> · <Link href="/acceptable-use">استفادهٔ مجاز</Link></p>}
  </div></PublicFrame>;
}
