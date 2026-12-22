import assert from "node:assert/strict";
import test from "node:test";
import { csrfFetch, refreshCsrfToken } from "./csrf.ts";

test("mutation requests attach the cached CSRF token and refresh without replay on 403", async () => {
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
    assert.deepEqual(calls.map(call => call.path), ["/auth/csrf", "/api/v1/documents", "/auth/csrf"]);
    assert.equal(calls[1].init.headers.get("X-CSRF-TOKEN"), "token-1");
    assert.equal(calls[1].init.credentials, "include");
    assert.equal(calls[1].init.cache, "no-store");
  } finally {
    globalThis.fetch = originalFetch;
  }
});

test("successful registration refreshes the token for the newly authenticated session", async () => {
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
    return new Response(null, { status: 201 });
  };

  try {
    await refreshCsrfToken();
    assert.equal(await csrfFetch("/auth/register", { method: "POST", body: "{}" }).then(response => response.status), 201);
    assert.deepEqual(calls.map(call => call.path), ["/auth/csrf", "/auth/register", "/auth/csrf"]);
    assert.equal(calls[1].init.headers.get("X-CSRF-TOKEN"), "token-1");
  } finally {
    globalThis.fetch = originalFetch;
  }
});

test("password changes and deletion refresh CSRF across account auth transitions", async () => {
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
    return new Response(null, { status: path === "/api/v1/account" ? 202 : 204 });
  };

  try {
    await refreshCsrfToken();
    await csrfFetch("/api/v1/account/password", { method: "POST", body: "{}" });
    await csrfFetch("/api/v1/account", { method: "DELETE", body: "{}" });
    assert.deepEqual(calls.map(call => call.path), [
      "/auth/csrf", "/api/v1/account/password", "/auth/csrf", "/api/v1/account", "/auth/csrf",
    ]);
    assert.equal(calls[1].init.headers.get("X-CSRF-TOKEN"), "token-1");
    assert.equal(calls[3].init.headers.get("X-CSRF-TOKEN"), "token-3");
  } finally {
    globalThis.fetch = originalFetch;
  }
});
