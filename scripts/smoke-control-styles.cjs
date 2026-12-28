const assert = require("node:assert/strict");
const path = require("node:path");
const { chromium } = require(process.env.DOCRESA_PLAYWRIGHT_MODULE ||
  path.resolve(__dirname, "../backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package"));

(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    await page.goto((process.env.DOCRESA_UI_ORIGIN || "http://localhost:3000") + "/workspace/documents/new");
    const select = page.getByLabel("اندازهٔ صفحه");
    const style = await select.evaluate(element => {
      const css = getComputedStyle(element);
      return { appearance: css.appearance, image: css.backgroundImage, padding: css.paddingLeft, direction: css.direction };
    });
    assert.equal(style.appearance, "none");
    assert.match(style.image, /data:image\/svg\+xml/);
    assert.equal(style.direction, "rtl");
    assert.ok(parseFloat(style.padding) >= 34);
    await select.focus();
    await select.press("ArrowDown");
    assert.equal(await select.inputValue(), "a4-landscape");
    if (process.env.DOCRESA_TEST_CHECKBOX === "1") {
      await page.evaluate(() => {
        const form = document.createElement("form");
        form.className = "stack-form";
        form.innerHTML = '<label><input type="checkbox">تأیید</label>';
        document.body.append(form);
      });
      const checkbox = page.getByRole("checkbox", { name: "تأیید" });
      const box = await checkbox.evaluate(element => {
        const css = getComputedStyle(element);
        return { appearance: css.appearance, width: css.width, height: css.height };
      });
      assert.deepEqual(box, { appearance: "none", width: "18px", height: "18px" });
      await checkbox.focus();
      await checkbox.press("Space");
      assert.equal(await checkbox.isChecked(), true);
      assert.match(await checkbox.evaluate(element => getComputedStyle(element).backgroundImage), /data:image\/svg\+xml/);
      await checkbox.press("Space");
      assert.equal(await checkbox.isChecked(), false);
      await checkbox.locator("..").click();
      assert.equal(await checkbox.isChecked(), true);
      console.log("Checkbox size, checked state, label and keyboard passed");
    }
    if (process.env.DOCRESA_UI_SCREENSHOT) await page.screenshot({ path: process.env.DOCRESA_UI_SCREENSHOT });
    console.log("RTL dropdown styling and keyboard selection passed");
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
