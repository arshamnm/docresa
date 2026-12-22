import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";
import { createCanvas } from "canvas";
import test from "node:test";
import path from "node:path";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const script = path.join(root, "src", "normalize-raster.mjs");
const canvas = createCanvas(2, 3);
canvas.getContext("2d").fillRect(0, 0, 2, 3);
const png = canvas.toBuffer("image/png");

function run(input, pixels = 100, outputBytes = 1024 * 1024) {
  return spawnSync(process.execPath, [script, String(pixels), String(outputBytes)], {
    input,
    maxBuffer: outputBytes + 4096,
  });
}

test("raster normalizer re-encodes bounded PNG and reports dimensions", () => {
  const result = run(png);
  assert.equal(result.status, 0, result.stderr.toString());
  assert.ok(result.stdout.subarray(0, 8).equals(Buffer.from([137, 80, 78, 71, 13, 10, 26, 10])));
  assert.deepEqual(JSON.parse(result.stderr.toString()), {
    width: 2,
    height: 3,
    inputBytes: png.length,
    outputBytes: result.stdout.length,
  });
});

test("raster normalizer rejects a false signature and oversized dimensions", () => {
  assert.notEqual(run(Buffer.from("not-an-image")).status, 0);
  assert.notEqual(run(png, 5).status, 0);
});

test("raster normalizer bounds input and output", () => {
  assert.notEqual(run(png, 100, 64).status, 0);
});
