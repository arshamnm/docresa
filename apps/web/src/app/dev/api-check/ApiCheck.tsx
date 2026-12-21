"use client";

import { useEffect, useState } from "react";
import { api } from "../../../api/client";

type CheckResult =
  | { state: "checking" }
  | { state: "connected"; status: number; configVersion: string }
  | { state: "unavailable"; status: number | null; code: string | null };

export default function ApiCheck() {
  const [result, setResult] = useState<CheckResult>({ state: "checking" });

  useEffect(() => {
    let active = true;
    void api.GET("/api/v1/capabilities").then(({ data, error, response }) => {
      if (!active) return;
      if (response.ok && data) {
        setResult({ state: "connected", status: response.status, configVersion: data.configVersion });
      } else {
        setResult({
          state: "unavailable",
          status: response.status,
          code: error && typeof error === "object" && "code" in error ? String(error.code) : null,
        });
      }
    }).catch(() => {
      if (active) setResult({ state: "unavailable", status: null, code: null });
    });
    return () => { active = false; };
  }, []);

  return (
    <main>
      <h1>بررسی اتصال API در محیط توسعه</h1>
      {result.state === "checking" && <p>در حال بررسی پاسخ API…</p>}
      {result.state === "connected" && (
        <p role="status">اتصال واقعی برقرار است (HTTP {result.status}، نسخه پیکربندی {result.configVersion}).</p>
      )}
      {result.state === "unavailable" && (
        <p role="status">اتصال برقرار نشد{result.status ? ` (HTTP ${result.status})` : ""}{result.code ? `، کد ${result.code}` : ""}.</p>
      )}
    </main>
  );
}
