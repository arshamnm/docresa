import type { Element } from "../../../../../packages/document-schema/src/generated/document-v1";

type Matrix = Element["transform"];
const multiply = (parent: Matrix, local: Matrix): Matrix => [
  parent[0] * local[0] + parent[2] * local[1],
  parent[1] * local[0] + parent[3] * local[1],
  parent[0] * local[2] + parent[2] * local[3],
  parent[1] * local[2] + parent[3] * local[3],
  parent[0] * local[4] + parent[2] * local[5] + parent[4],
  parent[1] * local[4] + parent[3] * local[5] + parent[5],
];
const mapPoint = (matrix: Matrix, point: { x: number; y: number }) => ({
  x: matrix[0] * point.x + matrix[2] * point.y + matrix[4],
  y: matrix[1] * point.x + matrix[3] * point.y + matrix[5],
});

export type LayerOperation<T> = { ok: true; value: T } | { ok: false; reason: string };
export type GroupResult = { elements: Element[]; groupId: string };
export type DuplicateResult = { elements: Element[]; ids: string[] };

export function findElement(elements: readonly Element[], id: string): Element | null {
  for (const element of elements) {
    if (element.id === id) return element;
    if (element.kind === "group") {
      const nested = findElement(element.children, id);
      if (nested) return nested;
    }
  }
  return null;
}

export function updateElementInTree(elements: readonly Element[], id: string, update: (element: Element) => Element): Element[] {
  return elements.map(element => {
    if (element.id === id) return update(element);
    if (element.kind === "group") {
      const children = updateElementInTree(element.children, id, update);
      if (children.some((child, index) => child !== element.children[index])) return { ...element, children };
    }
    return element;
  });
}

export function deleteElements(elements: readonly Element[], ids: ReadonlySet<string>): Element[] {
  return elements
    .filter(element => !ids.has(element.id))
    .map(element => element.kind === "group" ? { ...element, children: deleteElements(element.children, ids) } : element);
}

function bounds(element: Element) {
  const corners = [
    mapPoint(element.transform, { x: 0, y: 0 }),
    mapPoint(element.transform, { x: element.width, y: 0 }),
    mapPoint(element.transform, { x: 0, y: element.height }),
    mapPoint(element.transform, { x: element.width, y: element.height }),
  ];
  return {
    left: Math.min(...corners.map(point => point.x)),
    top: Math.min(...corners.map(point => point.y)),
    right: Math.max(...corners.map(point => point.x)),
    bottom: Math.max(...corners.map(point => point.y)),
  };
}

function groupSiblings(siblings: readonly Element[], ids: ReadonlySet<string>, groupId: string): LayerOperation<GroupResult> {
  if (ids.size < 2) return { ok: false, reason: "select_multiple_siblings" };
  const selected = siblings.filter(element => ids.has(element.id));
  if (selected.length !== ids.size) return { ok: false, reason: "selection_not_siblings" };
  const boxes = selected.map(bounds);
  const left = Math.min(...boxes.map(box => box.left));
  const top = Math.min(...boxes.map(box => box.top));
  const right = Math.max(...boxes.map(box => box.right));
  const bottom = Math.max(...boxes.map(box => box.bottom));
  const group: Element = {
    kind: "group",
    id: groupId,
    name: "گروه تازه",
    visible: true,
    locked: false,
    opacity: 1,
    width: right - left,
    height: bottom - top,
    transform: [1, 0, 0, 1, left, top],
    children: selected.map(element => ({ ...element, transform: multiply([1, 0, 0, 1, -left, -top], element.transform) })),
  };
  const lastSelectedIndex = siblings.reduce((last, element, index) => ids.has(element.id) ? index : last, -1);
  const insertIndex = siblings.slice(0, lastSelectedIndex).filter(element => !ids.has(element.id)).length;
  const remaining = siblings.filter(element => !ids.has(element.id));
  remaining.splice(insertIndex, 0, group);
  return { ok: true, value: { elements: remaining, groupId } };
}

export function groupElementsInTree(elements: readonly Element[], ids: ReadonlySet<string>, groupId: string): LayerOperation<GroupResult> {
  if (ids.size < 2) return { ok: false, reason: "select_multiple_siblings" };
  const atRoot = elements.filter(element => ids.has(element.id));
  if (atRoot.length === ids.size) return groupSiblings(elements, ids, groupId);

  for (let index = 0; index < elements.length; index += 1) {
    const element = elements[index]!;
    if (element.kind !== "group") continue;
    const matching = element.children.filter(child => ids.has(child.id));
    if (matching.length === ids.size) {
      const grouped = groupSiblings(element.children, ids, groupId);
      if (grouped.ok) {
        const next = [...elements];
        next[index] = { ...element, children: grouped.value.elements };
        return { ok: true, value: { elements: next, groupId } };
      }
    }
    const nested = groupElementsInTree(element.children, ids, groupId);
    if (nested.ok) {
      const next = [...elements];
      next[index] = { ...element, children: nested.value.elements };
      return { ok: true, value: { elements: next, groupId } };
    }
  }
  return { ok: false, reason: "selection_not_siblings" };
}

export function ungroupElementInTree(elements: readonly Element[], id: string): LayerOperation<Element[]> {
  const index = elements.findIndex(element => element.id === id);
  if (index >= 0) {
    const group = elements[index]!;
    if (group.kind !== "group") return { ok: false, reason: "not_a_group" };
    if (group.opacity !== 1) return { ok: false, reason: "reset_group_opacity_before_ungroup" };
    const inherit = (child: Element, visible: boolean, locked: boolean): Element => {
      const effectiveVisible = child.visible && visible;
      const effectiveLocked = child.locked || locked;
      if (child.kind === "group") return { ...child, visible: effectiveVisible, locked: effectiveLocked, children: child.children.map(nested => inherit(nested, effectiveVisible, effectiveLocked)) };
      return { ...child, visible: effectiveVisible, locked: effectiveLocked };
    };
    const children = group.children.map(child => ({
      ...inherit(child, group.visible, group.locked),
      transform: multiply(group.transform, child.transform),
    }));
    return { ok: true, value: [...elements.slice(0, index), ...children, ...elements.slice(index + 1)] };
  }
  for (let index = 0; index < elements.length; index += 1) {
    const element = elements[index]!;
    if (element.kind !== "group") continue;
    const nested = ungroupElementInTree(element.children, id);
    if (nested.ok) {
      const next = [...elements];
      next[index] = { ...element, children: nested.value };
      return { ok: true, value: next };
    }
  }
  return { ok: false, reason: "layer_not_found" };
}

function cloneWithNewIds(element: Element, makeId: () => string): Element {
  if (element.kind === "group") return { ...element, id: makeId(), children: element.children.map(child => cloneWithNewIds(child, makeId)) };
  return { ...element, id: makeId() };
}

export function duplicateSiblings(elements: readonly Element[], ids: ReadonlySet<string>, makeId: () => string = () => crypto.randomUUID()): LayerOperation<DuplicateResult> {
  const selected = elements.filter(element => ids.has(element.id));
  if (ids.size === 0 || selected.length !== ids.size) return { ok: false, reason: "selection_not_siblings" };
  const clones = selected.map(element => {
    const clone = cloneWithNewIds(element, makeId);
    return { ...clone, transform: [clone.transform[0], clone.transform[1], clone.transform[2], clone.transform[3], clone.transform[4] + 10, clone.transform[5] + 10] as Element["transform"] };
  });
  const lastSelectedIndex = elements.reduce((last, element, index) => ids.has(element.id) ? index : last, -1);
  const result = [...elements];
  result.splice(lastSelectedIndex + 1, 0, ...clones);
  return { ok: true, value: { elements: result, ids: clones.map(element => element.id) } };
}

export function duplicateElementsInTree(elements: readonly Element[], ids: ReadonlySet<string>, makeId: () => string = () => crypto.randomUUID()): LayerOperation<DuplicateResult> {
  const atRoot = elements.filter(element => ids.has(element.id));
  if (atRoot.length === ids.size) return duplicateSiblings(elements, ids, makeId);
  for (let index = 0; index < elements.length; index += 1) {
    const element = elements[index]!;
    if (element.kind !== "group") continue;
    const direct = element.children.filter(child => ids.has(child.id));
    if (direct.length === ids.size) {
      const duplicated = duplicateSiblings(element.children, ids, makeId);
      if (!duplicated.ok) return duplicated;
      const next = [...elements];
      next[index] = { ...element, children: duplicated.value.elements };
      return { ok: true, value: { elements: next, ids: duplicated.value.ids } };
    }
    const nested = duplicateElementsInTree(element.children, ids, makeId);
    if (nested.ok) {
      const next = [...elements];
      next[index] = { ...element, children: nested.value.elements };
      return { ok: true, value: nested.value };
    }
  }
  return { ok: false, reason: "selection_not_siblings" };
}

export function reorderLayer(elements: readonly Element[], id: string, direction: -1 | 1): Element[] {
  const index = elements.findIndex(element => element.id === id);
  if (index >= 0) {
    const destination = index + direction;
    if (destination < 0 || destination >= elements.length) return [...elements];
    const result = [...elements];
    [result[index], result[destination]] = [result[destination]!, result[index]!];
    return result;
  }
  return elements.map(element => element.kind === "group" ? { ...element, children: reorderLayer(element.children, id, direction) } : element);
}

export function moveLayerRelative(elements: readonly Element[], sourceId: string, targetId: string, placement: "before" | "after"): Element[] | null {
  if (sourceId === targetId) return null;
  const source = elements.findIndex(element => element.id === sourceId);
  const target = elements.findIndex(element => element.id === targetId);
  if (source >= 0 && target >= 0) {
    const result = [...elements];
    const [moved] = result.splice(source, 1);
    const destination = result.findIndex(element => element.id === targetId);
    result.splice(destination + (placement === "after" ? 1 : 0), 0, moved!);
    return result;
  }
  for (let index = 0; index < elements.length; index++) {
    const element = elements[index]!;
    if (element.kind !== "group") continue;
    const children = moveLayerRelative(element.children, sourceId, targetId, placement);
    if (children) {
      const result = [...elements];
      result[index] = { ...element, children };
      return result;
    }
  }
  return null;
}
