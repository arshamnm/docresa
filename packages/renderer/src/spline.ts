import type { Spline } from "../../document-schema/src/generated/document-v1.js";

export function splinePath(spline: Spline): string {
  const point = (p: { x: number; y: number }) => `${p.x * spline.width} ${p.y * spline.height}`;
  const first = spline.points[0];
  let path = `M ${point(first)}`;
  for (let index = 1; index < spline.points.length; index++) {
    const previous = spline.points[index - 1]!;
    const current = spline.points[index]!;
    path += ` C ${point(previous.out ?? previous)} ${point(current.in ?? current)} ${point(current)}`;
  }
  return path;
}
