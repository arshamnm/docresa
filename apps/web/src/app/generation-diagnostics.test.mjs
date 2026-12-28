import assert from "node:assert/strict";
import test from "node:test";
import { unusedColumnMessage } from "./generation-diagnostics.ts";

test("unused column diagnostics name the matching column", () => {
  const columns = [{ id: "a", header: "نام" }, { id: "b", header: "شهر" }];
  assert.match(unusedColumnMessage("b", columns), /«شهر»/);
  assert.doesNotMatch(unusedColumnMessage("b", columns), /«نام»/);
  assert.match(unusedColumnMessage("missing", columns), /استفاده‌نشده/);
});
