import { readFile } from "node:fs/promises";
import { randomUUID } from "node:crypto";
import assert from "node:assert/strict";

const origin = "http://localhost:3000";
const cookies = new Map();
async function request(path, method = "GET", body, type, token) {
  const headers = new Headers({ origin });
  if (cookies.size) headers.set("cookie", [...cookies].map(([k,v]) => k + "=" + v).join("; "));
  if (type) headers.set("content-type", type);
  if (token) headers.set("x-csrf-token", token);
  const response = await fetch(origin + path, { method, headers, body });
  for (const cookie of response.headers.getSetCookie()) {
    const pair = cookie.split(";", 1)[0]; const i = pair.indexOf("=");
    if (i > 0) cookies.set(pair.slice(0,i), pair.slice(i+1));
  }
  return response;
}
async function csrf() {
  const r = await request("/auth/csrf"); assert.equal(r.status, 200);
  return (await r.json()).requestToken;
}
async function json(path, method, value) {
  return request(path, method, JSON.stringify(value), "application/json", await csrf());
}
const email = "wsl-smoke-" + randomUUID() + "@example.test";
const password = "LocalSmokePassword123!";
let registered = false;
try {
  let r = await json("/auth/register", "POST", { email, password, displayName: "WSL smoke", returnTo: "/workspace" });
  assert.ok(r.ok, "register " + r.status); registered = true;
  r = await json("/auth/login", "POST", { email, password, returnTo: "/workspace" });
  assert.ok(r.ok, "login " + r.status);
  const png = await readFile("packages/renderer/fixtures/goldens/bidi-mixed-line.full.png");
  r = await request("/api/v1/assets", "POST", png, "image/png", await csrf());
  assert.equal(r.status, 201, "raster asset " + r.status);
  console.log("PASS: WSL-backed raster asset normalization");
  for (const [format, bytes] of [["psd", await readFile("packages/design-importer/test/fixtures/import-raster.psd")], ["png", png]]) {
    r = await request("/api/v1/design-imports/upload?format=" + format, "POST", bytes, "application/octet-stream", await csrf());
    assert.equal(r.status, 202, format + " upload " + r.status);
    let session = await r.json();
    const deadline = Date.now() + 90000;
    while (["queued", "running"].includes(session.state) && Date.now() < deadline) {
      await new Promise(resolve => setTimeout(resolve, 500));
      r = await request("/api/v1/design-imports/" + session.id);
      assert.equal(r.status, 200); session = await r.json();
    }
    assert.equal(session.state, "needs_review", format + " state " + session.state + " " + session.errorCode);
    r = await request("/api/v1/design-imports/" + session.id + "/preview");
    assert.equal(r.status, 200); assert.ok((await r.json()).elements.length);
    console.log("PASS: WSL-backed " + format + " worker import and preview");
  }
} finally {
  if (registered) {
    try { const r = await json("/api/v1/account", "DELETE", { password }); console.log("Synthetic account deletion:", r.status); }
    catch { console.log("Synthetic account deletion could not be requested."); }
  }
}
