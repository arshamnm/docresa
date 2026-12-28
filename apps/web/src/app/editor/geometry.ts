import type { Element } from "../../../../../packages/document-schema/src/generated/document-v1";

export type Affine = [number, number, number, number, number, number];
export type Point = { x: number; y: number };
export type MovementAxis = "x" | "y" | null;

export function movementAxis(delta: Point, shift: boolean): MovementAxis {
  return shift ? (Math.abs(delta.x) >= Math.abs(delta.y) ? "x" : "y") : null;
}

export function constrainMovement(delta: Point, axis: MovementAxis): Point {
  return { x: axis === "y" ? 0 : delta.x, y: axis === "x" ? 0 : delta.y };
}
export type Viewport = { zoom: number; pan: Point };

export function multiply(parent: Affine, local: Affine): Affine {
  const [a, b, c, d, e, f] = parent;
  const [g, h, i, j, k, l] = local;
  return [
    a * g + c * h,
    b * g + d * h,
    a * i + c * j,
    b * i + d * j,
    a * k + c * l + e,
    b * k + d * l + f,
  ];
}

export function mapPoint(matrix: Affine, point: Point): Point {
  return {
    x: matrix[0] * point.x + matrix[2] * point.y + matrix[4],
    y: matrix[1] * point.x + matrix[3] * point.y + matrix[5],
  };
}

export function determinant(matrix: Affine): number {
  return matrix[0] * matrix[3] - matrix[1] * matrix[2];
}

export function invert(matrix: Affine, epsilon = 1e-8): Affine | null {
  const det = determinant(matrix);
  if (!Number.isFinite(det) || Math.abs(det) < epsilon || matrix.some(value => !Number.isFinite(value))) return null;
  const [a, b, c, d, e, f] = matrix;
  return [d / det, -b / det, -c / det, a / det, (c * f - d * e) / det, (b * e - a * f) / det];
}

export function translateMatrix(matrix: Affine, dx: number, dy: number): Affine {
  return [matrix[0], matrix[1], matrix[2], matrix[3], matrix[4] + dx, matrix[5] + dy];
}

export function rotateAroundCenter(matrix: Affine, width: number, height: number, radians: number): Affine {
  const center = mapPoint(matrix, { x: width / 2, y: height / 2 });
  const cos = Math.cos(radians);
  const sin = Math.sin(radians);
  const a = cos * matrix[0] - sin * matrix[1];
  const b = sin * matrix[0] + cos * matrix[1];
  const c = cos * matrix[2] - sin * matrix[3];
  const d = sin * matrix[2] + cos * matrix[3];
  return [a, b, c, d, center.x - a * width / 2 - c * height / 2, center.y - b * width / 2 - d * height / 2];
}

export function worldBounds(element: Element, parent: Affine = [1, 0, 0, 1, 0, 0]): { left: number; top: number; right: number; bottom: number } {
  const matrix = multiply(parent, element.transform);
  const corners = [
    mapPoint(matrix, { x: 0, y: 0 }),
    mapPoint(matrix, { x: element.width, y: 0 }),
    mapPoint(matrix, { x: 0, y: element.height }),
    mapPoint(matrix, { x: element.width, y: element.height }),
  ];
  return {
    left: Math.min(...corners.map(point => point.x)),
    top: Math.min(...corners.map(point => point.y)),
    right: Math.max(...corners.map(point => point.x)),
    bottom: Math.max(...corners.map(point => point.y)),
  };
}

export type Bounds = { left: number; top: number; right: number; bottom: number };
export type Alignment = "left" | "center-x" | "right" | "top" | "center-y" | "bottom";
export type Guide = { axis: "x" | "y"; position: number };
export type ResizeHandle = "nw" | "n" | "ne" | "e" | "se" | "s" | "sw" | "w";
export const resizeHandles: readonly ResizeHandle[] = ["nw", "n", "ne", "e", "se", "s", "sw", "w"];

export function handlePoint(handle: ResizeHandle, width: number, height: number): Point {
  return { x: handle.includes("w") ? 0 : handle.includes("e") ? width : width / 2,
    y: handle.includes("n") ? 0 : handle.includes("s") ? height : height / 2 };
}

export type ResizeModifiers = { fromCenter?: boolean; proportional?: boolean };

export function resizeElement(element: Element, handle: ResizeHandle, localDelta: Point, modifiers: ResizeModifiers = {}): Element {
  if (![localDelta.x, localDelta.y].every(Number.isFinite)) return element;
  if (localDelta.x === 0 && localDelta.y === 0) return element;
  const width = Math.max(1, element.width);
  const height = Math.max(1, element.height);
  const horizontal = handle.includes("w") ? -1 : handle.includes("e") ? 1 : 0;
  const vertical = handle.includes("n") ? -1 : handle.includes("s") ? 1 : 0;
  const factor = modifiers.fromCenter ? 2 : 1;
  const dw = horizontal * localDelta.x * factor;
  const dh = vertical * localDelta.y * factor;
  let nextWidth = horizontal ? Math.min(100000, Math.max(1, width + dw)) : element.width;
  let nextHeight = vertical ? Math.min(100000, Math.max(1, height + dh)) : element.height;
  if (modifiers.proportional) {
    const change = horizontal && vertical ? (Math.abs(dw / width) >= Math.abs(dh / height) ? dw / width : dh / height)
      : horizontal ? dw / width : dh / height;
    const scale = Math.max(Math.max(1 / width, 1 / height), Math.min(100000 / width, 100000 / height, 1 + change));
    nextWidth = width * scale;
    nextHeight = height * scale;
  }
  const x = !horizontal && !modifiers.proportional ? 0 : modifiers.fromCenter || !horizontal ? (width - nextWidth) / 2 : horizontal < 0 ? width - nextWidth : 0;
  const y = !vertical && !modifiers.proportional ? 0 : modifiers.fromCenter || !vertical ? (height - nextHeight) / 2 : vertical < 0 ? height - nextHeight : 0;
  if (element.kind === "group") {
    return { ...element, transform: multiply(element.transform, [nextWidth / width, 0, 0, nextHeight / height, x, y]) };
  }
  return { ...element, width: nextWidth, height: nextHeight, transform: multiply(element.transform, [1, 0, 0, 1, x, y]) };
}
export type SnapTarget = { category: "guide" | "page" | "sibling"; axis: "x" | "y"; position: number };

export function unionBounds(bounds: readonly Bounds[]): Bounds {
  return {
    left: Math.min(...bounds.map(item => item.left)),
    top: Math.min(...bounds.map(item => item.top)),
    right: Math.max(...bounds.map(item => item.right)),
    bottom: Math.max(...bounds.map(item => item.bottom)),
  };
}

function worldDeltaToLocal(parent: Affine, dx: number, dy: number): Point | null {
  const inverse = invert(parent);
  if (!inverse) return null;
  return { x: inverse[0] * dx + inverse[2] * dy, y: inverse[1] * dx + inverse[3] * dy };
}

function moved(element: Element, parent: Affine, dx: number, dy: number): Element {
  const local = worldDeltaToLocal(parent, dx, dy);
  if (!local) return element;
  return { ...element, transform: translateMatrix(element.transform, local.x, local.y) };
}

export function alignSelection(elements: readonly Element[], ids: ReadonlySet<string>, alignment: Alignment, target: "selection" | Bounds): Element[] {
  const selected: { element: Element; parent: Affine; bounds: Bounds }[] = [];
  const collect = (items: readonly Element[], parent: Affine) => {
    for (const element of items) {
      const world = multiply(parent, element.transform);
      if (ids.has(element.id)) selected.push({ element, parent, bounds: worldBounds(element, parent) });
      if (element.kind === "group") collect(element.children, world);
    }
  };
  collect(elements, [1, 0, 0, 1, 0, 0]);
  if (selected.length !== ids.size || ids.size === 0) return [...elements];
  const targetBounds = target === "selection" ? unionBounds(selected.map(item => item.bounds)) : target;
  const result = (items: readonly Element[], parent: Affine): Element[] => items.map(element => {
    const ownBounds = worldBounds(element, parent);
    let dx = 0;
    let dy = 0;
    if (ids.has(element.id)) {
      if (alignment === "left") dx = targetBounds.left - ownBounds.left;
      else if (alignment === "center-x") dx = (targetBounds.left + targetBounds.right - ownBounds.left - ownBounds.right) / 2;
      else if (alignment === "right") dx = targetBounds.right - ownBounds.right;
      else if (alignment === "top") dy = targetBounds.top - ownBounds.top;
      else if (alignment === "center-y") dy = (targetBounds.top + targetBounds.bottom - ownBounds.top - ownBounds.bottom) / 2;
      else dy = targetBounds.bottom - ownBounds.bottom;
    }
    const next = dx || dy ? moved(element, parent, dx, dy) : element;
    if (next.kind !== "group" || element.kind !== "group") return next;
    const nextWorld = multiply(parent, next.transform);
    const children = result(element.children, nextWorld);
    return children.some((child, index) => child !== element.children[index]) ? { ...next, children } : next;
  });
  return result(elements, [1, 0, 0, 1, 0, 0]);
}

export function distributeSiblings(elements: readonly Element[], ids: ReadonlySet<string>, axis: "x" | "y"): Element[] | null {
  if (ids.size < 3) return null;
  const distributeAt = (siblings: readonly Element[], parent: Affine): Element[] | null => {
    const selected = siblings.filter(element => ids.has(element.id));
    if (selected.length === ids.size) {
      const ordered = selected.map(element => ({ element, bounds: worldBounds(element, parent) }));
      ordered.sort((a, b) => axis === "x" ? a.bounds.left - b.bounds.left : a.bounds.top - b.bounds.top);
      const first = ordered[0]!.bounds;
      const last = ordered.at(-1)!.bounds;
      const span = axis === "x" ? last.right - first.left : last.bottom - first.top;
      const sizes = ordered.map(item => axis === "x" ? item.bounds.right - item.bounds.left : item.bounds.bottom - item.bounds.top);
      const gap = (span - sizes.reduce((sum, size) => sum + size, 0)) / (ordered.length - 1);
      let cursor = axis === "x" ? first.left : first.top;
      const shifts = new Map<string, number>();
      ordered.forEach((item, index) => {
        shifts.set(item.element.id, cursor - (axis === "x" ? item.bounds.left : item.bounds.top));
        cursor += sizes[index]! + gap;
      });
      return siblings.map(element => {
        const delta = shifts.get(element.id);
        return delta === undefined ? element : moved(element, parent, axis === "x" ? delta : 0, axis === "y" ? delta : 0);
      });
    }
    for (let index = 0; index < siblings.length; index += 1) {
      const element = siblings[index]!;
      if (element.kind !== "group") continue;
      const nested = distributeAt(element.children, multiply(parent, element.transform));
      if (nested) {
        const result = [...siblings];
        result[index] = { ...element, children: nested };
        return result;
      }
    }
    return null;
  };
  return distributeAt(elements, [1, 0, 0, 1, 0, 0]);
}

export function snapTranslation(bounds: Bounds, dx: number, dy: number, targets: readonly SnapTarget[], zoom: number): { dx: number; dy: number; snappedX: boolean; snappedY: boolean } {
  const threshold = 6 / Math.max(0.1, Math.min(8, zoom));
  const priority = { guide: 0, page: 1, sibling: 2 } as const;
  const choose = (axis: "x" | "y", delta: number) => {
    const start = axis === "x" ? bounds.left + delta : bounds.top + delta;
    const end = axis === "x" ? bounds.right + delta : bounds.bottom + delta;
    const moving = [start, (start + end) / 2, end];
    const candidates = targets.filter(target => target.axis === axis).flatMap((target, targetIndex) => moving.map((position, edgeIndex) => ({ correction: target.position - position, priority: priority[target.category], targetIndex, edgeIndex })));
    candidates.sort((a, b) => a.priority - b.priority || Math.abs(a.correction) - Math.abs(b.correction) || a.targetIndex - b.targetIndex || a.edgeIndex - b.edgeIndex);
    const best = candidates[0];
    return best && Math.abs(best.correction) <= threshold ? delta + best.correction : delta;
  };
  const snappedX = choose("x", dx);
  const snappedY = choose("y", dy);
  return { dx: snappedX, dy: snappedY, snappedX: snappedX !== dx, snappedY: snappedY !== dy };
}

export function translateSelection(elements: readonly Element[], selectedIds: ReadonlySet<string>, dx: number, dy: number): Element[] {
  if (![dx, dy].every(Number.isFinite)) return [...elements];
  return elements.map(element => selectedIds.has(element.id)
    ? { ...element, transform: translateMatrix(element.transform, dx, dy) }
    : element);
}

export function screenToDocument(point: Point, viewportOrigin: Point, viewport: Viewport): Point {
  return {
    x: (point.x - viewportOrigin.x - viewport.pan.x) / viewport.zoom,
    y: (point.y - viewportOrigin.y - viewport.pan.y) / viewport.zoom,
  };
}

export function zoomAtPoint(viewport: Viewport, nextZoom: number, screenPoint: Point, viewportOrigin: Point): Viewport {
  const zoom = Math.min(8, Math.max(0.1, nextZoom));
  const documentPoint = screenToDocument(screenPoint, viewportOrigin, viewport);
  return {
    zoom,
    pan: {
      x: screenPoint.x - viewportOrigin.x - documentPoint.x * zoom,
      y: screenPoint.y - viewportOrigin.y - documentPoint.y * zoom,
    },
  };
}

export function createManipulationAdapter(svg: SVGSVGElement): { screenToDocument(point: Point): Point; documentToScreen(point: Point): Point } {
  return {
    screenToDocument(point) {
      const matrix = svg.getScreenCTM();
      if (!matrix) throw new Error("canvas_transform_unavailable");
      const mapped = new DOMPoint(point.x, point.y).matrixTransform(matrix.inverse());
      return { x: mapped.x, y: mapped.y };
    },
    documentToScreen(point) {
      const matrix = svg.getScreenCTM();
      if (!matrix) throw new Error("canvas_transform_unavailable");
      const mapped = new DOMPoint(point.x, point.y).matrixTransform(matrix);
      return { x: mapped.x, y: mapped.y };
    },
  };
}
