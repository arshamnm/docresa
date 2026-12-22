import assert from "node:assert/strict";
import test from "node:test";
import { csrfFetch, refreshCsrfToken } from "./csrf.ts";

test("mutation requests bootstrap a fresh CSRF token and refresh without replay on 403", async () => {
  const originalFetch = globalThis.fetch;
  const calls = [];
  globalThis.fetch = async (input, init = {}) => {
    const path = input instanceof Request ? new URL(input.url).pathname : new URL(input.toString(), "http://docresa.local").pathname;
    calls.push({ path, init });
    if (path === "/auth/csrf") {
      return new Response(JSON.stringify({ requestToken: `token-${calls.length}` }), {
        status: 200,
        headers: { "content-type": "application/json" },
      });
    }
    return new Response(null, { status: 403 });
  };

  try {
    assert.equal(await refreshCsrfToken(), "token-1");
    const response = await csrfFetch("/api/v1/documents", { method: "POST", body: "{}" });
    assert.equal(response.status, 403);
    assert.deepEqual(calls.map(call => call.path), ["/auth/csrf", "/auth/csrf", "/api/v1/documents", "/auth/csrf"]);
    assert.equal(calls[2].init.headers.get("X-CSRF-TOKEN"), "token-2");
    assert.equal(calls[2].init.credentials, "include");
    assert.equal(calls[2].init.cache, "no-store");
  } finally {
    globalThis.fetch = originalFetch;
  }
});
