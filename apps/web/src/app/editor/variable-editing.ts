import type { Element, TextSegment, Variable } from "../../../../../packages/document-schema/src/generated/document-v1";
import { expandSelectionOverTokens, projectTextSegments } from "./text-editing.ts";

export function validateVariableKey(key: string, variables: Variable[], ownId?: string): string | null {
  if (!/^[A-Za-z][A-Za-z0-9_]{0,63}$/.test(key)) return "کلید باید با حرف انگلیسی آغاز شود و فقط از حروف انگلیسی، عدد و زیرخط تشکیل شود.";
  if (variables.some(variable => variable.id !== ownId && variable.key.toLocaleLowerCase("en-US") === key.toLocaleLowerCase("en-US"))) return "این کلید در همین سند استفاده شده است.";
  return null;
}

export function nextVariableKey(variables: Variable[]) {
  let index = 1;
  while (variables.some(variable => variable.key.toLowerCase() === `field_${index}`)) index++;
  return `field_${index}`;
}

export function replaceVariableTokens(segments: TextSegment[], variableId: string, value: string): TextSegment[] {
  const result: TextSegment[] = [];
  for (const segment of segments) {
    if (segment.kind === "variable" && segment.variableId === variableId) {
      if (value) result.push({ kind: "literal", text: value });
    } else result.push(segment);
  }
  return result;
}

export function replaceVariableInElements(elements: Element[], variableId: string, value: string): Element[] {
  return elements.map(element => {
    if (element.kind === "text") return { ...element, segments: replaceVariableTokens(element.segments, variableId, value) };
    if (element.kind === "group") return { ...element, children: replaceVariableInElements(element.children, variableId, value) };
    return element;
  });
}

export function referencedVariableIds(elements: Element[]): Set<string> {
  const ids = new Set<string>();
  for (const element of elements) {
    if (element.kind === "text") for (const segment of element.segments) if (segment.kind === "variable") ids.add(segment.variableId);
    if (element.kind === "group") for (const id of referencedVariableIds(element.children)) ids.add(id);
  }
  return ids;
}

export function insertVariableAt(segments: TextSegment[], start: number, end: number, variableId: string) {
  const { value, tokens } = projectTextSegments(segments);
  const range = expandSelectionOverTokens(start, end, tokens);
  const next: TextSegment[] = [];
  let offset = 0;
  let inserted = false;
  const insert = () => {
    if (inserted) return;
    next.push({ kind: "variable", variableId });
    inserted = true;
  };
  for (const segment of segments) {
    const length = segment.kind === "literal" ? segment.text.length : `⟦${segment.variableId}⟧`.length;
    const segmentStart = offset;
    const segmentEnd = offset + length;
    if (segment.kind === "literal") {
      const leftEnd = Math.max(0, Math.min(length, range.start - segmentStart));
      const rightStart = Math.max(0, Math.min(length, range.end - segmentStart));
      const before = segment.text.slice(0, leftEnd);
      const after = segment.text.slice(rightStart);
      if (before) next.push({ kind: "literal", text: before });
      if (range.start >= segmentStart && range.start <= segmentEnd) insert();
      if (after) next.push({ kind: "literal", text: after });
    } else if (range.start <= segmentStart && range.end >= segmentEnd && range.end > range.start) {
      insert();
    } else {
      if (range.start === segmentStart) insert();
      next.push(segment);
      if (range.start === segmentEnd) insert();
    }
    offset = segmentEnd;
  }
  if (!inserted) insert();
  const markerLength = `⟦${variableId}⟧`.length;
  return { segments: next, caret: Math.min(value.length, range.start) + markerLength };
}

export function resolveVariablePreview(variables: Variable[], sampleValues: Record<string, string>, enabled: boolean) {
  return Object.fromEntries(variables.map(variable => [
    variable.id,
    enabled ? (sampleValues[variable.id]?.trim() || variable.defaultValue?.trim() || `‹${variable.label}›`) : `‹${variable.label}›`,
  ]));
}

export function textLayerName(segments: TextSegment[], variables: Variable[]) {
  return segments.map(segment => segment.kind === "literal" ? segment.text : variables.find(variable => variable.id === segment.variableId)?.label ?? "متغیر")
    .join("").trim().replace(/\s+/g, " ").slice(0, 80) || "متن تازه";
}

export function resolveDefaultPreview(variables: Variable[]) {
  return Object.fromEntries(variables.map(variable => [
    variable.id, variable.defaultValue?.trim() ? variable.defaultValue : variable.key,
  ]));
}
