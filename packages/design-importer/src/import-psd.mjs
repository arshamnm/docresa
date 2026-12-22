import { mkdir, writeFile } from "node:fs/promises";
import { randomUUID } from "node:crypto";
import { createCanvas, ImageData } from "canvas";
import { readPsd } from "ag-psd";
import "ag-psd/initialize-canvas.js";

const [maximumSourceBytesText, maximumDecodedBytesText, outputDirectory] = process.argv.slice(2);
const maximumSourceBytes = Number(maximumSourceBytesText);
const maximumDecodedBytes = Number(maximumDecodedBytesText);
if (!Number.isSafeInteger(maximumSourceBytes) || maximumSourceBytes < 64
  || !Number.isSafeInteger(maximumDecodedBytes) || maximumDecodedBytes < 4 || !outputDirectory) {
  fail("invalid_limits", 2);
}

const limits = { pixels: Math.floor(maximumDecodedBytes / 4), elements: 5000, depth: 16 };
const cleanName = (value, fallback) => {
  const name = String(value ?? "").replace(/[\u0000-\u001f\u007f\u202a-\u202e\u2066-\u2069]/g, " ").trim().slice(0, 120);
  return name || fallback;
};
function fail(code, exit = 1) {
  process.stderr.write(JSON.stringify({ error: code }));
  process.exit(exit);
}
function asColor(value) {
  if (!value || typeof value !== "object") return "#000000";
  const r = Math.max(0, Math.min(255, Math.round(Number(value.r) || 0)));
  const g = Math.max(0, Math.min(255, Math.round(Number(value.g) || 0)));
  const b = Math.max(0, Math.min(255, Math.round(Number(value.b) || 0)));
  return `#${[r, g, b].map(x => x.toString(16).padStart(2, "0")).join("")}`;
}
function readHeader(bytes) {
  if (bytes.length < 26 || bytes.toString("ascii", 0, 4) !== "8BPS") throw new Error("invalid_psd_signature");
  const version = bytes.readUInt16BE(4);
  if (version !== 1) throw new Error("unsupported_psd_version");
  const channels = bytes.readUInt16BE(12);
  const height = bytes.readUInt32BE(14);
  const width = bytes.readUInt32BE(18);
  const bits = bytes.readUInt16BE(22);
  const colorMode = bytes.readUInt16BE(24);
  if (!width || !height || width * height > limits.pixels) throw new Error("psd_canvas_limit");
  if (channels < 3 || channels > 56 || bits !== 8 || colorMode !== 3) throw new Error("unsupported_psd_color_mode");
  return { width, height };
}
function inspectLayerTree(layers, depth, budget) {
  if (depth > limits.depth) throw new Error("psd_layer_depth_limit");
  if (!Array.isArray(layers)) return;
  for (const layer of layers) {
    if (++budget.count > limits.elements) throw new Error("psd_layer_count_limit");
    const width = Math.max(0, Number(layer.right ?? 0) - Number(layer.left ?? 0));
    const height = Math.max(0, Number(layer.bottom ?? 0) - Number(layer.top ?? 0));
    const pixels = width * height;
    if (!Number.isSafeInteger(pixels) || pixels > limits.pixels) throw new Error("psd_layer_dimensions_limit");
    if (pixels > 0 && !layer.children?.length) budget.decodedBytes += pixels * 4;
    const mask = layer.mask;
    if (mask && !mask.disabled) {
      const maskWidth = Math.max(0, Number(mask.right ?? 0) - Number(mask.left ?? 0));
      const maskHeight = Math.max(0, Number(mask.bottom ?? 0) - Number(mask.top ?? 0));
      const maskPixels = maskWidth * maskHeight;
      if (!Number.isSafeInteger(maskPixels) || maskPixels > limits.pixels) throw new Error("psd_layer_dimensions_limit");
      budget.decodedBytes += maskPixels * 4;
    }
    if (budget.decodedBytes > maximumDecodedBytes) throw new Error("psd_decoded_bytes_limit");
    inspectLayerTree(layer.children, depth + 1, budget);
  }
}
const warnings = new Set();
function nativeText(layer) {
  const text = layer.text;
  if (!text || typeof text.text !== "string" || !text.text || text.orientation === "vertical" || text.warp || text.textOnPath || (text.styleRuns?.length ?? 0) > 1) return null;
  const style = text.style;
  const fontName = style?.font?.name?.trim().toLowerCase();
  const fontId = /vazirmatn/.test(fontName ?? "") ? "vazirmatn" : /noto sans/.test(fontName ?? "") ? "noto-sans" : null;
  const size = Number(style?.fontSize);
  if (!fontId || !Number.isFinite(size) || size <= 0 || size > 1000 || style?.fauxItalic || style?.horizontalScale !== undefined && style.horizontalScale !== 100 || style?.verticalScale !== undefined && style.verticalScale !== 100 || style?.tracking || style?.kerning || style?.strokeFlag) return null;
  const left = Number(layer.left ?? text.left ?? 0); const top = Number(layer.top ?? text.top ?? 0);
  const right = Number(layer.right ?? text.right ?? left + 1); const bottom = Number(layer.bottom ?? text.bottom ?? top + size * 1.5);
  const width = Math.max(1, right - left); const height = Math.max(1, bottom - top);
  const angle = Number(text.transform?.[1] ?? 0); const scaleX = Number(text.transform?.[0] ?? 1); const scaleY = Number(text.transform?.[3] ?? 1);
  if (Math.abs(angle) > 1e-6 || Math.abs(Number(text.transform?.[2] ?? 0)) > 1e-6 || !Number.isFinite(scaleX) || !Number.isFinite(scaleY) || scaleX <= 0 || scaleY <= 0 || Math.abs(scaleX - scaleY) > 1e-4) return null;
  if (fontId !== fontName?.replace(/\s+/g, "-").replace(/[^a-z0-9-]/g, "")) warnings.add("font_substitution");
  const paragraph = text.paragraphStyle;
  const alignment = paragraph?.justification === "center" ? "center" : paragraph?.justification === "right" ? "end" : "start";
  return { kind: "text", id: randomUUID(), name: cleanName(layer.name, "Text"), visible: !layer.hidden, locked: false,
    opacity: Math.max(0, Math.min(1, Number(layer.opacity ?? 255) / 255)), width, height,
    transform: [1, 0, 0, 1, left, top], segments: [{ kind: "literal", text: text.text }], fontId, fontSize: size,
    fontWeight: style?.fauxBold ? 700 : 400, color: asColor(style?.fillColor), alignment,
    direction: /[\u0590-\u08ff]/u.test(text.text) ? "rtl" : "ltr", lineHeight: 1.2, wrap: text.shapeType === "box" ? "word" : "none", overflow: "clip" };
}
async function writeLayerPng(layer, index) {
  const image = layer.imageData;
  if (!image?.data || !image.width || !image.height) return null;
  const canvas = createCanvas(image.width, image.height);
  const context = canvas.getContext("2d");
  const data = image.data instanceof Uint8ClampedArray ? image.data : new Uint8ClampedArray(image.data);
  context.putImageData(new ImageData(data, image.width, image.height), 0, 0);
  const fileName = `layer-${String(index).padStart(5, "0")}.png`;
  await writeFile(`${outputDirectory}/${fileName}`, canvas.toBuffer("image/png"), { flag: "wx" });
  return fileName;
}
let fileBytes = 0;
const chunks = [];
for await (const chunk of process.stdin) {
  fileBytes += chunk.length;
  if (fileBytes > maximumSourceBytes) fail("psd_source_too_large");
  chunks.push(chunk);
}
const input = Buffer.concat(chunks, fileBytes);
try {
  const dimensions = readHeader(input);
  // Pass 1 reads only PSD structure and declared bounds. No layer/composite pixels are decoded.
  const metadata = readPsd(input, { skipLayerImageData: true, skipCompositeImageData: true, skipThumbnail: true,
    skipLinkedFilesData: true, useImageData: true, imageResourcesWhitelist: [], totalMemoryLimit: maximumDecodedBytes });
  if (metadata.width !== dimensions.width || metadata.height !== dimensions.height || metadata.bitsPerChannel !== 8 || metadata.colorMode !== 3)
    throw new Error("psd_header_mismatch");
  const budget = { count: 0, decodedBytes: 0 };
  inspectLayerTree(metadata.children, 1, budget);

  // Pass 2 decodes layer pixels only after the complete metadata budget is accepted.
  const decoded = readPsd(input, { skipCompositeImageData: true, skipThumbnail: true, skipLinkedFilesData: true,
    useImageData: true, imageResourcesWhitelist: [], totalMemoryLimit: maximumDecodedBytes });
  await mkdir(outputDirectory, { recursive: false });
  let sequence = 0;
  async function convert(layers, depth) {
    if (depth > limits.depth) throw new Error("psd_layer_depth_limit");
    const output = [];
    for (const layer of layers ?? []) {
      const index = sequence++;
      const base = { name: cleanName(layer.name, `Layer ${index + 1}`), visible: !layer.hidden,
        opacity: Math.max(0, Math.min(1, Number(layer.opacity ?? 255) / 255)), left: Number(layer.left ?? 0), top: Number(layer.top ?? 0),
        blendMode: layer.blendMode ?? "normal" };
      if (layer.children?.length) {
        output.push({ ...base, kind: "group", children: await convert(layer.children, depth + 1) });
        continue;
      }
      if (layer.blendMode && layer.blendMode !== "normal") warnings.add("unsupported_blend_mode");
      const text = nativeText(layer);
      if (text) { output.push({ ...base, kind: "text", element: text }); continue; }
      if (layer.text) warnings.add("text_rasterized");
      const fileName = await writeLayerPng(layer, index);
      if (fileName) output.push({ ...base, kind: "raster", fileName,
        width: Number(layer.right ?? 0) - Number(layer.left ?? 0), height: Number(layer.bottom ?? 0) - Number(layer.top ?? 0) });
      else { warnings.add("layer_without_pixels"); output.push({ ...base, kind: "unsupported" }); }
    }
    return output;
  }
  const layers = await convert(decoded.children, 1);
  process.stdout.write(JSON.stringify({ width: dimensions.width, height: dimensions.height, layers,
    report: [...warnings].map(code => ({ code, severity: "warning" })), sourceBytes: fileBytes, decodedBudgetBytes: budget.decodedBytes }));
} catch (error) {
  for (const code of ["invalid_psd_signature", "unsupported_psd_version", "unsupported_psd_color_mode", "psd_canvas_limit", "psd_layer_depth_limit", "psd_layer_count_limit", "psd_layer_dimensions_limit", "psd_decoded_bytes_limit", "psd_header_mismatch"]) {
    if (error instanceof Error && error.message === code) fail(code);
  }
  fail("psd_decode_failed");
}
