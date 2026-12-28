import assert from "node:assert/strict";
import test from "node:test";
import { toastDuration } from "./toast-timing.ts";

test("toast duration grows with text and stays within readable bounds", () => {
  assert.equal(toastDuration(0), 4000);
  assert.ok(toastDuration(100) > toastDuration(20));
  assert.equal(toastDuration(1000), 15000);
});
