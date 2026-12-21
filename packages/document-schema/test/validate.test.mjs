import assert from "node:assert/strict";
import { readFile, readdir } from "node:fs/promises";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import test from "node:test";
import { validateDocumentV1 } from "../dist/src/validate.js";

const root = fileURLToPath(new URL("../fixtures/", import.meta.url));
const assetIds = new Set([
  "30000000-0000-4000-a000-000000000001",
  "30000000-0000-4000-a000-000000000002",
]);
const fonts = new Set(["docresa-test-font"]);

for (const [folder, expected] of [["valid", true], ["invalid", false]]) {
  for (const file of await readdir(join(root, folder))) {
    test(`${folder}/${file} agrees with the shared corpus`, async () => {
      const document = await readFile(join(root, folder, file), "utf8");
      const result = validateDocumentV1(document, fonts, assetIds);
      assert.equal(result.valid, expected, JSON.stringify(result));
    });
  }
}
