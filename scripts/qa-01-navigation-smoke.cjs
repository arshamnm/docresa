const assert = require("node:assert/strict");
const path = require("node:path");
const { chromium } = require(path.resolve("backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package"));

(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
    const id = "10000000-0000-4000-a000-000000000001";
    const dataset = { id, name: "جدول", version: 1, eTag: '"v1"', currentRevisionId: id, updatedAt: new Date().toISOString(),
      data: { schemaVersion: 1, columns: [{ id: "a", header: "نام" }], rows: [["علی"]] } };
    let fail = false, delay = 0, saved = [], logout = 0;
    await page.route("**/auth/csrf", route => route.fulfill({ json: { requestToken: "test" } }));
    await page.route("**/auth/logout", route => { logout++; return route.fulfill({ status: 204 }); });
    await page.route("**/api/v1/datasets?**", route => route.fulfill({ json: { items: [dataset], nextCursor: null } }));
    await page.route(`**/api/v1/datasets/${id}`, route => route.fulfill({ json: dataset }));
    await page.route(`**/api/v1/datasets/${id}/revisions`, async route => {
      const data = route.request().postDataJSON().data;
      if (delay) await new Promise(resolve => setTimeout(resolve, delay));
      if (fail) return route.fulfill({ status: 500 });
      saved.push(data); dataset.data = data;
      return route.fulfill({ json: { eTag: '"v2"', revisionId: id } });
    });
    await page.goto("http://127.0.0.1:3000/workspace");
    await page.goto(`http://127.0.0.1:3000/workspace/datasets/${id}`);
    const cell = page.locator('[data-cell="0:0"]');
    await cell.fill("علی QA");
    delay = 700;
    await page.getByRole("link", { name: "تنظیم تولید" }).click();
    await page.waitForURL("**/workspace/generation");
    assert.equal(saved.at(-1).rows[0][0], "علی QA");
    await page.goto("http://127.0.0.1:3000/workspace/datasets");
    await page.getByRole("link", { name: dataset.name, exact: true }).click({ timeout: 8000 }).catch(async error => { console.error((await page.locator("body").innerText()).slice(0, 1200)); throw error; });
    await cell.fill("بازگشت");
    await page.evaluate(() => history.back());
    await page.waitForURL("**/workspace/datasets");
    await page.getByRole("link", { name: dataset.name, exact: true }).waitFor();
    assert.equal(saved.at(-1).rows[0][0], "بازگشت");
    await page.goto(`http://127.0.0.1:3000/workspace/datasets/${id}`);
    assert.equal(await cell.inputValue(), "بازگشت");
    fail = true; delay = 0;
    await cell.fill("نام حفظ‌شده");
    await page.getByRole("button", { name: "خروج", exact: true }).click();
    const dialog = page.getByRole("dialog", { name: "تغییرها ذخیره نشدند" });
    await dialog.waitFor();
    await dialog.getByRole("button", { name: "ماندن در صفحه" }).click();
    assert.equal(await cell.inputValue(), "نام حفظ‌شده");
    assert.equal(logout, 0);
    const unload = page.waitForEvent("dialog");
    const reload = page.reload().catch(() => {});
    const warning = await unload;
    assert.equal(warning.type(), "beforeunload");
    await warning.dismiss();
    await reload;
    assert.equal(await cell.inputValue(), "نام حفظ‌شده");
    fail = false;
    await page.getByRole("button", { name: "خروج", exact: true }).click();
    await page.waitForURL("**/login");
    assert.equal(saved.at(-1).rows[0][0], "نام حفظ‌شده");
    assert.equal(logout, 1);
    console.log("PASS: immediate navigation, Back, reload warning, delayed/failed save, stay and sign-out");
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
