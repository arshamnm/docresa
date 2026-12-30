"use client";

import { useLayoutEffect, useRef } from "react";
import type { Variable } from "../../../../packages/document-schema/src/generated/document-v1";

export type FilenamePart = { text: string; variableId: null } | { text: null; variableId: string };

export function FilenameTemplateEditor({ parts, variables, onChange }: {
  parts: FilenamePart[]; variables: Variable[]; onChange: (parts: FilenamePart[]) => void;
}) {
  const editor = useRef<HTMLDivElement>(null);
  const selection = useRef<Range | null>(null);
  const signature = useRef("");
  const composing = useRef(false);

  function chip(id: string) {
    const node = document.createElement("span");
    node.dataset.variableId = id; node.contentEditable = "false";
    node.className = "filename-variable";
    node.textContent = variables.find(variable => variable.id === id)?.label ?? id;
    return node;
  }
  useLayoutEffect(() => {
    const root = editor.current, next = JSON.stringify(parts);
    if (!root || signature.current === next) return;
    root.replaceChildren(...parts.map(part => part.variableId ? chip(part.variableId) : document.createTextNode(part.text ?? "")));
    signature.current = next; selection.current = null;
  // Keep the caret when changes are echoed by the parent.
  }, [parts]);

  function remember() {
    const current = window.getSelection();
    if (current?.rangeCount && editor.current?.contains(current.getRangeAt(0).commonAncestorContainer)) selection.current = current.getRangeAt(0).cloneRange();
  }
  function emit() {
    const result: FilenamePart[] = [];
    function visit(node: Node) {
      if (node instanceof HTMLElement && node.dataset.variableId) { result.push({ text: null, variableId: node.dataset.variableId }); return; }
      if (node.nodeType === Node.TEXT_NODE) {
        const value = node.textContent ?? "", last = result.at(-1);
        if (value && last?.variableId === null) last.text += value;
        else if (value) result.push({ text: value, variableId: null });
      } else node.childNodes.forEach(visit);
    }
    editor.current?.childNodes.forEach(visit);
    signature.current = JSON.stringify(result); onChange(result); remember();
  }
  function insert(node: Node) {
    const root = editor.current;
    if (!root) return;
    const range = selection.current && root.contains(selection.current.commonAncestorContainer) ? selection.current.cloneRange() : document.createRange();
    if (!selection.current || !root.contains(range.commonAncestorContainer)) { range.selectNodeContents(root); range.collapse(false); }
    range.deleteContents(); range.insertNode(node); range.setStartAfter(node); range.collapse(true);
    root.focus(); const current = window.getSelection(); current?.removeAllRanges(); current?.addRange(range); emit();
  }
  return <div className="filename-template">
    <div ref={editor} className="filename-editor" role="textbox" aria-label="قالب نام فایل‌ها" data-placeholder="نام فایل را بنویسید یا متغیر اضافه کنید" dir="rtl" contentEditable suppressContentEditableWarning
      onInput={() => { if (!composing.current) emit(); }} onCompositionStart={() => { composing.current = true; }}
      onCompositionEnd={() => { composing.current = false; emit(); }} onMouseUp={remember} onKeyUp={remember} onBlur={remember}
      onKeyDown={event => { if (event.key === "Enter" && !event.nativeEvent.isComposing) event.preventDefault(); }}
      onPaste={event => { event.preventDefault(); remember(); insert(document.createTextNode(event.clipboardData.getData("text/plain").replace(/[\r\n]+/g, " "))); }} />
    {variables.length > 0 && <div className="filename-variables" aria-label="افزودن متغیر">
      {variables.map(variable => <button type="button" className="filename-variable" key={variable.id} onMouseDown={event => event.preventDefault()}
        onClick={() => insert(chip(variable.id))}>＋ {variable.label}</button>)}
    </div>}
  </div>;
}
