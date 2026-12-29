"use client";

import { useRouter } from "next/navigation";
import { useEffect, useRef, useState } from "react";

let activeGuard: (() => Promise<boolean>) | null = null;
export async function requestLeave() { return activeGuard ? await activeGuard() : true; }

export function useLeaveGuard(isDirty: () => boolean, flush: () => Promise<boolean>) {
  const router = useRouter();
  const callbacks = useRef({ isDirty, flush });
  callbacks.current = { isDirty, flush };
  const dialog = useRef<HTMLDialogElement>(null);
  const pending = useRef<((value: boolean) => void) | null>(null);
  const checking = useRef<Promise<boolean> | null>(null);
  const [failed, setFailed] = useState(false);
  const [retrying, setRetrying] = useState(false);
  useEffect(() => {
    let bypass = false;
    const check = () => {
      if (!callbacks.current.isDirty()) return Promise.resolve(true);
      if (checking.current) return checking.current;
      const work = (async () => {
        try { if (await callbacks.current.flush()) return true; } catch { /* Offer recovery below. */ }
        setFailed(true);
        const answer = new Promise<boolean>(resolve => { pending.current = resolve; });
        dialog.current?.showModal();
        return await answer;
      })();
      checking.current = work;
      void work.finally(() => { checking.current = null; });
      return work;
    };
    activeGuard = check;
    const url = window.location.href, state = history.state;
    const click = (event: MouseEvent) => {
      if (!callbacks.current.isDirty() || event.defaultPrevented || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
      const anchor = (event.target as globalThis.Element | null)?.closest?.("a[href]") as HTMLAnchorElement | null;
      if (!anchor || anchor.target || anchor.download || anchor.origin !== location.origin ||
          (anchor.pathname === location.pathname && anchor.search === location.search)) return;
      event.preventDefault(); event.stopImmediatePropagation();
      void check().then(ok => { if (ok) router.push(anchor.pathname + anchor.search + anchor.hash); });
    };
    const pop = (event: PopStateEvent) => {
      if (bypass) { bypass = false; return; }
      if (!callbacks.current.isDirty()) return;
      event.stopImmediatePropagation();
      history.pushState(state, "", url);
      void check().then(ok => { if (ok) { bypass = true; history.back(); } });
    };
    // Navigation events precede Next's popstate handler on supporting browsers.
    const navigation = (window as Window & { navigation?: EventTarget }).navigation;
    const navigate = (event: Event) => {
      const traversal = event as Event & { navigationType?: string; destination?: { sameDocument: boolean } };
      if (bypass || traversal.navigationType !== "traverse" || !traversal.destination?.sameDocument ||
          !event.cancelable || !callbacks.current.isDirty()) return;
      event.preventDefault();
      void check().then(ok => { if (ok) { bypass = true; history.back(); } });
    };
    const unload = (event: BeforeUnloadEvent) => {
      if (callbacks.current.isDirty()) { event.preventDefault(); event.returnValue = ""; }
    };
    document.addEventListener("click", click, true);
    window.addEventListener("popstate", pop, true);
    navigation?.addEventListener("navigate", navigate);
    window.addEventListener("beforeunload", unload);
    return () => {
      if (activeGuard === check) activeGuard = null;
      document.removeEventListener("click", click, true);
      window.removeEventListener("popstate", pop, true);
      navigation?.removeEventListener("navigate", navigate);
      window.removeEventListener("beforeunload", unload);
      pending.current?.(false); pending.current = null;
    };
  }, [router]);
  function finish(value: boolean) {
    dialog.current?.close(); setFailed(false);
    const resolve = pending.current; pending.current = null; resolve?.(value);
  }
  async function retry() {
    setRetrying(true);
    try { if (await callbacks.current.flush()) finish(true); } catch { /* Keep the recovery dialog open. */ }
    finally { setRetrying(false); }
  }
  return <dialog ref={dialog} className="confirm-dialog" aria-labelledby="leave-guard-title" onCancel={event => { event.preventDefault(); finish(false); }}>
    {failed && <><h2 id="leave-guard-title">تغییرها ذخیره نشدند</h2>
      <p>تغییرهای شما هنوز در این صفحه هستند. دوباره تلاش کنید یا در صفحه بمانید.</p>
      <div className="actions"><button className="button primary" type="button" disabled={retrying} onClick={() => void retry()}>تلاش دوباره</button>
        <button className="button" type="button" onClick={() => finish(false)}>ماندن در صفحه</button>
        <button className="button danger" type="button" disabled={retrying} onClick={() => finish(true)}>صرف‌نظر از تغییرها و خروج</button></div></>}
  </dialog>;
}
