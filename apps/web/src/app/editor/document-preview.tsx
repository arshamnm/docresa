"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { renderDocument } from "../../../../../packages/renderer/src/index";
import type { DocumentDesign } from "./editor-state";
import { renderOptions, resolveOwnedAsset } from "./document-rendering";
import { IconButton } from "./editor-icon";
import { resolveDefaultPreview } from "./variable-editing";
import styles from "./editor.module.css";

export function DocumentPreview({ design, onClose }: { design: DocumentDesign; onClose: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null);
  const host = useRef<HTMLDivElement>(null);
  const [status, setStatus] = useState<"loading" | "ready" | "error">("loading");
  const values = useMemo(() => resolveDefaultPreview(design.variables), [design.variables]);

  useEffect(() => { if (!dialog.current?.open) dialog.current?.showModal(); }, []);
  useEffect(() => {
    let current = true;
    const target = host.current;
    if (!target) return;
    setStatus("loading");
    target.replaceChildren();
    void renderDocument(design, values, { ...renderOptions, assets: { resolve: resolveOwnedAsset } })
      .then(({ svg }) => {
        if (!current) return;
        svg.setAttribute("aria-label", "پیش‌نمایش سند");
        target.replaceChildren(svg);
        setStatus("ready");
      })
      .catch(() => { if (current) setStatus("error"); });
    return () => { current = false; };
  }, [design, values]);

  return <dialog ref={dialog} className={styles.previewDialog} aria-labelledby="document-preview-title" onClose={onClose}>
    <header className={styles.previewHeader}>
      <h2 id="document-preview-title">پیش نمایش</h2>
      <IconButton icon="close" label="بستن پیش نمایش" onClick={() => dialog.current?.close()} />
    </header>
    <div className={styles.previewStage}>
      {status === "loading" && <p role="status">در حال آماده‌سازی پیش نمایش…</p>}
      {status === "error" && <p role="alert">پیش نمایش آماده نشد. پنجره را ببندید و دوباره تلاش کنید.</p>}
      <div ref={host} className={styles.previewPage} hidden={status !== "ready"} />
    </div>
  </dialog>;
}
