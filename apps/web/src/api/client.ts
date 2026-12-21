import createClient from "openapi-fetch";
import type { paths } from "./generated.js";

export const api = createClient<paths>({
  baseUrl: "",
  fetch: (request) => fetch(request, { credentials: "same-origin", cache: "no-store" }),
});
