"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import Moveable from "react-moveable";
import Selecto from "react-selecto";
import type { Element } from "../../../../../packages/document-schema/src/generated/document-v1";
import { clampZoom, groupAtRoot, translate, ungroupToWorld, type Affine } from "./matrix-tree";

const initialElements: Element[] = [
  { kind: "rectangle", id: "sandbox-card", name: "Certificate card", visible: true, locked: false, opacity: 1, width: 260, height: 150, transform: [1, 0, 0, 1, 120, 90], fill: "#f2f7f6", stroke: "#0e5962", strokeWidth: 2, cornerRadius: 10 },
  { kind: "ellipse", id: "sandbox-seal", name: "Seal", visible: true, locked: false, opacity: 1, width: 72, height: 72, transform: [1, 0, 0, 1, 210, 125], fill: "#17656d", stroke: null, strokeWidth: 0 },
  { kind: "rectangle", id: "sandbox-label", name: "Bilingual title", visible: true, locked: false, opacity: 1, width: 210, height: 42, transform: [1, 0, 0, 1, 145, 245], fill: "#ffffff", stroke: "#91aaad", strokeWidth: 1, cornerRadius: 4 },
];

function matrixStyle(transform: Affine) {
  return `matrix(${transform.join(",")})`;
}

function withTransform(elements: Element[], id: string, transform: Affine): Element[] {
  return elements.map(element => {
    if (element.id === id) return { ...element, transform } as Element;
    if (element.kind === "group") return { ...element, children: withTransform(element.children, id, transform) };
    return element;
  });
}

function findElement(elements: Element[], id: string): Element | undefined {
  for (const element of elements) {
    if (element.id === id) return element;
    if (element.kind === "group") {
      const child = findElement(element.children, id);
      if (child) return child;
    }
  }
  return undefined;
}

function Item({ element, selected, onChoose }: { element: Element; selected: boolean; onChoose: (id: string) => void }) {
  const style = {
    position: "absolute" as const,
    boxSizing: "border-box" as const,
    width: element.width,
    height: element.height,
    transform: matrixStyle(element.transform),
    transformOrigin: "0 0",
    opacity: element.opacity,
    border: element.kind === "ellipse" ? "2px solid #0e5962" : `${element.kind === "rectangle" ? element.strokeWidth : 1}px solid ${element.kind === "rectangle" ? element.stroke ?? "transparent" : "#0e5962"}`,
    borderRadius: element.kind === "ellipse" ? "50%" : element.kind === "rectangle" ? element.cornerRadius : 0,
    background: element.kind === "rectangle" || element.kind === "ellipse" ? element.fill ?? "transparent" : "transparent",
    color: "#173c43",
    display: "grid",
    placeItems: "center",
    fontSize: element.kind === "ellipse" ? 30 : undefined,
    userSelect: "none" as const,
    outline: selected ? "2px solid #dd7c44" : "none",
    cursor: "move",
  };
  return (
    <div
      id={`interaction-item-${element.id}`}
      className="interaction-item"
      data-element-id={element.id}
      data-selected={selected ? "true" : "false"}
      style={style}
      onPointerDown={() => onChoose(element.id)}
      aria-label={element.name}
    >
      {element.kind === "group" ? element.children.map(child => <Item key={child.id} element={child} selected={selected} onChoose={onChoose} />) : element.kind === "rectangle" && element.id === "sandbox-label" ? "گواهی · DOC-2026-001" : element.kind === "ellipse" ? "✓" : null}
    </div>
  );
}

export default function InteractionSandbox() {
  const [elements, setElements] = useState<Element[]>(initialElements);
  const [selectedIds, setSelectedIds] = useState<string[]>([]);
  const [zoom, setZoom] = useState(1);
  const [hydrated, setHydrated] = useState(false);
  const dragBase = useRef<Affine | null>(null);
  useEffect(() => setHydrated(true), []);
  const selectedElement = useMemo(() => findElement(elements, selectedIds[0] ?? ""), [elements, selectedIds]);
  const target = selectedIds.length === 1 ? (typeof document === "undefined" ? null : document.getElementById(`interaction-item-${selectedIds[0]}`)) : null;

  const group = () => {
    const id = `sandbox-group-${Date.now()}`;
    setElements(current => groupAtRoot(current, new Set(selectedIds), id));
    setSelectedIds([id]);
  };
  const ungroup = () => {
    setElements(current => ungroupToWorld(current));
    setSelectedIds([]);
  };
  const choose = (id: string) => setSelectedIds([id]);

  return (
    <main className="sandbox-shell" dir="rtl" data-hydrated={hydrated ? "true" : "false"}>
      <header className="sandbox-toolbar">
        <div>
          <h1>آزمایش تعامل و ماتریس</h1>
          <p>محورهای سند همیشه چپ به راست‌اند؛ زوم فقط روی نمای بوم اعمال می‌شود.</p>
        </div>
        <div className="sandbox-actions">
          <button type="button" data-testid="group-elements" onClick={group} disabled={selectedIds.length < 2}>گروه‌بندی</button>
          <button type="button" data-testid="ungroup-elements" onClick={ungroup}>بازکردن گروه‌ها</button>
          <button type="button" data-testid="zoom-out" onClick={() => setZoom(value => clampZoom(value, -0.25))}>− زوم</button>
          <output aria-label="Zoom level" data-testid="zoom-level">{Math.round(zoom * 100)}%</output>
          <button type="button" data-testid="zoom-in" onClick={() => setZoom(value => clampZoom(value, 0.25))}>+ زوم</button>
        </div>
      </header>
      <section className="sandbox-workspace" aria-label="Document interaction workspace">
        <div className="sandbox-stage-window">
          <div className="sandbox-stage" dir="ltr" style={{ transform: `scale(${zoom})` }}>
            {elements.map(element => <Item key={element.id} element={element} selected={selectedIds.includes(element.id)} onChoose={choose} />)}
            <Moveable
              target={target}
              draggable
              origin={false}
              zoom={1 / zoom}
              onDragStart={event => {
                const id = (event.target as HTMLElement).dataset.elementId;
                const node = id ? findElement(elements, id) : undefined;
                dragBase.current = node ? [...node.transform] as Affine : null;
              }}
              onDrag={event => {
                const id = (event.target as HTMLElement).dataset.elementId;
                if (!id || !dragBase.current) return;
                setElements(current => withTransform(current, id, translate(dragBase.current!, event.translate[0] / zoom, event.translate[1] / zoom)));
              }}
            />
          </div>
        </div>
        <aside className="sandbox-notes" dir="rtl">
          <h2>کنترل آزمایش</h2>
          <p>برای انتخاب تکی کلیک کنید؛ برای انتخاب چندگانه روی بوم بکشید.</p>
          <p>انتخاب‌ها: {selectedIds.length}</p>
          <p>ماتریس‌ها مستقل از راست‌به‌چپ بودن رابط کاربری ذخیره می‌شوند.</p>
          {selectedElement && <code dir="ltr">[{selectedElement.transform.join(", ")}]</code>}
        </aside>
        <Selecto
          container={typeof document === "undefined" ? undefined : document.body}
          dragContainer=".sandbox-stage-window"
          selectableTargets={[".sandbox-stage .interaction-item"]}
          selectByClick
          selectFromInside={false}
          continueSelect={false}
          toggleContinueSelect="shift"
          onSelectEnd={event => setSelectedIds([...new Set(event.selected.map(targetElement => (targetElement as HTMLElement).dataset.elementId).filter((id): id is string => Boolean(id)))])}
        />
      </section>
    </main>
  );
}
