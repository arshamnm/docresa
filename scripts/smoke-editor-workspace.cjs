const assert = require("node:assert/strict");
const path = require("node:path");
const { chromium } = require(process.env.DOCRESA_PLAYWRIGHT_MODULE ||
  path.resolve(__dirname, "../backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package"));
const fixture = require("../packages/document-schema/fixtures/valid/fa-mixed.json");

(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage({ viewport: { width: 1600, height: 950 } });
    const design = structuredClone(fixture);
    design.elements = []; design.variables = []; design.guides = [];
    await page.route("**/api/v1/documents/test-editor", route => route.fulfill({
      json: { title: "Editor review", eTag: '"1"', currentRevisionId: "revision", design },
    }));
    await page.goto((process.env.DOCRESA_UI_ORIGIN || "http://localhost:3000") + "/workspace/documents/test-editor/edit");
    await page.getByRole("button", { name: "مستطیل", exact: true }).click();
    const handle = page.locator('[data-handle="se"]');
    await handle.waitFor();
    const start = await handle.boundingBox();
    assert.ok(start);
    await page.mouse.move(start.x + start.width / 2, start.y + start.height / 2);
    await page.mouse.down();
    await page.mouse.move(start.x + 55, start.y + 40, { steps: 8 });
    await page.mouse.up();
    const rect = page.locator("[data-element-id] rect").first();
    assert.ok(Number(await rect.getAttribute("width")) > 120);
    const ruler = await page.locator('[aria-label="خط‌کش افقی"]').boundingBox();
    const paper = await page.getByRole("region", { name: "بوم طراحی" }).locator("svg").first().boundingBox();
    assert.ok(ruler && paper);
    await page.mouse.move(paper.x + paper.width / 2, ruler.y + 10);
    await page.mouse.down();
    await page.mouse.move(paper.x + paper.width / 2, paper.y + paper.height / 2, { steps: 8 });
    await page.mouse.up();
    const guide = page.locator('[title="جابجایی راهنما"]');
    assert.equal(await guide.count(), 1);
    const line = await guide.boundingBox();
    assert.ok(line);
    await page.mouse.move(line.x + line.width / 2, line.y + line.height / 2);
    await page.mouse.down();
    await page.mouse.move(paper.x + paper.width / 2, paper.y - 10, { steps: 8 });
    await page.mouse.up();
    assert.equal(await guide.count(), 0);
    const verticalRuler = await page.locator('[aria-label="خط‌کش عمودی"]').boundingBox();
    assert.ok(verticalRuler);
    await page.mouse.move(verticalRuler.x + 10, paper.y + paper.height / 2);
    await page.mouse.down();
    await page.mouse.move(paper.x + paper.width / 3, paper.y + paper.height / 2, { steps: 8 });
    await page.mouse.up();
    const vertical = await guide.boundingBox();
    assert.ok(vertical);
    await page.mouse.move(vertical.x + vertical.width / 2, vertical.y + vertical.height / 2);
    await page.mouse.down();
    await page.mouse.move(vertical.x + 30, vertical.y + vertical.height / 2, { steps: 8 });
    await page.mouse.up();
    assert.ok((await guide.boundingBox()).x > vertical.x + 20);
    await page.getByRole("button", { name: "افزودن راهنمای افقی" }).last().click();
    assert.equal(await guide.count(), 2);
    await page.getByRole("button", { name: "افزودن متغیر" }).click();
    const dialog = page.getByRole("dialog");
    await dialog.waitFor();
    await dialog.getByLabel("برچسب نمایشی").fill("نام مهمان");
    await dialog.getByRole("button", { name: "ذخیره" }).click();
    assert.match(await page.getByRole("img", { name: /کلید پایدار/ }).getAttribute("title"), /کلید پایدار/);
    await page.getByRole("button", { name: "ویرایش نام مهمان" }).click();
    await dialog.waitFor();
    await dialog.getByRole("button", { name: "انصراف" }).click();
    assert.equal(await page.locator('input[type="color"]').count() > 0, true);
    assert.equal(await page.evaluate(() => document.documentElement.scrollHeight <= innerHeight), true);
    await page.setViewportSize({ width: 1280, height: 720 });
    const panel = page.getByRole("complementary", { name: "ویژگی‌های انتخاب‌شده" });
    assert.equal(await panel.evaluate(element => { element.scrollTop = 100; return element.scrollTop > 0; }), true);
    assert.equal(await page.evaluate(() => document.documentElement.scrollHeight <= innerHeight), true);
    if (process.env.DOCRESA_UI_SCREENSHOT) await page.screenshot({ path: process.env.DOCRESA_UI_SCREENSHOT });
    console.log("Editor resize, ruler guide drag/removal, variable dialog, color picker and viewport passed");
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
