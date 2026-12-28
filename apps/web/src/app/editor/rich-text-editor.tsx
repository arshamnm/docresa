"use client";

import { useLayoutEffect, useRef, useState } from "react";
import type { Text, TextSegment, Variable } from "../../../../../packages/document-schema/src/generated/document-v1";
import styles from "./editor.module.css";

type VariableSegment = Extract<TextSegment, { kind: "variable" }>;
type TextStyle = NonNullable<VariableSegment["style"]>;

export function RichTextEditor({ text, variables, onChange, label }: {
  text: Text; variables: Variable[]; onChange: (segments: TextSegment[]) => void; label: string;
}) {
  const editor = useRef<HTMLDivElement>(null);
  const dialog = useRef<HTMLDialogElement>(null);
  const tokens = useRef(new Map<string, VariableSegment>());
  const counter = useRef(0);
  const signature = useRef("");
  const selection = useRef<Range | null>(null);
  const composing = useRef(false);
  const [editingToken, setEditingToken] = useState<string | null>(null);
  const [style, setStyle] = useState<TextStyle>({});

  function decorate(node: HTMLElement, segment: VariableSegment) {
    const variable = variables.find(item => item.id === segment.variableId);
    node.textContent = variable?.key ?? segment.variableId;
    node.title = `تنظیم متغیر ${variable?.label ?? ""}`;
    node.setAttribute("aria-label", node.title);
    node.style.color = segment.style?.color ?? text.color;
    node.style.fontSize = `${segment.style?.fontSize ?? text.fontSize}px`;
    node.style.fontWeight = String(segment.style?.fontWeight ?? text.fontWeight);
    const color = (segment.style?.color ?? text.color).slice(1);
    const luminance = parseInt(color.slice(0, 2), 16) * 0.299 + parseInt(color.slice(2, 4), 16) * 0.587 + parseInt(color.slice(4, 6), 16) * 0.114;
    node.style.backgroundColor = luminance > 150 ? "#36434c" : "#e0eeeb";
  }
  function tokenNode(segment: VariableSegment) {
    const node = document.createElement("span");
    const id = String(counter.current++);
    tokens.current.set(id, segment);
    node.dataset.variableToken = id;
    node.contentEditable = "false";
    node.tabIndex = 0;
    node.setAttribute("role", "button");
    node.className = styles.inlineVariable;
    decorate(node, segment);
    return node;
  }
  useLayoutEffect(() => {
    const root = editor.current;
    const next = JSON.stringify(text.segments);
    if (!root || signature.current === next) return;
    tokens.current.clear();
    root.replaceChildren(...text.segments.map(segment => segment.kind === "literal" ? document.createTextNode(segment.text) : tokenNode(segment)));
    signature.current = next;
    selection.current = null;
  // The signature preserves the caret while the parent receives edits.
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [text.segments]);
  useLayoutEffect(() => {
    editor.current?.querySelectorAll<HTMLElement>("[data-variable-token]").forEach(node => {
      const segment = tokens.current.get(node.dataset.variableToken!);
      if (segment) decorate(node, segment);
    });
  // Update labels and inherited styles when the text properties change.
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [variables, text.color, text.fontSize, text.fontWeight]);
  useLayoutEffect(() => {
    if (editingToken !== null && !dialog.current?.open) dialog.current?.showModal();
  }, [editingToken]);

  function readSegments(): TextSegment[] {
    const result: TextSegment[] = [];
    function literal(value: string) {
      if (!value) return;
      const last = result.at(-1);
      if (last?.kind === "literal") last.text += value;
      else result.push({ kind: "literal", text: value });
    }
    function visit(node: Node) {
      if (node.nodeType === Node.TEXT_NODE) { literal(node.textContent ?? ""); return; }
      if (!(node instanceof HTMLElement)) return;
      const token = node.dataset.variableToken && tokens.current.get(node.dataset.variableToken);
      if (token) { result.push({ ...token }); return; }
      if (node.tagName === "BR") { literal("\n"); return; }
      if ((node.tagName === "DIV" || node.tagName === "P") && node.previousSibling) literal("\n");
      node.childNodes.forEach(visit);
    }
    editor.current?.childNodes.forEach(visit);
    return result;
  }
  function rememberSelection() {
    const current = window.getSelection();
    if (current?.rangeCount && editor.current?.contains(current.getRangeAt(0).commonAncestorContainer)) selection.current = current.getRangeAt(0).cloneRange();
  }
  function emit() {
    const segments = readSegments();
    signature.current = JSON.stringify(segments);
    onChange(segments);
    rememberSelection();
  }
  function insert(node: Node) {
    const root = editor.current;
    if (!root) return;
    const range = selection.current && root.contains(selection.current.commonAncestorContainer) ? selection.current.cloneRange() : document.createRange();
    if (!selection.current || !root.contains(range.commonAncestorContainer)) { range.selectNodeContents(root); range.collapse(false); }
    range.deleteContents(); range.insertNode(node); range.setStartAfter(node); range.collapse(true);
    root.focus(); const current = window.getSelection(); current?.removeAllRanges(); current?.addRange(range);
    emit();
  }
  function openStyle(id: string) {
    const segment = tokens.current.get(id);
    if (!segment) return;
    setStyle({ color: segment.style?.color ?? text.color, fontSize: segment.style?.fontSize ?? text.fontSize, fontWeight: segment.style?.fontWeight ?? text.fontWeight });
    setEditingToken(id);
  }
  function closeStyle() { dialog.current?.close(); setEditingToken(null); }
  function saveStyle(reset: boolean) {
    if (editingToken === null) return;
    const segment = tokens.current.get(editingToken);
    const node = editor.current?.querySelector<HTMLElement>(`[data-variable-token="${editingToken}"]`);
    if (segment && node) {
      const next: VariableSegment = { kind: "variable", variableId: segment.variableId, ...(reset ? {} : { style }) };
      tokens.current.set(editingToken, next); decorate(node, next); emit();
    }
    closeStyle();
  }
  const rgb = text.color.slice(1);
  const lightText = parseInt(rgb.slice(0, 2), 16) * 0.299 + parseInt(rgb.slice(2, 4), 16) * 0.587 + parseInt(rgb.slice(4, 6), 16) * 0.114 > 150;
  return <>
    <div ref={editor} className={styles.richText} style={{ color: text.color, fontFamily: `"${text.fontId}"`, fontSize: text.fontSize, fontWeight: text.fontWeight, backgroundColor: lightText ? "#36434c" : "#fff" }} role="textbox" aria-label={label} aria-multiline="true" contentEditable suppressContentEditableWarning dir={text.direction}
      onInput={() => { if (!composing.current) emit(); }} onCompositionStart={() => { composing.current = true; }}
      onCompositionEnd={() => { composing.current = false; emit(); }} onMouseUp={rememberSelection} onKeyUp={rememberSelection} onBlur={rememberSelection}
      onClick={event => { const node = (event.target as HTMLElement).closest<HTMLElement>("[data-variable-token]"); if (node) openStyle(node.dataset.variableToken!); }}
      onKeyDown={event => {
        const node = (event.target as HTMLElement).closest<HTMLElement>("[data-variable-token]");
        if (node && (event.key === "Enter" || event.key === " ")) { event.preventDefault(); openStyle(node.dataset.variableToken!); return; }
        if (event.key === "Backspace" || event.key === "Delete") {
          const current = window.getSelection();
          if (current?.rangeCount && current.isCollapsed) {
            const range = current.getRangeAt(0);
            const container = range.startContainer;
            const offset = range.startOffset;
            const backward = event.key === "Backspace";
            const adjacent = container === editor.current ? container.childNodes[backward ? offset - 1 : offset]
              : container.nodeType === Node.TEXT_NODE && (backward ? offset === 0 : offset === (container.textContent?.length ?? 0))
                ? (backward ? container.previousSibling : container.nextSibling) : null;
            if (adjacent instanceof HTMLElement && adjacent.dataset.variableToken) {
              event.preventDefault(); range.selectNode(adjacent); range.deleteContents(); range.collapse(true);
              current.removeAllRanges(); current.addRange(range); emit(); return;
            }
          }
        }
        if (event.key === "Enter" && !event.nativeEvent.isComposing) { event.preventDefault(); rememberSelection(); insert(document.createTextNode("\n")); }
      }} onPaste={event => { event.preventDefault(); rememberSelection(); insert(document.createTextNode(event.clipboardData.getData("text/plain"))); }} />
    {variables.length > 0 && <div className={styles.layerActions} aria-label="افزودن متغیر به متن">
      {variables.map(variable => <button className="button" type="button" key={variable.id} onMouseDown={event => event.preventDefault()}
        onClick={() => insert(tokenNode({ kind: "variable", variableId: variable.id }))}>＋ {variable.label}</button>)}
    </div>}
    {editingToken !== null && <dialog ref={dialog} className={styles.variableDialog} onCancel={event => { event.preventDefault(); closeStyle(); }}>
      <form onSubmit={event => { event.preventDefault(); saveStyle(false); }}>
        <h2>سبک متغیر</h2>
        <label className={styles.propertyField}>رنگ<input type="color" value={style.color ?? text.color} onChange={event => setStyle({ ...style, color: event.target.value })} /></label>
        <label className={styles.propertyField}>اندازهٔ قلم<input type="number" required min="1" max="1000" step="any" value={style.fontSize ?? text.fontSize} onChange={event => { const value = event.target.valueAsNumber; if (value >= 1 && value <= 1000) setStyle({ ...style, fontSize: value }); }} /></label>
        <label className={styles.propertyField}>وزن قلم<select value={style.fontWeight ?? text.fontWeight} onChange={event => setStyle({ ...style, fontWeight: Number(event.target.value) as 400 | 700 })}><option value="400">معمولی</option><option value="700">پررنگ</option></select></label>
        <footer><button className="button" type="button" onClick={() => saveStyle(true)}>سبک متن</button><button className="button" type="button" onClick={closeStyle}>انصراف</button><button className="button primary" type="submit">ذخیره</button></footer>
      </form>
    </dialog>}
  </>;
}
