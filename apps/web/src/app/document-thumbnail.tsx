"use client";

import { useEffect, useRef, useState } from "react";
import { loadDocument } from "../api/documents";
import { renderDocument } from "../../../../packages/renderer/src/index";
import { renderOptions, resolveOwnedAsset } from "./editor/document-rendering";
import { resolveDefaultPreview } from "./editor/variable-editing";

export function DocumentThumbnail({ id }: { id: string }) {
  const host = useRef<HTMLDivElement>(null);
  const [failed, setFailed] = useState(false);
  const [ratio, setRatio] = useState("210 / 297");
  useEffect(() => {
    const target = host.current;
    if (!target) return;
    let current = true;
    let started = false;
    async function render() {
      if (started) return;
      started = true;
      try {
        const { design } = await loadDocument(id);
        const { svg, widthPx, heightPx } = await renderDocument(design, resolveDefaultPreview(design.variables), { ...renderOptions, assets: { resolve: resolveOwnedAsset } });
        if (current) {
          setRatio(`${widthPx} / ${heightPx}`);
          svg.setAttribute("aria-hidden", "true");
          target?.replaceChildren(svg);
        }
      } catch { if (current) setFailed(true); }
    }
    const observer = new IntersectionObserver(entries => {
      if (entries.some(entry => entry.isIntersecting)) { observer.disconnect(); void render(); }
    }, { rootMargin: "200px" });
    observer.observe(target);
    return () => { current = false; observer.disconnect(); target.replaceChildren(); };
  }, [id]);
  return <div className="gallery-preview" style={{ aspectRatio: ratio }} aria-hidden="true"><div className="gallery-paper" ref={host} />{failed && <span className="preview-unavailable">پیش‌نمایش در دسترس نیست</span>}</div>;
}
