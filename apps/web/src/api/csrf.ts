type CsrfBootstrap = { requestToken: string };

let requestToken: string | undefined;

export async function refreshCsrfToken(): Promise<string> {
  const response = await fetch("/auth/csrf", { credentials: "include", cache: "no-store" });
  if (!response.ok) throw new Error("csrf_bootstrap_failed");
  const body = (await response.json()) as CsrfBootstrap;
  if (!body.requestToken) throw new Error("csrf_token_missing");
  requestToken = body.requestToken;
  return requestToken;
}

export async function csrfFetch(input: RequestInfo | URL, init: RequestInit = {}): Promise<Response> {
  const method = (init.method ?? (input instanceof Request ? input.method : "GET")).toUpperCase();
  if (["GET", "HEAD", "OPTIONS", "TRACE"].includes(method)) {
    return fetch(input, { ...init, credentials: "include", cache: "no-store" });
  }

  const token = requestToken ?? await refreshCsrfToken();
  const headers = new Headers(input instanceof Request ? input.headers : undefined);
  new Headers(init.headers).forEach((value, name) => headers.set(name, value));
  headers.set("X-CSRF-TOKEN", token);
  const response = await fetch(input, { ...init, headers, credentials: "include", cache: "no-store" });
  const path = input instanceof Request ? new URL(input.url).pathname : new URL(input.toString(), "http://docresa.local").pathname;
  const authStateTransition = (method === "POST" && ["/auth/login", "/auth/logout", "/auth/register", "/api/v1/account/password"].includes(path))
    || (method === "DELETE" && path === "/api/v1/account");
  if (response.status === 403 || (response.ok && authStateTransition)) {
    await refreshCsrfToken().catch(() => undefined);
  }
  return response;
}

export async function csrfUpload(input: string, body: Blob, onProgress: (percentage: number) => void): Promise<Response> {
  const token = requestToken ?? await refreshCsrfToken();
  return await new Promise<Response>((resolve, reject) => {
    const request = new XMLHttpRequest();
    request.open("POST", input);
    request.withCredentials = true;
    request.setRequestHeader("X-CSRF-TOKEN", token);
    request.setRequestHeader("Content-Type", "application/octet-stream");
    request.upload.onprogress = event => {
      if (event.lengthComputable) onProgress(Math.max(0, Math.min(100, Math.round(event.loaded / event.total * 100))));
    };
    request.onload = () => resolve(new Response(request.responseText, { status: request.status, statusText: request.statusText,
      headers: { "Content-Type": request.getResponseHeader("content-type") ?? "application/json" } }));
    request.onerror = () => reject(new Error("upload_network_error"));
    request.onabort = () => reject(new Error("upload_canceled"));
    request.send(body);
  });
}
