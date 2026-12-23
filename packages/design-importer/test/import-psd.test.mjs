import assert from "node:assert/strict";
import test from "node:test";
import { mkdtemp, readFile, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { spawn } from "node:child_process";
import { createCanvas, loadImage } from "canvas";
import { writePsdBuffer } from "ag-psd";
import "ag-psd/initialize-canvas.js";

function run(input, args) {
  return new Promise((resolve, reject) => {
    const script = new URL("../src/import-psd.mjs", import.meta.url).pathname;
    const child = spawn("prlimit", ["--as=8589934592", "--cpu=15", "--", process.execPath, "--max-old-space-size=128", script, ...args], { stdio: ["pipe", "pipe", "pipe"], timeout: 20_000 });
    const stdout = []; const stderr = [];
    child.stdout.on("data", chunk => stdout.push(chunk)); child.stderr.on("data", chunk => stderr.push(chunk));
    child.once("error", reject); child.once("close", code => resolve({ code, stdout: Buffer.concat(stdout).toString(), stderr: Buffer.concat(stderr).toString() }));
    child.stdin.end(input);
  });
}

function samplePsd() {
  const canvas = createCanvas(4, 3);
  const ctx = canvas.getContext("2d"); ctx.fillStyle = "#aa3311"; ctx.fillRect(0, 0, 4, 3);
  return writePsdBuffer({ width: 8, height: 6, children: [{ name: "Top pixel", left: 2, top: 1, right: 6, bottom: 4, canvas }] });
}

test("PSD two-pass import exports bounded editable layer manifest and normalized raster", async () => {
  const output = join(await mkdtemp(join(tmpdir(), "docresa-psd-")), "layers");
  try {
    const result = await run(samplePsd(), ["1048576", "1048576", output]);
    assert.equal(result.code, 0, result.stderr);
    const manifest = JSON.parse(result.stdout);
    assert.equal(manifest.width, 8); assert.equal(manifest.height, 6);
    assert.equal(manifest.layers[0].kind, "raster");
    assert.equal(manifest.layers[0].left, 2); assert.equal(manifest.layers[0].top, 1);
    const layerPng = await readFile(join(output, manifest.layers[0].fileName));
    assert.ok(layerPng.subarray(0, 8).equals(Buffer.from([137, 80, 78, 71, 13, 10, 26, 10])));
    const importedImage = await loadImage(layerPng);
    const importedCanvas = createCanvas(importedImage.width, importedImage.height);
    importedCanvas.getContext("2d").drawImage(importedImage, 0, 0);
    assert.deepEqual(importedCanvas.getContext("2d").getImageData(0, 0, 4, 3).data,
      new Uint8ClampedArray(Array.from({ length: 12 }, () => [170, 51, 17, 255]).flat()));
  } finally { await rm(join(output, ".."), { recursive: true, force: true }); }
});

test("PSD importer rejects signature and source byte over-limit before native decode", async () => {
  const output = join(await mkdtemp(join(tmpdir(), "docresa-psd-")), "layers");
  try {
    const invalid = await run(Buffer.from("nope"), ["1048576", "1048576", output]);
    assert.notEqual(invalid.code, 0); assert.match(invalid.stderr, /invalid_psd_signature/);
    const oversized = await run(Buffer.alloc(128), ["64", "1048576", output]);
    assert.notEqual(oversized.code, 0); assert.match(oversized.stderr, /psd_source_too_large/);
    const canvasLimit = await run(samplePsd(), ["1048576", "64", output]);
    assert.notEqual(canvasLimit.code, 0); assert.match(canvasLimit.stderr, /psd_canvas_limit/);
  } finally { await rm(join(output, ".."), { recursive: true, force: true }); }
});
