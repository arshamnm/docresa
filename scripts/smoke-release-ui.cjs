// Run after building Docresa.Worker (which includes the Playwright driver).
// Start the local app first. Set PLAYWRIGHT_BROWSERS_PATH if using a local browser cache.
const assert = require("node:assert/strict");
const path = require("node:path");
const fs = require("node:fs/promises");
const { randomUUID } = require("node:crypto");
const { chromium } = require(process.env.DOCRESA_PLAYWRIGHT_MODULE ||
  path.resolve(__dirname, "../backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package"));

(async () => {
  const browser = await chromium.launch({ headless: process.env.DOCRESA_HEADED !== "1" });
  const page = await browser.newPage({ viewport: { width: 390, height: 844 }, acceptDownloads: true });
  const origin = process.env.DOCRESA_UI_ORIGIN || "http://localhost:3000";
  const password = "Review-" + randomUUID() + "!";
  let signedIn = false;
  try {
    await page.goto(origin + "/signup");
    await page.locator("[name=email]").fill("ui-" + randomUUID() + "@example.test");
    await page.locator("[name=password]").fill(password);
    await page.locator("[name=confirmPassword]").fill(password);
    await page.locator("form button").click();
    await page.waitForURL("**/workspace");
    signedIn = true;
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth));
    await page.goto(origin + "/workspace/documents/new");
    await page.locator("[name=title]").fill("سند آزمایشی");
    await page.locator("form button").click();
    await page.waitForURL("**/edit");
    const documentId = new URL(page.url()).pathname.split("/")[3];
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.getByRole("button", { name: "متن", exact: true }).click();
    await page.locator('[data-element-id][class*="selectedElement"]').first().waitFor();
    if (process.env.DOCRESA_UI_SCREENSHOT) await page.screenshot({ path: process.env.DOCRESA_UI_SCREENSHOT });
    await page.getByRole("button", { name: /افزودن متغیر/ }).click();
    await page.getByRole("dialog").getByRole("button", { name: "ذخیره" }).click();
    await page.getByRole("button", { name: "تنظیم تولید" }).click();
    await page.waitForURL("**/workspace/generation?documentId=*");
    await page.waitForFunction(id => document.querySelector("select")?.value === id, documentId);
    assert.equal(await page.locator("select").first().inputValue(), documentId);
    await page.goto(origin + "/workspace/datasets/new");
    await page.getByLabel("سند قالب").selectOption(documentId);
    const download = page.waitForEvent("download");
    await page.getByRole("link", { name: /دریافت CSV/ }).click();
    assert.match((await download).suggestedFilename(), /\.csv$/i);
    console.log("CSV template downloaded");
    const xlsxDownload = page.waitForEvent("download");
    await page.getByRole("link", { name: /دریافت XLSX/ }).click();
    const xlsx = await xlsxDownload;
    console.log("XLSX template downloaded");
    const xlsxBytes = await fs.readFile(await xlsx.path());
    await page.locator('input[type="file"]').setInputFiles({ name: "template.xlsx", buffer: xlsxBytes, mimeType: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" });
    await page.getByRole("button", { name: "بارگذاری و بررسی" }).click();
    await page.getByRole("button", { name: "نمایش پیش‌نمایش" }).click();
    await page.getByText("پیش‌نمایش و اصلاح").waitFor();
    await page.getByRole("button", { name: "لغو" }).click();
    await page.locator('input[type="file"]').waitFor();
    await page.locator('input[type="file"]').setInputFiles({
      name: "sample.csv", mimeType: "text/csv", buffer: Buffer.from("name,code\nمریم,00123\nSara,00042\n"),
    });
    await page.getByRole("button", { name: "بارگذاری و بررسی" }).click();
    await page.getByRole("button", { name: "نمایش پیش‌نمایش" }).click();
    await page.getByLabel("ردیف 1 ستون 1").fill("مریم آزمایشی");
    await page.getByRole("button", { name: "ذخیرهٔ مجموعه‌داده" }).click();
    await page.waitForURL(/\/workspace\/datasets\/[0-9a-f-]+$/);
    const datasetId = new URL(page.url()).pathname.split("/").at(-1);
    assert.equal(await page.locator('[data-cell="0:0"]').inputValue(), "مریم آزمایشی");
    assert.equal(await page.locator('[data-cell="0:1"]').inputValue(), "00123");
    await page.goto(origin + "/workspace/generation?documentId=" + documentId);
    await page.locator(".generation-selects select").nth(1).selectOption(datasetId);
    await page.getByRole("button", { name: "اعتبارسنجی تنظیمات" }).click();
    const submit = page.getByRole("button", { name: "تأیید و شروع تولید" });
    await submit.waitFor();
    const warning = page.getByLabel("هشدارها را بررسی کردم");
    if (await warning.count()) await warning.check();
    const keys = [];
    let firstStatus;
    await page.route("**/api/v1/batches", async route => {
      if (route.request().method() !== "POST") return route.continue();
      keys.push(route.request().headers()["idempotency-key"]);
      if (keys.length === 1) {
        const response = await route.fetch();
        firstStatus = response.status();
        return route.abort("failed");
      }
      return route.continue();
    });
    await submit.click();
    const retry = page.getByRole("button", { name: "بررسی دوبارهٔ همان درخواست" });
    await retry.waitFor();
    assert.ok(firstStatus === 202 || firstStatus === 200);
    await retry.click();
    await page.waitForURL("**/workspace/batches?batchId=*");
    assert.equal(keys.length, 2);
    assert.ok(keys[0] && keys[0] === keys[1]);
    await page.getByRole("heading", { name: "تکمیل شد", exact: true }).waitFor({ timeout: 180000 });
    console.log("Batch completed");
    page.on("response", response => { if (response.url().includes("/artifact")) console.log("ZIP response", response.status(), response.headers()["content-type"]); });
    const zip = page.waitForEvent("download");
    await page.getByRole("button", { name: "دریافت ZIP" }).click();
    const downloadResult = await zip.catch(async error => {
      console.error("ZIP UI:", (await page.locator("body").innerText()).slice(-1800));
      throw error;
    });
    const bytes = await fs.readFile(await downloadResult.path());
    assert.equal(bytes.subarray(0, 2).toString(), "PK");
    console.log("PASS: mobile, editor selection, save-before-generation, CSV/XLSX import/templates, idempotent batch retry and ZIP download");
  } finally {
    if (signedIn) {
      try {
        await page.goto(origin + "/workspace/account");
        await page.locator("[name=deletePassword]").fill(password);
        page.once("dialog", dialog => dialog.accept());
        await page.locator("button.danger").click();
        await page.waitForURL("**/login");
      } catch (error) { console.error("Synthetic account deletion failed:", error.message); process.exitCode = 1; }
    }
    await browser.close();
  }
})().catch(error => { console.error(error.message); process.exitCode = 1; });
