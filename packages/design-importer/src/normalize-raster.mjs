import { createCanvas, loadImage } from "canvas";

const [maximumPixelsText, maximumOutputBytesText] = process.argv.slice(2);
const maximumPixels = Number(maximumPixelsText);
const maximumOutputBytes = Number(maximumOutputBytesText);
if (!Number.isSafeInteger(maximumPixels) || maximumPixels < 1
  || !Number.isSafeInteger(maximumOutputBytes) || maximumOutputBytes < 1024) {
  process.stderr.write(JSON.stringify({ error: "invalid_limits" }));
  process.exit(2);
}

function pngDimensions(bytes) {
  if (bytes.length < 33 || !bytes.subarray(0, 8).equals(Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]))
    || bytes.toString("ascii", 12, 16) !== "IHDR") throw new Error("invalid_png_header");
  let offset = 8;
  while (offset + 12 <= bytes.length) {
    const length = bytes.readUInt32BE(offset);
    if (offset + length + 12 > bytes.length) throw new Error("truncated_png_chunk");
    const name = bytes.toString("ascii", offset + 4, offset + 8);
    if (name === "acTL") throw new Error("animated_image_not_supported");
    offset += length + 12;
    if (name === "IEND") break;
  }
  return { width: bytes.readUInt32BE(16), height: bytes.readUInt32BE(20) };
}

function jpegDimensions(bytes) {
  if (bytes.length < 4 || bytes[0] !== 0xff || bytes[1] !== 0xd8) throw new Error("invalid_jpeg_header");
  let offset = 2;
  while (offset + 4 <= bytes.length) {
    while (offset < bytes.length && bytes[offset] !== 0xff) offset++;
    while (offset < bytes.length && bytes[offset] === 0xff) offset++;
    if (offset >= bytes.length) break;
    const marker = bytes[offset++];
    if (marker === 0xd9 || marker === 0xda) break;
    if (marker === 0x01 || marker >= 0xd0 && marker <= 0xd7) continue;
    if (offset + 2 > bytes.length) break;
    const length = bytes.readUInt16BE(offset);
    if (length < 2 || offset + length > bytes.length) throw new Error("truncated_jpeg_segment");
    if ([0xc0, 0xc1, 0xc2, 0xc3, 0xc5, 0xc6, 0xc7, 0xc9, 0xca, 0xcb, 0xcd, 0xce, 0xcf].includes(marker)) {
      if (length < 7) throw new Error("invalid_jpeg_frame");
      return { height: bytes.readUInt16BE(offset + 3), width: bytes.readUInt16BE(offset + 5) };
    }
    offset += length;
  }
  throw new Error("jpeg_dimensions_missing");
}

try {
  const chunks = [];
  let inputBytes = 0;
  for await (const chunk of process.stdin) {
    inputBytes += chunk.length;
    if (inputBytes > maximumOutputBytes) throw new Error("input_too_large");
    chunks.push(chunk);
  }
  const bytes = Buffer.concat(chunks, inputBytes);
  const png = bytes.length >= 8 && bytes.subarray(0, 8).equals(Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]));
  const jpeg = bytes.length >= 3 && bytes[0] === 0xff && bytes[1] === 0xd8 && bytes[2] === 0xff;
  if (!png && !jpeg) throw new Error("unsupported_image_signature");
  const dimensions = png ? pngDimensions(bytes) : jpegDimensions(bytes);
  if (!dimensions.width || !dimensions.height || dimensions.width * dimensions.height > maximumPixels) throw new Error("image_dimensions_exceeded");
  const image = await loadImage(bytes);
  if (image.width !== dimensions.width || image.height !== dimensions.height) throw new Error("image_dimensions_changed");
  let outputBytes = 0;
  if (png) {
    // Canvas premultiplies alpha and can change RGB values for transparent pixels.
    // A bounded, decoded PNG is already the canonical output; preserve its pixels and chunks.
    outputBytes = bytes.length;
    if (!process.stdout.write(bytes)) await new Promise(resolve => process.stdout.once("drain", resolve));
  } else {
    const canvas = createCanvas(image.width, image.height);
    const context = canvas.getContext("2d", { alpha: true });
    context.drawImage(image, 0, 0);
    for await (const chunk of canvas.createPNGStream()) {
      outputBytes += chunk.length;
      if (outputBytes > maximumOutputBytes) throw new Error("normalized_image_too_large");
      if (!process.stdout.write(chunk)) await new Promise(resolve => process.stdout.once("drain", resolve));
    }
  }
  process.stderr.write(JSON.stringify({ width: image.width, height: image.height, inputBytes, outputBytes }));
} catch (error) {
  process.stderr.write(JSON.stringify({ error: error instanceof Error ? error.message : "decode_failed" }));
  process.exitCode = 1;
}
