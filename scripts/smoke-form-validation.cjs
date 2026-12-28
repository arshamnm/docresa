// Start the web app first. The Worker build supplies the pinned Playwright driver.
const assert = require("node:assert/strict");
const path = require("node:path");
const { chromium } = require(process.env.DOCRESA_PLAYWRIGHT_MODULE ||
  path.resolve(__dirname, "../backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package"));

(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    await page.goto((process.env.DOCRESA_UI_ORIGIN || "http://localhost:3000") + "/signup");
    const submit = page.getByRole("button", { name: "ساخت حساب", exact: true });
    await submit.waitFor();
    assert.equal(await page.locator(".public-top a[href='/login']").count(), 0);
    await submit.click();
    const email = page.locator("[name=email]");
    assert.equal(await email.getAttribute("aria-invalid"), "true");
    await page.getByText("این فیلد را تکمیل کنید.").first().waitFor();
    await email.fill("invalid");
    await submit.click();
    await page.getByText("نشانی ایمیل معتبر وارد کنید.").waitFor();
    await email.fill("test@example.test");
    await page.locator("[name=password]").fill("ExamplePass123!");
    await page.locator("[name=confirmPassword]").fill("DifferentPass123!");
    await submit.click();
    await page.getByText("تکرار گذرواژه یکسان نیست.").waitFor();
    await page.locator("[name=password]").fill("DifferentPass123!");
    assert.equal(await page.locator(".field-error").count(), 0);
    assert.equal(await email.getAttribute("aria-invalid"), null);
    console.log("Farsi inline validation and password confirmation passed");
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
