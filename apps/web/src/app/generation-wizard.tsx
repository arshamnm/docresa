"use client";

import Link from "next/link";

const steps = ["انتخاب سند", "تنظیم داده‌ها", "تنظیم پردازش", "پردازش"];

export function WizardFrame({ step, children, preview, footer }: {
  step: number; children: React.ReactNode; preview?: React.ReactNode; footer?: React.ReactNode;
}) {
  return <main className="wizard" dir="rtl">
    <header className="wizard-header">
      <Link className="button" href="/workspace">بازگشت به فضای کار</Link>
      <nav aria-label="مراحل تولید" className="wizard-steps"><ol>
        {steps.map((label, index) => <li key={label} aria-current={index === step ? "step" : undefined} data-state={index < step ? "done" : index === step ? "current" : "next"}>
          <span className="wizard-dot" aria-hidden="true">{index < step ? "✓" : new Intl.NumberFormat("fa-IR").format(index + 1)}</span><span>{label}</span>
        </li>)}
      </ol></nav>
      <strong>تولید گروهی</strong>
    </header>
    {preview !== undefined ? <div className="wizard-workspace">
      <div className="wizard-stage" dir="ltr">{preview}</div>
      <aside className="wizard-panel" dir="rtl">
        <div className="wizard-panel-content">{children}</div>
        {footer && <div className="wizard-panel-footer">{footer}</div>}
      </aside>
    </div> : <div className="wizard-body">{children}</div>}
  </main>;
}

export function WizardDocumentPreview({ design }: { design: import("../../../../packages/document-schema/src/generated/document-v1").DocresaDocumentV1 }) {
  const host = useRefPreview(design);
  return <div className="wizard-paper" ref={host} role="img" aria-label="پیش‌نمایش سند" />;
}

import { useEffect, useRef } from "react";
import { renderDocument } from "../../../../packages/renderer/src/index";
import { renderOptions, resolveOwnedAsset } from "./editor/document-rendering";
import { resolveDefaultPreview } from "./editor/variable-editing";

function useRefPreview(design: import("../../../../packages/document-schema/src/generated/document-v1").DocresaDocumentV1) {
  const host = useRef<HTMLDivElement>(null);
  useEffect(() => {
    let active = true;
    const target = host.current;
    if (!target) return;
    target.textContent = "در حال آماده‌سازی پیش‌نمایش…";
    void renderDocument(design, resolveDefaultPreview(design.variables), { ...renderOptions, assets: { resolve: resolveOwnedAsset } })
      .then(({ svg }) => { if (active) target.replaceChildren(svg); })
      .catch(() => { if (active) target.textContent = "پیش‌نمایش در دسترس نیست."; });
    return () => { active = false; };
  }, [design]);
  return host;
}
