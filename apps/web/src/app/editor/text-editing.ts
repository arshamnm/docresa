import type { TextSegment } from "../../../../../packages/document-schema/src/generated/document-v1";

export type TokenRange = { start: number; end: number; segment: Extract<TextSegment, { kind: "variable" }> };

export function projectTextSegments(segments: TextSegment[]) {
  let value = "";
  const tokens: TokenRange[] = [];
  for (const segment of segments) {
    if (segment.kind === "literal") value += segment.text;
    else {
      const marker = `⟦${segment.variableId}⟧`;
      tokens.push({ start: value.length, end: value.length + marker.length, segment });
      value += marker;
    }
  }
  return { value, tokens };
}

export function parseTextProjection(value: string, tokens: TokenRange[]): TextSegment[] {
  const segments: TextSegment[] = [];
  let cursor = 0;
  for (const token of tokens) {
    const marker = `⟦${token.segment.variableId}⟧`;
    const start = value.indexOf(marker, cursor);
    if (start < 0) continue;
    if (start > cursor) segments.push({ kind: "literal", text: value.slice(cursor, start) });
    segments.push(token.segment);
    cursor = start + marker.length;
  }
  if (cursor < value.length) segments.push({ kind: "literal", text: value.slice(cursor) });
  return segments.filter(segment => segment.kind !== "literal" || segment.text.length > 0);
}

export function expandSelectionOverTokens(start: number, end: number, tokens: TokenRange[]) {
  let nextStart = start;
  let nextEnd = end;
  for (const token of tokens) {
    const touches = start === end
      ? start > token.start && start < token.end
      : start < token.end && end > token.start;
    if (touches) {
      nextStart = Math.min(nextStart, token.start);
      nextEnd = Math.max(nextEnd, token.end);
    }
  }
  return { start: nextStart, end: nextEnd };
}
