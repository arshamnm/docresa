import type { Element } from "../../../../../packages/document-schema/src/generated/document-v1";

export type Affine = [number, number, number, number, number, number];
export type Point = { x: number; y: number };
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
