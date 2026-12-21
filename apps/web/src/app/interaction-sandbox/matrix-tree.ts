import type { Element } from "../../../../../packages/document-schema/src/generated/document-v1";

export type Affine = [number, number, number, number, number, number];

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

export function worldTransform(element: Element, parent: Affine = [1, 0, 0, 1, 0, 0]): Affine {
  const transform = multiply(parent, element.transform);
  return transform;
}

export function ungroupToWorld(elements: Element[]): Element[] {
  const output: Element[] = [];
  const visit = (element: Element, parent: Affine) => {
    const transform = multiply(parent, element.transform);
    if (element.kind === "group") {
      for (const child of element.children) visit(child, transform);
      return;
    }
    output.push({ ...element, transform });
  };
  for (const element of elements) visit(element, [1, 0, 0, 1, 0, 0]);
  return output;
}

export function groupAtRoot(elements: Element[], selectedIds: Set<string>, groupId: string): Element[] {
  if (selectedIds.size < 2) return elements;
  const selected = elements.filter(element => selectedIds.has(element.id));
  if (selected.length !== selectedIds.size) return elements;
  const firstIndex = elements.findIndex(element => selectedIds.has(element.id));
  const corners = selected.flatMap(element => {
    const [a, b, c, d, e, f] = element.transform;
    return [[0, 0], [element.width, 0], [0, element.height], [element.width, element.height]].map(([x, y]) => [a * x! + c * y! + e, b * x! + d * y! + f]);
  });
  const left = Math.min(...corners.map(([x]) => x!));
  const top = Math.min(...corners.map(([, y]) => y!));
  const right = Math.max(...corners.map(([x]) => x!));
  const bottom = Math.max(...corners.map(([, y]) => y!));
  const origin: Affine = [1, 0, 0, 1, -left, -top];
  const rest = elements.filter(element => !selectedIds.has(element.id));
  const group: Element = {
    kind: "group",
    id: groupId,
    name: "Group",
    visible: true,
    locked: false,
    opacity: 1,
    width: right - left,
    height: bottom - top,
    transform: [1, 0, 0, 1, left, top],
    children: selected.map(element => ({ ...element, transform: multiply(origin, element.transform) } as Element)),
  };
  const output = [...rest];
  output.splice(Math.min(firstIndex, output.length), 0, group);
  return output;
}

export function translate(transform: Affine, dx: number, dy: number): Affine {
  return [transform[0], transform[1], transform[2], transform[3], transform[4] + dx, transform[5] + dy];
}

export function clampZoom(zoom: number, delta: number): number {
  return Math.min(2, Math.max(0.5, Number((zoom + delta).toFixed(2))));
}
