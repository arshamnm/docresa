"use client";

import { useRef, useState, type KeyboardEvent, type PointerEvent, type RefObject } from "react";
import type { Spline } from "../../../../../packages/document-schema/src/generated/document-v1";
import { splinePath } from "../../../../../packages/renderer/src/spline";
import { constrainMovement, createManipulationAdapter, invert, mapPoint, movementAxis, multiply, type Affine, type Point } from "./geometry";
import { moveSplinePart, removeSplinePoint, snapSplinePosition, splineLocal, splinePartPoint, splineSegmentMiddle, splitSpline, type SplinePart } from "./spline-editing";
import { EditorIcon } from "./editor-icon";
import styles from "./editor.module.css";

type Drag = { spline: Spline; index: number; part: SplinePart; inverse: Affine; start: Point; client: Point; pointerId: number; next: Spline };

export function SplineControls({ spline, parent, host, box, onChange }: {
  spline: Spline; parent: Affine; host: RefObject<HTMLDivElement | null>;
  box: { left: number; top: number; scaleX: number; scaleY: number };
  onChange: (id: string, element: Spline) => void;
}) {
  const drag = useRef<Drag | null>(null);
  const [preview, setPreview] = useState<Spline | null>(null);
  const [selectedIndex, setSelectedIndex] = useState(0);
  const activeIndex = Math.min(selectedIndex, spline.points.length - 1);
  const shown = preview ?? spline;
  const world = multiply(parent, shown.transform);
  function screen(local: Point): Point {
    const point = mapPoint(world, local);
    return { x: box.left + point.x * box.scaleX, y: box.top + point.y * box.scaleY };
  }
  function documentPoint(event: PointerEvent<HTMLButtonElement>): Point | null {
    const root = host.current?.querySelector<SVGSVGElement>("svg");
    return root ? createManipulationAdapter(root).screenToDocument({ x: event.clientX, y: event.clientY }) : null;
  }
  function start(event: PointerEvent<HTMLButtonElement>, index: number, part: SplinePart) {
    if (event.button !== 0) return;
    const point = documentPoint(event);
    const inverse = invert(multiply(parent, spline.transform));
    if (!point || !inverse) return;
    event.preventDefault(); event.stopPropagation();
    setSelectedIndex(index);
    event.currentTarget.focus();
    event.currentTarget.setPointerCapture(event.pointerId);
    drag.current = { spline, index, part, inverse, start: mapPoint(inverse, point), client: { x: event.clientX, y: event.clientY }, pointerId: event.pointerId, next: spline };
  }
  function move(event: PointerEvent<HTMLButtonElement>) {
    const current = drag.current;
    const point = documentPoint(event);
    if (!current || current.pointerId !== event.pointerId || !point) return;
    if (current.next === current.spline && Math.hypot(event.clientX - current.client.x, event.clientY - current.client.y) < 3) return;
    const local = mapPoint(current.inverse, point);
    const original = splineLocal(current.spline, splinePartPoint(current.spline, current.index, current.part)!);
    const matrix = multiply(parent, current.spline.transform);
    let position = { x: original.x + local.x - current.start.x, y: original.y + local.y - current.start.y };
    const origin = mapPoint(matrix, original);
    const raw = mapPoint(matrix, position);
    const delta = { x: raw.x - origin.x, y: raw.y - origin.y };
    const axis = movementAxis(delta, event.shiftKey);
    const constrained = constrainMovement(delta, axis);
    position = mapPoint(current.inverse, { x: origin.x + constrained.x, y: origin.y + constrained.y });
    if (current.part === "point" && !event.altKey) position = snapSplinePosition(current.spline, current.index, position, matrix, { x: box.scaleX, y: box.scaleY }, axis);
    if (axis) {
      const snapped = mapPoint(matrix, position);
      const locked = constrainMovement({ x: snapped.x - origin.x, y: snapped.y - origin.y }, axis);
      position = mapPoint(current.inverse, { x: origin.x + locked.x, y: origin.y + locked.y });
    }
    const next = moveSplinePart(current.spline, current.index, current.part, position, { x: 0, y: 0 });
    current.next = next; setPreview(next);
    const group = host.current?.querySelector<SVGElement>(`[data-element-id="${CSS.escape(next.id)}"]`);
    group?.setAttribute("transform", `matrix(${next.transform.join(" ")})`);
    group?.querySelector("path")?.setAttribute("d", splinePath(next));
  }
  function end(event: PointerEvent<HTMLButtonElement>, cancel = false) {
    const current = drag.current;
    if (!current || current.pointerId !== event.pointerId) return;
    if (!cancel) move(event);
    const group = host.current?.querySelector<SVGElement>(`[data-element-id="${CSS.escape(current.spline.id)}"]`);
    group?.setAttribute("transform", `matrix(${current.spline.transform.join(" ")})`);
    group?.querySelector("path")?.setAttribute("d", splinePath(current.spline));
    drag.current = null; setPreview(null);
    if (!cancel && current.next !== current.spline) onChange(current.spline.id, current.next);
  }
  function keyDown(event: KeyboardEvent<HTMLButtonElement>, index: number, part: SplinePart) {
    if (part === "point" && (event.key === "Delete" || event.key === "Backspace")) {
      event.preventDefault(); event.stopPropagation();
      const next = removeSplinePoint(spline, index);
      if (next !== spline) { setSelectedIndex(Math.min(index, next.points.length - 1)); onChange(spline.id, next); }
      return;
    }
    const directions: Record<string, Point> = { ArrowLeft: { x: -1, y: 0 }, ArrowRight: { x: 1, y: 0 }, ArrowUp: { x: 0, y: -1 }, ArrowDown: { x: 0, y: 1 } };
    const direction = directions[event.key];
    const point = splinePartPoint(spline, index, part);
    if (!direction || !point) return;
    event.preventDefault(); event.stopPropagation();
    const local = splineLocal(spline, point), amount = event.shiftKey ? 10 : 1;
    onChange(spline.id, moveSplinePart(spline, index, part, { x: local.x + direction.x * amount, y: local.y + direction.y * amount }, { x: 0, y: 0 }));
  }
  const controls = shown.points.flatMap((point, index) => {
    const anchor = screen(splineLocal(shown, point));
    return (["in", "out"] as const).flatMap(part => {
      if ((part === "in" && index === 0) || (part === "out" && index === shown.points.length - 1)) return [];
      const control = splinePartPoint(shown, index, part);
      return control ? [{ index, part, anchor, position: screen(splineLocal(shown, control)) }] : [];
    });
  });
  function handle(index: number, part: SplinePart, position: Point) {
    return <button key={`${index}-${part}`} type="button" className={part === "point" ? styles.splinePoint : styles.splineControl}
      style={{ left: position.x, top: position.y }} aria-label={`نقطهٔ منحنی ${index + 1} ${part}`}
      aria-pressed={part === "point" ? index === activeIndex : undefined} onFocus={() => setSelectedIndex(index)}
      title={part === "point" ? "جابه‌جایی نقطه، حذف با Delete، لغو چسبیدن با Alt" : "جابه‌جایی کنترل منحنی"}
      onPointerDown={event => start(event, index, part)} onPointerMove={move} onPointerUp={event => end(event)}
      onPointerCancel={event => end(event, true)} onKeyDown={event => keyDown(event, index, part)} />;
  }
  return <>
    <div className={styles.splineToolbar} dir="rtl">
      <span>نقطهٔ {activeIndex + 1}</span>
      <button type="button" disabled={spline.points.length <= 2} title={spline.points.length <= 2 ? "حداقل دو نقطه لازم است" : "حذف نقطهٔ انتخاب‌شده"}
        onKeyDown={event => { if (event.key === "Delete" || event.key === "Backspace") { event.preventDefault(); event.stopPropagation(); } }}
        onClick={event => {
          event.stopPropagation();
          const next = removeSplinePoint(spline, activeIndex);
          if (next !== spline) { setSelectedIndex(Math.min(activeIndex, next.points.length - 1)); onChange(spline.id, next); }
        }}><EditorIcon name="trash" />حذف نقطه</button>
    </div>
    <svg className={styles.selectionOutline} width="100%" height="100%" aria-hidden="true">
      {controls.map(({ index, part, anchor, position }) => <line key={`${index}-${part}`} className={styles.splineControlLine}
        x1={anchor.x} y1={anchor.y} x2={position.x} y2={position.y} />)}
    </svg>
    {controls.map(({ index, part, position }) => handle(index, part, position))}
    {shown.points.map((point, index) => handle(index, "point", screen(splineLocal(shown, point))))}
    {shown.points.slice(1).map((_, index) => {
      const position = screen(splineSegmentMiddle(shown, index));
      return <button key={index} type="button" className={styles.splineAdd} style={{ left: position.x, top: position.y }}
        title="افزودن نقطه" aria-label={`افزودن نقطه به بخش ${index + 1}`} disabled={shown.points.length >= 100}
        onClick={event => { event.stopPropagation(); setSelectedIndex(index + 1); onChange(spline.id, splitSpline(spline, index)); }}>+</button>;
    })}
  </>;
}
