"use client";

import { useEffect, useRef, useState } from "react";
import { renderDocument, type RenderOptions } from "../../../../../packages/renderer/src/index";
import fontManifest from "../../../../../packages/renderer/fonts/manifest.json";
import type { DocumentDesign, EditorTool } from "./editor-state";
import type { Element } from "../../../../../packages/document-schema/src/generated/document-v1";
import { CanvasOverlays, type CanvasBox } from "./canvas-overlays";
import { constrainMovement, createManipulationAdapter, movementAxis, translateMatrix, zoomAtPoint, type Affine, type Guide, type Point, type Viewport } from "./geometry";
import styles from "./editor.module.css";
import { Notice } from "../components";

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

export function EditorCanvas({ design, values, selectedElementIds, activeTool, viewport, guides, guidesVisible, onSelect, onTranslate, onSnap, onViewportChange, onGuide, onResize }: {
  design: DocumentDesign;
  values: Record<string, string>;
  selectedElementIds: string[];
  activeTool: EditorTool;
  viewport: Viewport;
  guides: Guide[];
  guidesVisible: boolean;
  onSelect: (id: string | null, additive: boolean) => void;
  onTranslate: (ids: string[], dx: number, dy: number) => void;
  onSnap: (ids: string[], dx: number, dy: number, disabled: boolean) => { dx: number; dy: number };
  onViewportChange: (update: (viewport: Viewport) => Viewport) => void;
  onGuide: (index: number | null, axis: "x" | "y", position: number | null) => void;
  onResize: (id: string, element: Element) => void;
}) {
  const hostRef = useRef<HTMLDivElement>(null);
  const frameRef = useRef<HTMLDivElement>(null);
  const [guideBox, setGuideBox] = useState<CanvasBox | null>(null);
  const [movePreview, setMovePreview] = useState<{ ids: string[]; dx: number; dy: number } | null>(null);
  const [error, setError] = useState("");
  const selectedIdsRef = useRef(selectedElementIds);
  const viewportRef = useRef(viewport);
  const guidesRef = useRef<Guide[]>(guides);
  selectedIdsRef.current = selectedElementIds;
  viewportRef.current = viewport;
  guidesRef.current = guides;

  const syncGuideBox = () => {
    const frame = frameRef.current;
    const svg = hostRef.current?.querySelector<SVGSVGElement>("svg");
    if (!frame || !svg) return;
    const outer = frame.getBoundingClientRect();
    const inner = svg.getBoundingClientRect();
    const next = { left: inner.left - outer.left, top: inner.top - outer.top, width: inner.width, height: inner.height, frameWidth: frame.clientWidth, frameHeight: frame.clientHeight };
    setGuideBox(previous => previous && Object.keys(next).every(key => previous[key as keyof CanvasBox] === next[key as keyof CanvasBox]) ? previous : next);
  };

  useEffect(() => {
    let current = true;
    const host = hostRef.current;
    if (!host) return;
    setError("");
    host.replaceChildren();
    void renderDocument(design, values, { ...renderOptions, assets: { resolve: resolveOwnedAsset } })
      .then(result => {
        if (!current) return;
        result.svg.classList.add(styles.documentSvg);
        const adapter = createManipulationAdapter(result.svg);
        type Drag = {
          pointerId: number;
          mode: "move" | "pan";
          startDocumentPoint: Point;
          startClientPoint: Point;
          ids: string[];
          transforms: Map<string, Affine>;
          startPan: Point;
          pendingToggle?: string;
          moved?: boolean;
        };
        let drag: Drag | null = null;
        const elementFromTarget = (target: EventTarget | null): SVGElement | null => {
          return target instanceof globalThis.Element ? target.closest<SVGElement>("[data-element-id]") : null;
        };
        const rootElement = (item: SVGElement): SVGElement => {
          let root = item;
          while (root.parentElement && root.parentNode !== result.svg) {
            const parent = root.parentElement.closest<SVGElement>("[data-element-id]");
            if (!parent) break;
            root = parent;
          }
          return root;
        };
        const onPointerDown = (event: PointerEvent) => {
          if (event.button !== 0) return;
          if (activeTool === "pan") {
            drag = { pointerId: event.pointerId, mode: "pan", startDocumentPoint: { x: 0, y: 0 }, startClientPoint: { x: event.clientX, y: event.clientY }, ids: [], transforms: new Map(), startPan: { ...viewportRef.current.pan } };
            result.svg.setPointerCapture(event.pointerId);
            event.preventDefault();
            return;
          }
          const target = elementFromTarget(event.target);
          if (!target) { onSelect(null, false); return; }
          const item = rootElement(target);
          const id = item.getAttribute("data-element-id");
          if (!id) return;
          const additive = event.shiftKey || event.ctrlKey || event.metaKey;
          const currentIds = selectedIdsRef.current;
          if (additive && currentIds.includes(id) && !event.shiftKey) {
            onSelect(id, true);
            return;
          }
          const ids = currentIds.includes(id) ? currentIds : additive ? [...currentIds, id] : [id];
          const pendingToggle = event.shiftKey && currentIds.includes(id) ? id : undefined;
          if (!pendingToggle && (additive || !currentIds.includes(id))) onSelect(id, additive);
          const point = adapter.screenToDocument({ x: event.clientX, y: event.clientY });
          const transforms = new Map<string, Affine>();
          for (const element of design.elements) if (ids.includes(element.id)) transforms.set(element.id, [...element.transform]);
          drag = { pointerId: event.pointerId, mode: "move", startDocumentPoint: point, startClientPoint: { x: event.clientX, y: event.clientY }, ids: [...transforms.keys()], transforms, startPan: { ...viewportRef.current.pan }, pendingToggle };
          result.svg.setPointerCapture(event.pointerId);
          event.preventDefault();
        };
        const movement = (current: Drag, point: Point, shift: boolean, alt: boolean): Point => {
          const raw = { x: point.x - current.startDocumentPoint.x, y: point.y - current.startDocumentPoint.y };
          const axis = movementAxis(raw, shift);
          const constrained = constrainMovement(raw, axis);
          const snapped = onSnap(current.ids, constrained.x, constrained.y, alt);
          return constrainMovement({ x: snapped.dx, y: snapped.dy }, axis);
        };
        const onPointerMove = (event: PointerEvent) => {
          if (!drag || drag.pointerId !== event.pointerId) return;
          if (drag.mode === "pan") {
            const pan = { x: drag.startPan.x + event.clientX - drag.startClientPoint.x, y: drag.startPan.y + event.clientY - drag.startClientPoint.y };
            onViewportChange(current => ({ ...current, pan }));
            return;
          }
          if (!drag.moved && Math.hypot(event.clientX - drag.startClientPoint.x, event.clientY - drag.startClientPoint.y) < 3) return;
          drag.moved = true;
          const point = adapter.screenToDocument({ x: event.clientX, y: event.clientY });
          const { x: dx, y: dy } = movement(drag, point, event.shiftKey, event.altKey);
          setMovePreview({ ids: drag.ids, dx, dy });
          for (const [id, transform] of drag.transforms) {
            const item = result.svg.querySelector<SVGElement>(`[data-element-id="${CSS.escape(id)}"]`);
            if (item) item.setAttribute("transform", `matrix(${translateMatrix(transform, dx, dy).join(" ")})`);
          }
        };
        const onPointerUp = (event: PointerEvent) => {
          if (!drag || drag.pointerId !== event.pointerId) return;
          const completed = drag;
          drag = null;
          setMovePreview(null);
          if (completed.mode === "move") {
            const point = adapter.screenToDocument({ x: event.clientX, y: event.clientY });
            const moved = completed.moved || Math.hypot(event.clientX - completed.startClientPoint.x, event.clientY - completed.startClientPoint.y) >= 3;
            const { x: dx, y: dy } = moved ? movement(completed, point, event.shiftKey, event.altKey) : { x: 0, y: 0 };
            result.svg.querySelectorAll<SVGElement>("[data-element-id]").forEach(item => {
              const id = item.getAttribute("data-element-id");
              const transform = id ? completed.transforms.get(id) : undefined;
              if (transform) item.setAttribute("transform", `matrix(${transform.join(" ")})`);
            });
            if (event.type !== "pointercancel" && (Math.abs(dx) > 1e-8 || Math.abs(dy) > 1e-8)) onTranslate(completed.ids, dx, dy);
            else if (!moved && completed.pendingToggle && event.type !== "pointercancel") onSelect(completed.pendingToggle, true);
          }
          if (result.svg.hasPointerCapture(event.pointerId)) result.svg.releasePointerCapture(event.pointerId);
        };
        result.svg.addEventListener("pointerdown", onPointerDown);
        result.svg.addEventListener("pointermove", onPointerMove);
        result.svg.addEventListener("pointerup", onPointerUp);
        result.svg.addEventListener("pointercancel", onPointerUp);
        result.svg.querySelectorAll<SVGElement>("[data-element-id]").forEach(element => {
          element.classList.toggle(styles.selectedElement, selectedIdsRef.current.includes(element.getAttribute("data-element-id") ?? ""));
        });
        host.replaceChildren(result.svg);
        const currentViewport = viewportRef.current;
        result.svg.style.transformOrigin = "top left";
        result.svg.style.transform = `translate(${currentViewport.pan.x}px, ${currentViewport.pan.y}px) scale(${currentViewport.zoom})`;
        requestAnimationFrame(syncGuideBox);
      })
      .catch(reason => {
        if (current) setError(reason instanceof Error ? reason.message : "پیش‌نمایش سند آماده نشد.");
      });
    return () => { current = false; };
  }, [activeTool, design, onSelect, onSnap, onTranslate, onViewportChange, values]);

  useEffect(() => {
    const host = hostRef.current;
    if (!host) return;
    host.querySelectorAll<SVGElement>("[data-element-id]").forEach(element => {
      element.classList.toggle(styles.selectedElement, selectedElementIds.includes(element.getAttribute("data-element-id") ?? ""));
    });
  }, [selectedElementIds]);

  useEffect(() => {
    const svg = hostRef.current?.querySelector<SVGSVGElement>("svg");
    if (!svg) return;
    svg.style.transformOrigin = "top left";
    svg.style.transform = `translate(${viewport.pan.x}px, ${viewport.pan.y}px) scale(${viewport.zoom})`;
    requestAnimationFrame(syncGuideBox);
  }, [viewport]);

  useEffect(() => {
    const host = hostRef.current;
    if (!host) return;
    const observer = new ResizeObserver(syncGuideBox);
    observer.observe(host);
    return () => observer.disconnect();
  }, []);

  useEffect(() => {
    const host = hostRef.current;
    if (!host) return;
    let middle: { id: number; start: Point; pan: Point } | null = null;
    function wheel(event: WheelEvent) {
      const svg = host!.querySelector("svg");
      if (!svg) return;
      event.preventDefault();
      const paper = svg.getBoundingClientRect();
      const frame = host!.getBoundingClientRect();
      const unit = event.deltaMode === 1 ? 16 : event.deltaMode === 2 ? frame.height : 1;
      const currentPan = viewportRef.current.pan;
      if (event.ctrlKey || event.metaKey) {
        const origin = { x: paper.left - currentPan.x, y: paper.top - currentPan.y };
        onViewportChange(current => zoomAtPoint(current, current.zoom * Math.exp(-event.deltaY * unit * 0.002), { x: event.clientX, y: event.clientY }, origin));
        return;
      }
      const horizontal = event.shiftKey || Math.abs(event.deltaX) > Math.abs(event.deltaY);
      const delta = -(horizontal ? (event.deltaX || event.deltaY) : event.deltaY) * unit;
      const clampDelta = (value: number, start: number, end: number, frameStart: number, frameEnd: number) =>
        end - start <= frameEnd - frameStart - 48 ? 0 : Math.max(frameEnd - 24 - end, Math.min(frameStart + 24 - start, value));
      const dx = horizontal ? clampDelta(delta, paper.left, paper.right, frame.left, frame.right) : 0;
      const dy = horizontal ? 0 : clampDelta(delta, paper.top, paper.bottom, frame.top, frame.bottom);
      if (dx || dy) onViewportChange(current => ({ ...current, pan: { x: current.pan.x + dx, y: current.pan.y + dy } }));
    }
    function down(event: PointerEvent) {
      if (event.button !== 1) return;
      event.preventDefault();
      middle = { id: event.pointerId, start: { x: event.clientX, y: event.clientY }, pan: { ...viewportRef.current.pan } };
      host!.setPointerCapture(event.pointerId);
    }
    function move(event: PointerEvent) {
      if (!middle || middle.id !== event.pointerId) return;
      const pan = { x: middle.pan.x + event.clientX - middle.start.x, y: middle.pan.y + event.clientY - middle.start.y };
      onViewportChange(current => ({ ...current, pan }));
    }
    function end(event: PointerEvent) { if (middle?.id === event.pointerId) middle = null; }
    host.addEventListener("wheel", wheel, { passive: false });
    host.addEventListener("pointerdown", down);
    host.addEventListener("pointermove", move);
    host.addEventListener("pointerup", end);
    host.addEventListener("pointercancel", end);
    return () => {
      host.removeEventListener("wheel", wheel); host.removeEventListener("pointerdown", down);
      host.removeEventListener("pointermove", move); host.removeEventListener("pointerup", end); host.removeEventListener("pointercancel", end);
    };
  }, [onViewportChange]);

  const pageWidth = design.page.unit === "mm" ? design.page.width * 96 / 25.4 : design.page.width;
  const pageHeight = design.page.unit === "mm" ? design.page.height * 96 / 25.4 : design.page.height;

  return <div className={styles.canvasFrame} ref={frameRef}>
    <div ref={hostRef} className={styles.canvasHost} role="region" tabIndex={0} aria-label="بوم طراحی" aria-describedby="editor-shortcut-help" />
    {guideBox && <CanvasOverlays box={guideBox} host={hostRef} pageWidth={pageWidth} pageHeight={pageHeight}
      elements={design.elements} selectedIds={selectedElementIds} movePreview={movePreview} guides={guides} guidesVisible={guidesVisible} onGuide={onGuide} onResize={onResize} />}
    {error && <Notice error>{error}</Notice>}
  </div>;
}
