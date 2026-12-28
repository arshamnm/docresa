"use client";

import { useEffect, useMemo, useRef, useState, type PointerEvent, type RefObject } from "react";
import type { Element } from "../../../../../packages/document-schema/src/generated/document-v1";
import { createManipulationAdapter, handlePoint, invert, mapPoint, multiply, resizeElement, resizeHandles, translateMatrix, type Affine, type Guide, type Point, type ResizeHandle, type ResizeModifiers } from "./geometry";
import styles from "./editor.module.css";
import { SplineControls } from "./spline-controls";

export type CanvasBox = { left: number; top: number; width: number; height: number; frameWidth: number; frameHeight: number };
type GuideDrag = { index: number | null; axis: "x" | "y"; pointerId: number };
type ResizeDrag = { element: Element; handle: ResizeHandle; start: Point; last: Point; inverse: NonNullable<ReturnType<typeof invert>>; pointerId: number };

function ticks(origin: number, scale: number, extent: number) {
  if (!Number.isFinite(scale) || scale <= 0) return [];
  const major = [1, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000].find(value => value * scale >= 48) ?? 10000;
  const step = major / 5;
  const first = Math.ceil(-origin / scale / step);
  const last = Math.floor((extent - origin) / scale / step);
  return Array.from({ length: Math.min(2000, Math.max(0, last - first + 1)) }, (_, index) => {
    const n = first + index;
    return { at: origin + n * step * scale, label: n % 5 === 0 ? String(Math.round(n * step * 100) / 100) : null };
  });
}

export function CanvasOverlays({ box, host, pageWidth, pageHeight, elements, selectedIds, movePreview, guides, guidesVisible, onGuide, onResize }: {
  box: CanvasBox;
  host: RefObject<HTMLDivElement | null>;
  pageWidth: number;
  pageHeight: number;
  elements: Element[];
  selectedIds: string[];
  movePreview: { ids: string[]; dx: number; dy: number } | null;
  guides: Guide[];
  guidesVisible: boolean;
  onGuide: (index: number | null, axis: "x" | "y", position: number | null) => void;
  onResize: (id: string, element: Element) => void;
}) {
  const guideDrag = useRef<GuideDrag | null>(null);
  const resizeDrag = useRef<ResizeDrag | null>(null);
  const previewElement = useRef<Element | null>(null);
  const [guidePreview, setGuidePreview] = useState<(Guide & { index: number | null }) | null>(null);
  const [resizePreview, setResizePreview] = useState<Element | null>(null);
  const svg = () => host.current?.querySelector<SVGSVGElement>("svg") ?? null;
  function documentPoint(event: PointerEvent): Point | null {
    const root = svg();
    return root ? createManipulationAdapter(root).screenToDocument({ x: event.clientX, y: event.clientY }) : null;
  }
  function startGuide(event: PointerEvent<HTMLElement>, axis: "x" | "y", index: number | null) {
    if (event.button !== 0) return;
    event.preventDefault(); event.stopPropagation();
    event.currentTarget.setPointerCapture(event.pointerId);
    guideDrag.current = { index, axis, pointerId: event.pointerId };
    moveGuide(event);
  }
  function moveGuide(event: PointerEvent<HTMLElement>) {
    const drag = guideDrag.current;
    const point = documentPoint(event);
    if (!drag || drag.pointerId !== event.pointerId || !point) return;
    setGuidePreview({ index: drag.index, axis: drag.axis, position: guidePosition(point, drag.axis, event.altKey) });
  }
  function guidePosition(point: Point, axis: "x" | "y", free: boolean) {
    const center = (axis === "x" ? pageWidth : pageHeight) / 2;
    const scale = axis === "x" ? box.width / pageWidth : box.height / pageHeight;
    return !free && Math.abs(point[axis] - center) * scale <= 6 ? center : point[axis];
  }
  function endGuide(event: PointerEvent<HTMLElement>, cancel = false) {
    const drag = guideDrag.current;
    if (!drag || drag.pointerId !== event.pointerId) return;
    const point = documentPoint(event);
    guideDrag.current = null; setGuidePreview(null);
    if (!cancel && point) {
      const inside = point.x >= 0 && point.x <= pageWidth && point.y >= 0 && point.y <= pageHeight;
      if (inside) onGuide(drag.index, drag.axis, guidePosition(point, drag.axis, event.altKey));
      else if (drag.index !== null) onGuide(drag.index, drag.axis, null);
    }
  }
  function guideEvents(axis: "x" | "y", index: number | null) {
    return { onPointerDown: (event: PointerEvent<HTMLElement>) => startGuide(event, axis, index),
      onPointerMove: moveGuide, onPointerUp: (event: PointerEvent<HTMLElement>) => endGuide(event),
      onPointerCancel: (event: PointerEvent<HTMLElement>) => endGuide(event, true) };
  }
  const locations = useMemo(() => {
    const result = new Map<string, { element: Element; parent: Affine }>();
    function visit(items: Element[], parent: Affine) {
      for (const element of items) {
        result.set(element.id, { element, parent });
        if (element.kind === "group") visit(element.children, multiply(parent, element.transform));
      }
    }
    visit(elements, [1, 0, 0, 1, 0, 0]);
    return result;
  }, [elements]);
  const location = selectedIds.length === 1 ? locations.get(selectedIds[0]!) : null;
  const selected = location?.element ?? null;
  const parent = location?.parent ?? null;
  const world = selected && parent ? multiply(parent, selected.transform) : null;
  const shown = resizePreview ?? selected;
  function previewMatrix(item: Element): Affine {
    return movePreview?.ids.includes(item.id) ? translateMatrix(item.transform, movePreview.dx, movePreview.dy) : item.transform;
  }
  const shownWorld = shown && parent ? multiply(parent, previewMatrix(shown)) : null;
  const scaleX = box.width / pageWidth;
  const scaleY = box.height / pageHeight;
  function screen(point: Point) { return { x: box.left + point.x * scaleX, y: box.top + point.y * scaleY }; }
  function startResize(event: PointerEvent<HTMLButtonElement>, handle: ResizeHandle) {
    const point = documentPoint(event);
    const inverse = world && invert(world);
    if (!selected || !inverse || !point || selected.locked) return;
    event.preventDefault(); event.stopPropagation();
    event.currentTarget.setPointerCapture(event.pointerId);
    const start = mapPoint(inverse, point);
    resizeDrag.current = { element: selected, handle, start, last: start, inverse, pointerId: event.pointerId };
    previewElement.current = selected;
  }
  function moveResize(event: PointerEvent<HTMLButtonElement>) {
    const drag = resizeDrag.current;
    const point = documentPoint(event);
    if (!drag || drag.pointerId !== event.pointerId || !point) return;
    drag.last = mapPoint(drag.inverse, point);
    updateResize(drag, { fromCenter: event.altKey, proportional: event.shiftKey });
  }
  function updateResize(drag: ResizeDrag, modifiers: ResizeModifiers) {
    const next = resizeElement(drag.element, drag.handle, { x: drag.last.x - drag.start.x, y: drag.last.y - drag.start.y }, modifiers);
    previewElement.current = next; setResizePreview(next);
    const target = svg()?.querySelector<SVGElement>(`[data-element-id="${CSS.escape(next.id)}"]`);
    if (target) {
      const scaled = next.kind === "group" ? next.transform : multiply(next.transform, [next.width / Math.max(0.01, drag.element.width), 0, 0, next.height / Math.max(0.01, drag.element.height), 0, 0]);
      target.setAttribute("transform", `matrix(${scaled.join(" ")})`);
    }
  }
  useEffect(() => {
    function updateModifiers(event: KeyboardEvent) {
      const drag = resizeDrag.current;
      if (!drag || (event.key !== "Alt" && event.key !== "Shift")) return;
      if (event.key === "Alt" && event.type === "keydown") event.preventDefault();
      updateResize(drag, { fromCenter: event.altKey, proportional: event.shiftKey });
    }
    window.addEventListener("keydown", updateModifiers);
    window.addEventListener("keyup", updateModifiers);
    return () => {
      window.removeEventListener("keydown", updateModifiers);
      window.removeEventListener("keyup", updateModifiers);
    };
  });
  function endResize(event: PointerEvent<HTMLButtonElement>, cancel = false) {
    const drag = resizeDrag.current;
    if (!drag || drag.pointerId !== event.pointerId) return;
    if (!cancel) moveResize(event);
    const next = previewElement.current;
    const target = svg()?.querySelector<SVGElement>(`[data-element-id="${CSS.escape(drag.element.id)}"]`);
    target?.setAttribute("transform", `matrix(${drag.element.transform.join(" ")})`);
    resizeDrag.current = null; previewElement.current = null; setResizePreview(null);
    if (!cancel && next && next !== drag.element) onResize(next.id, next);
  }
  const horizontal = ticks(box.left - 24, scaleX, box.frameWidth - 24);
  const vertical = ticks(box.top - 24, scaleY, box.frameHeight - 24);
  const outlines = selectedIds.flatMap(id => {
    const item = shown?.id === id ? shown : locations.get(id)?.element;
    const itemParent = locations.get(id)?.parent;
    if (!item || !itemParent || item.kind === "spline") return [];
    const matrix = multiply(itemParent, previewMatrix(item));
    const corners = [{ x: 0, y: 0 }, { x: item.width, y: 0 }, { x: item.width, y: item.height }, { x: 0, y: item.height }];
    return [{ id, points: corners.map(point => screen(mapPoint(matrix, point))).map(p => `${p.x},${p.y}`).join(" ") }];
  });

  function guideStyle(guide: Guide) {
    return guide.axis === "x"
      ? { left: box.left + guide.position * scaleX, top: box.top, height: box.height }
      : { top: box.top + guide.position * scaleY, left: box.left, width: box.width };
  }
  return <>
    <div className={styles.rulerCorner}>px</div>
    <div className={styles.rulerHorizontal} {...guideEvents("y", null)} aria-label="خط‌کش افقی">
      <svg width="100%" height="24" aria-hidden="true">{horizontal.map((tick, index) => <g key={index}><line x1={tick.at} x2={tick.at} y1={tick.label ? 12 : 18} y2="24" />{tick.label && <text x={tick.at + 3} y="10">{tick.label}</text>}</g>)}</svg>
    </div>
    <div className={styles.rulerVertical} {...guideEvents("x", null)} aria-label="خط‌کش عمودی">
      <svg width="24" height="100%" aria-hidden="true">{vertical.map((tick, index) => <g key={index}><line y1={tick.at} y2={tick.at} x1="12" x2="24" />{tick.label && <text transform={`translate(10 ${tick.at - 3}) rotate(-90)`}>{tick.label}</text>}</g>)}</svg>
    </div>
    {guidesVisible && guides.map((guide, index) =>
      <div key={index} className={`${styles.guideHit} ${guide.axis === "x" ? styles.guideX : styles.guideY}`} style={{ ...guideStyle(guide), opacity: guidePreview?.index === index ? 0 : 1 }} {...guideEvents(guide.axis, index)} title="جابجایی راهنما" />)}
    {guidePreview && <div className={`${styles.guideHit} ${guidePreview.axis === "x" ? styles.guideX : styles.guideY} ${styles.guidePreview}`} style={guideStyle(guidePreview)} />}
    {outlines.length > 0 && <svg className={styles.selectionOutline} width="100%" height="100%" aria-hidden="true">{outlines.map(outline => <polygon key={outline.id} points={outline.points} />)}</svg>}
    {selected?.kind === "spline" && parent && !selected.locked && !resizePreview &&
      <SplineControls key={selected.id} spline={selected} parent={parent} host={host}
        box={{ left: box.left, top: box.top, scaleX, scaleY }} onChange={onResize} />}
    {shown && shownWorld && !shown.locked && shown.kind !== "spline" && resizeHandles.map(handle => {
      const point = screen(mapPoint(shownWorld, handlePoint(handle, shown.width, shown.height)));
      return <button key={handle} type="button" className={styles.resizeHandle} data-handle={handle} aria-label={`تغییر اندازه ${handle}`}
        style={{ left: point.x, top: point.y, cursor: `${handle}-resize` }}
        onPointerDown={event => startResize(event, handle)} onPointerMove={moveResize} onPointerUp={event => endResize(event)} onPointerCancel={event => endResize(event, true)}
        onKeyDown={event => {
          const direction: Record<string, Point> = { ArrowLeft: { x: -1, y: 0 }, ArrowRight: { x: 1, y: 0 }, ArrowUp: { x: 0, y: -1 }, ArrowDown: { x: 0, y: 1 } };
          const delta = direction[event.key];
          if (!delta || !selected) return;
          event.preventDefault(); event.stopPropagation();
          const amount = event.shiftKey ? 10 : 1;
          onResize(selected.id, resizeElement(selected, handle, { x: delta.x * amount, y: delta.y * amount }, { fromCenter: event.altKey, proportional: event.shiftKey }));
        }} />;
    })}
  </>;
}
