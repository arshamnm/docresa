import type { Spline, SplineCoordinate, SplinePoint } from "../../../../../packages/document-schema/src/generated/document-v1";
import { invert, mapPoint, multiply, type Affine, type MovementAxis, type Point } from "./geometry.ts";

export type SplinePart = "point" | "in" | "out";
const clamp = (value: number, min: number, max: number) => Math.max(min, Math.min(max, value));
const midpoint = (a: Point, b: Point): Point => ({ x: (a.x + b.x) / 2, y: (a.y + b.y) / 2 });
const withPoints = (spline: Spline, points: SplinePoint[]): Spline => ({ ...spline, points: [points[0]!, points[1]!, ...points.slice(2)] });
export const splineLocal = (spline: Spline, point: SplineCoordinate): Point => ({ x: point.x * spline.width, y: point.y * spline.height });

export function splinePartPoint(spline: Spline, index: number, part: SplinePart): SplineCoordinate | undefined {
  const point = spline.points[index];
  if (!point || part === "point") return point;
  if (point[part]) return point[part];
  const neighbor = spline.points[index + (part === "in" ? -1 : 1)];
  return neighbor ? { x: point.x + (neighbor.x - point.x) / 3, y: point.y + (neighbor.y - point.y) / 3 } : undefined;
}

export function snapSplinePosition(spline: Spline, index: number, position: Point, world: Affine, scale: Point, axisLock: MovementAxis = null): Point {
  const inverse = invert(world);
  if (!inverse) return position;
  const point = mapPoint(world, position);
  const snapped = { ...point };
  for (const axis of ["x", "y"] as const) {
    if (axisLock && axis !== axisLock) continue;
    let distance = 6 / Math.max(0.001, scale[axis]);
    spline.points.forEach((candidate, i) => {
      if (i === index) return;
      const other = mapPoint(world, splineLocal(spline, candidate))[axis];
      if (Math.abs(other - point[axis]) <= distance) { distance = Math.abs(other - point[axis]); snapped[axis] = other; }
    });
  }
  return mapPoint(inverse, snapped);
}

function splitPoints(a: SplinePoint, b: SplinePoint) {
  const ab = midpoint(a, a.out ?? a), bc = midpoint(a.out ?? a, b.in ?? b), cd = midpoint(b.in ?? b, b);
  const abc = midpoint(ab, bc), bcd = midpoint(bc, cd), center = midpoint(abc, bcd);
  return { ab, cd, center, abc, bcd };
}

export function splineSegmentMiddle(spline: Spline, index: number): Point {
  return splineLocal(spline, splitPoints(spline.points[index]!, spline.points[index + 1]!).center);
}

export function splitSpline(spline: Spline, index: number): Spline {
  if (spline.points.length >= 100 || index < 0 || index >= spline.points.length - 1) return spline;
  const points = spline.points.map(point => ({ ...point }));
  const a = points[index]!, b = points[index + 1]!;
  const { ab, cd, center, abc, bcd } = splitPoints(a, b);
  a.out = ab; b.in = cd;
  points.splice(index + 1, 0, { ...center, in: abc, out: bcd });
  return withPoints(spline, points);
}

export function removeSplinePoint(spline: Spline, index: number): Spline {
  if (spline.points.length <= 2 || index < 0 || index >= spline.points.length) return spline;
  return withPoints(spline, spline.points.filter((_, i) => i !== index));
}

export function moveSplinePart(spline: Spline, index: number, part: SplinePart, position: Point, tolerance: Point): Spline {
  const original = spline.points[index];
  if (!original || !Number.isFinite(position.x) || !Number.isFinite(position.y) || spline.width <= 0 || spline.height <= 0) return spline;
  const current = splinePartPoint(spline, index, part);
  if (!current) return spline;
  const local = splineLocal(spline, current);
  const snapped = { ...position };
  const mirror = part !== "point" && index > 0 && index < spline.points.length - 1;
  const anchor = splineLocal(spline, original);
  if (mirror) {
    snapped.x = clamp(snapped.x, Math.max(spline.width - 100000, 2 * anchor.x - 100000), Math.min(100000, 2 * anchor.x - spline.width + 100000));
    snapped.y = clamp(snapped.y, Math.max(spline.height - 100000, 2 * anchor.y - 100000), Math.min(100000, 2 * anchor.y - spline.height + 100000));
  }
  if (part === "point") {
    for (const axis of ["x", "y"] as const) {
      let distance = tolerance[axis];
      spline.points.forEach((point, i) => {
        if (i === index) return;
        const candidate = splineLocal(spline, point)[axis];
        if (Math.abs(candidate - position[axis]) <= distance) { distance = Math.abs(candidate - position[axis]); snapped[axis] = candidate; }
      });
    }
  }
  const moving = part === "point" ? [original, original.in, original.out].filter((p): p is SplineCoordinate => !!p) : [current];
  const movingLocal = moving.map(p => splineLocal(spline, p));
  const dx = clamp(snapped.x - local.x, spline.width - 100000 - Math.min(...movingLocal.map(p => p.x)), 100000 - Math.max(...movingLocal.map(p => p.x)));
  const dy = clamp(snapped.y - local.y, spline.height - 100000 - Math.min(...movingLocal.map(p => p.y)), 100000 - Math.max(...movingLocal.map(p => p.y)));
  const shift = (p: SplineCoordinate): SplineCoordinate => ({ x: p.x * spline.width + dx, y: p.y * spline.height + dy });
  const toLocal = (p: SplineCoordinate): SplineCoordinate => splineLocal(spline, p);
  const points = spline.points.map((point, i) => {
    const move = i === index;
    const anchor = move && part === "point" ? shift(point) : toLocal(point);
    const inPoint = point.in ?? (move && part === "in" ? current : undefined);
    const outPoint = point.out ?? (move && part === "out" ? current : undefined);
    let incoming = inPoint ? (move && (part === "point" || part === "in") ? shift(inPoint) : toLocal(inPoint)) : undefined;
    let outgoing = outPoint ? (move && (part === "point" || part === "out") ? shift(outPoint) : toLocal(outPoint)) : undefined;
    if (move && mirror && part === "in" && incoming) outgoing = { x: 2 * anchor.x - incoming.x, y: 2 * anchor.y - incoming.y };
    if (move && mirror && part === "out" && outgoing) incoming = { x: 2 * anchor.x - outgoing.x, y: 2 * anchor.y - outgoing.y };
    return { ...anchor, ...(incoming ? { in: incoming } : {}), ...(outgoing ? { out: outgoing } : {}) };
  });
  const all = points.flatMap(p => [p, ...(p.in ? [p.in] : []), ...(p.out ? [p.out] : [])]);
  const left = Math.min(0, ...all.map(p => p.x)), top = Math.min(0, ...all.map(p => p.y));
  const width = Math.max(1, spline.width, ...all.map(p => p.x)) - left;
  const height = Math.max(1, spline.height, ...all.map(p => p.y)) - top;
  const normalize = (p: Point): Point => ({ x: clamp((p.x - left) / width, 0, 1), y: clamp((p.y - top) / height, 0, 1) });
  const normalized = points.map(p => ({ ...normalize(p), ...(p.in ? { in: normalize(p.in) } : {}), ...(p.out ? { out: normalize(p.out) } : {}) }));
  return { ...withPoints(spline, normalized), width, height, transform: multiply(spline.transform, [1, 0, 0, 1, left, top]) };
}
