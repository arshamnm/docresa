import type { DocresaDocumentV1, Element as DocElement } from "../../document-schema/src/generated/document-v1.js";
import { splinePath } from "./spline.ts";

const SVG_NS = "http://www.w3.org/2000/svg";
const XHTML_NS = "http://www.w3.org/1999/xhtml";
const MAX_OWNED_DATA_URL_CHARS = 8 * 1024 * 1024;
const COLOR = /^#[0-9a-fA-F]{6}(?:[0-9a-fA-F]{2})?$/;

export interface OwnedAssetResolver {
  resolve(assetId: string): Promise<{ mediaType: string; dataUrl: string }>;
}

export interface RenderOptions {
  supportedFontIds: ReadonlySet<string>;
  fontCodePointRanges: Readonly<Record<string, readonly (readonly [number, number])[]>>;
  assets: OwnedAssetResolver;
}

export interface RenderedDocument {
  svg: SVGSVGElement;
  widthPx: number;
  heightPx: number;
}

export class RenderError extends Error {
  constructor(readonly code: string, readonly details: readonly string[] = []) {
    super(details.length === 0 ? code : `${code}:${details.join(",")}`);
    this.name = "RenderError";
  }
}

export function pagePixels(value: number, unit: "mm" | "px"): number {
  return unit === "mm" ? value * 96 / 25.4 : value;
}

function svgElement<K extends keyof SVGElementTagNameMap>(name: K): SVGElementTagNameMap[K] {
  return document.createElementNS(SVG_NS, name);
}

function xhtmlElement(name: string): HTMLElement {
  return document.createElementNS(XHTML_NS, name) as HTMLElement;
}

function setColor(element: SVGElement, name: string, color: string | null): void {
  if (color === null) {
    element.setAttribute(name, "none");
    return;
  }
  if (!COLOR.test(color)) throw new RenderError("invalid_color");
  element.setAttribute(name, color);
}

function setStroke(element: SVGElement, shape: { stroke: string | null; strokeWidth: number; strokeStyle?: "solid" | "dashed" | "dotted" }): void {
  setColor(element, "stroke", shape.stroke);
  element.setAttribute("stroke-width", String(shape.strokeWidth));
  if (shape.strokeStyle === "dashed") {
    element.setAttribute("stroke-dasharray", `${shape.strokeWidth * 3} ${shape.strokeWidth * 2}`);
  } else if (shape.strokeStyle === "dotted") {
    element.setAttribute("stroke-linecap", "round");
    element.setAttribute("stroke-dasharray", `0 ${shape.strokeWidth * 2}`);
  }
}

function setTransform(element: SVGElement, values: readonly number[]): void {
  if (values.length !== 6 || values.some(value => !Number.isFinite(value))) throw new RenderError("invalid_transform");
  element.setAttribute("transform", `matrix(${values.join(" ")})`);
}

function safeOwnedDataUrl(mediaType: string, dataUrl: string): string {
  const normalized = mediaType.toLowerCase();
  if (!new Set(["image/png", "image/jpeg", "image/webp", "image/svg+xml"]).has(normalized)) {
    throw new RenderError("unsupported_asset_type");
  }
  if (dataUrl.length > MAX_OWNED_DATA_URL_CHARS || !dataUrl.startsWith(`data:${normalized};base64,`)) {
    throw new RenderError("invalid_owned_asset");
  }
  return dataUrl;
}

function textContent(element: Extract<DocElement, { kind: "text" }>, values: Readonly<Record<string, string>>): string {
  return element.segments.map(segment => {
    if (segment.kind === "literal") return segment.text;
    return values[segment.variableId] ?? "";
  }).join("");
}

function unsupportedCodePoints(text: string, ranges: readonly (readonly [number, number])[] | undefined): string[] {
  if (!ranges) throw new RenderError("font_coverage_missing");
  const unsupported = new Set<string>();
  for (const character of text) {
    const codePoint = character.codePointAt(0)!;
    // Formatting controls, line breaks and variation selectors affect shaping/layout
    // but are not expected to have visible glyphs in a document font.
    if (/\p{Cf}|\p{Cc}/u.test(character) || (codePoint >= 0xfe00 && codePoint <= 0xfe0f) ||
        (codePoint >= 0xe0100 && codePoint <= 0xe01ef)) continue;
    if (!ranges.some(([start, end]) => codePoint >= start && codePoint <= end)) {
      unsupported.add(`U+${codePoint.toString(16).toUpperCase().padStart(4, "0")}`);
    }
  }
  return [...unsupported].sort();
}

async function imageNode(
  assetId: string,
  fit: "contain" | "cover" | "stretch",
  width: number,
  height: number,
  assets: OwnedAssetResolver,
): Promise<SVGImageElement> {
  const asset = await assets.resolve(assetId);
  const image = svgElement("image");
  image.setAttribute("x", "0");
  image.setAttribute("y", "0");
  image.setAttribute("width", String(width));
  image.setAttribute("height", String(height));
  image.setAttribute("preserveAspectRatio", fit === "stretch" ? "none" : fit === "cover" ? "xMidYMid slice" : "xMidYMid meet");
  image.setAttribute("href", safeOwnedDataUrl(asset.mediaType, asset.dataUrl));
  return image;
}

async function elementNode(
  element: DocElement,
  values: Readonly<Record<string, string>>,
  options: RenderOptions,
): Promise<SVGElement> {
  const group = svgElement("g");
  group.setAttribute("data-element-id", element.id);
  setTransform(group, element.transform);
  group.setAttribute("opacity", String(element.opacity));
  if (!element.visible) group.setAttribute("display", "none");

  switch (element.kind) {
    case "group": {
      for (const child of element.children) group.append(await elementNode(child, values, options));
      return group;
    }
    case "rectangle": {
      const rect = svgElement("rect");
      rect.setAttribute("width", String(element.width)); rect.setAttribute("height", String(element.height));
      rect.setAttribute("rx", String(element.cornerRadius));
      setColor(rect, "fill", element.fill); setStroke(rect, element); group.append(rect); return group;
    }
    case "ellipse": {
      const ellipse = svgElement("ellipse");
      ellipse.setAttribute("cx", String(element.width / 2)); ellipse.setAttribute("cy", String(element.height / 2));
      ellipse.setAttribute("rx", String(element.width / 2)); ellipse.setAttribute("ry", String(element.height / 2));
      setColor(ellipse, "fill", element.fill); setStroke(ellipse, element); group.append(ellipse); return group;
    }
    case "triangle": {
      const triangle = svgElement("polygon");
      triangle.setAttribute("points", `${element.width / 2},0 ${element.width},${element.height} 0,${element.height}`);
      setColor(triangle, "fill", element.fill); setStroke(triangle, element); group.append(triangle); return group;
    }
    case "line": {
      const line = svgElement("line");
      line.setAttribute("x1", "0"); line.setAttribute("y1", "0");
      line.setAttribute("x2", String(element.width)); line.setAttribute("y2", String(element.height));
      setStroke(line, element);
      group.append(line); return group;
    }
    case "spline": {
      const path = svgElement("path");
      path.setAttribute("d", splinePath(element));
      path.setAttribute("fill", "none");
      setStroke(path, element);
      group.append(path); return group;
    }
    case "image":
      group.append(await imageNode(element.assetId, element.fit, element.width, element.height, options.assets));
      return group;
    case "svg":
      group.append(await imageNode(element.assetId, element.fit, element.width, element.height, options.assets));
      return group;
    case "text": {
      if (!options.supportedFontIds.has(element.fontId)) throw new RenderError("unsupported_font");
      const content = textContent(element, values);
      const missing = unsupportedCodePoints(content, options.fontCodePointRanges[element.fontId]);
      if (missing.length > 0) throw new RenderError("unsupported_glyph", missing);
      const foreign = svgElement("foreignObject");
      foreign.setAttribute("x", "0"); foreign.setAttribute("y", "0");
      foreign.setAttribute("width", String(element.width)); foreign.setAttribute("height", String(element.height));
      foreign.setAttribute("overflow", "hidden");
      const block = xhtmlElement("div");
      block.setAttribute("xmlns", XHTML_NS);
      block.setAttribute("dir", element.direction);
      block.setAttribute("data-overflow-policy", element.overflow);
      block.setAttribute("lang", "fa");
      block.style.boxSizing = "border-box";
      block.style.width = "100%"; block.style.height = "100%";
      block.style.margin = "0"; block.style.padding = "0";
      block.style.overflow = element.overflow === "clip" ? "hidden" : "visible";
      block.style.color = element.color; block.style.fontFamily = `"${element.fontId}"`;
      block.style.fontSize = `${element.fontSize}px`; block.style.fontWeight = String(element.fontWeight);
      block.style.lineHeight = String(element.lineHeight); block.style.textAlign = element.alignment;
      block.style.whiteSpace = element.wrap === "none" ? "pre" : "pre-wrap";
      block.style.overflowWrap = element.wrap === "none" ? "normal" : "anywhere";
      block.style.unicodeBidi = "plaintext";
      for (const segment of element.segments) {
        if (segment.kind === "literal") { block.append(document.createTextNode(segment.text)); continue; }
        const value = values[segment.variableId] ?? "";
        if (!segment.style) { block.append(document.createTextNode(value)); continue; }
        const span = xhtmlElement("span");
        span.textContent = value;
        if (segment.style.color) span.style.color = segment.style.color;
        if (segment.style.fontSize) span.style.fontSize = `${segment.style.fontSize}px`;
        if (segment.style.fontWeight) span.style.fontWeight = String(segment.style.fontWeight);
        block.append(span);
      }
      foreign.append(block); group.append(foreign); return group;
    }
  }
}

export async function renderDocument(
  source: DocresaDocumentV1,
  resolvedValues: Readonly<Record<string, string>>,
  options: RenderOptions,
): Promise<RenderedDocument> {
  if (source.schemaVersion !== 1) throw new RenderError("unsupported_schema_version");
  const widthPx = pagePixels(source.page.width, source.page.unit);
  const heightPx = pagePixels(source.page.height, source.page.unit);
  if (![widthPx, heightPx].every(value => Number.isFinite(value) && value > 0)) throw new RenderError("invalid_page_size");

  const root = svgElement("svg");
  root.setAttribute("xmlns", SVG_NS);
  root.setAttribute("width", String(widthPx)); root.setAttribute("height", String(heightPx));
  root.setAttribute("viewBox", `0 0 ${widthPx} ${heightPx}`);
  root.setAttribute("overflow", "hidden");
  root.setAttribute("role", "img"); root.setAttribute("aria-label", "Document preview");
  const background = svgElement("rect");
  background.setAttribute("x", "0"); background.setAttribute("y", "0");
  background.setAttribute("width", String(widthPx)); background.setAttribute("height", String(heightPx));
  if (source.page.background.kind === "transparent") background.setAttribute("fill", "none");
  else if (source.page.background.kind === "color") setColor(background, "fill", source.page.background.color);
  else {
    const asset = await options.assets.resolve(source.page.background.assetId);
    const bgImage = svgElement("image");
    bgImage.setAttribute("width", String(widthPx)); bgImage.setAttribute("height", String(heightPx));
    bgImage.setAttribute("preserveAspectRatio", source.page.background.fit === "cover" ? "xMidYMid slice" : "xMidYMid meet");
    bgImage.setAttribute("href", safeOwnedDataUrl(asset.mediaType, asset.dataUrl));
    root.append(bgImage);
  }
  if (source.page.background.kind !== "image") root.append(background);
  for (const item of source.elements) root.append(await elementNode(item, resolvedValues, options));
  return { svg: root, widthPx, heightPx };
}

export { type DocresaDocumentV1 };
