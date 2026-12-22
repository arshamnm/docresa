"use client";

import { useEffect, useRef, useState } from "react";
import { renderDocument, type RenderOptions } from "../../../../../packages/renderer/src/index";
import fontManifest from "../../../../../packages/renderer/fonts/manifest.json";
import type { DocumentDesign } from "./editor-state";
import styles from "./editor.module.css";

type FontEntry = { id: string; codePointRanges: [number, number][] };
const fonts = fontManifest.fonts as unknown as FontEntry[];
const renderOptions: Omit<RenderOptions, "assets"> = {
  supportedFontIds: new Set(fonts.map(font => font.id)),
  fontCodePointRanges: Object.fromEntries(fonts.map(font => [font.id, font.codePointRanges])),
};

async function resolveOwnedAsset(assetId: string): Promise<{ mediaType: string; dataUrl: string }> {
  const response = await fetch(`/api/v1/assets/${encodeURIComponent(assetId)}`, { credentials: "include", cache: "no-store" });
  if (!response.ok) throw new Error(response.status === 404 ? "دارایی در دسترس نیست." : "بارگیری دارایی انجام نشد.");
  const blob = await response.blob();
  const dataUrl = await new Promise<string>((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => typeof reader.result === "string" ? resolve(reader.result) : reject(new Error("خواندن تصویر انجام نشد."));
    reader.onerror = () => reject(new Error("خواندن تصویر انجام نشد."));
    reader.readAsDataURL(blob);
  });
  return { mediaType: response.headers.get("Content-Type")?.split(";")[0] ?? blob.type, dataUrl };
}

export function EditorCanvas({ design, selectedElementId, onSelect }: {
  design: DocumentDesign;
  selectedElementId: string | null;
  onSelect: (id: string | null) => void;
}) {
  const hostRef = useRef<HTMLDivElement>(null);
  const [error, setError] = useState("");

  useEffect(() => {
    let current = true;
    const host = hostRef.current;
    if (!host) return;
    setError("");
    host.replaceChildren();
    void renderDocument(design, {}, { ...renderOptions, assets: { resolve: resolveOwnedAsset } })
      .then(result => {
        if (!current) return;
        result.svg.classList.add(styles.documentSvg);
        result.svg.addEventListener("click", event => {
          const target = event.target;
          if (!(target instanceof Element)) return;
          const item = target.closest<SVGElement>("[data-element-id]");
          onSelect(item?.getAttribute("data-element-id") ?? null);
        });
        host.replaceChildren(result.svg);
      })
      .catch(reason => {
        if (current) setError(reason instanceof Error ? reason.message : "پیش‌نمایش سند آماده نشد.");
      });
    return () => { current = false; };
  }, [design, onSelect]);

  useEffect(() => {
    const host = hostRef.current;
    if (!host) return;
    host.querySelectorAll<SVGElement>("[data-element-id]").forEach(element => {
      element.classList.toggle(styles.selectedElement, element.getAttribute("data-element-id") === selectedElementId);
    });
  }, [selectedElementId]);

  return <div className={styles.canvasFrame}>
    <div ref={hostRef} className={styles.canvasHost} aria-label="بوم طراحی" />
    {error && <p className={styles.canvasError} role="alert">{error}</p>}
  </div>;
}
