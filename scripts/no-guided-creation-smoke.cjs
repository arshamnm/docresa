const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));

(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    await page.route('**/api/v1/documents?*', route => route.fulfill({ json: { items: [], nextCursor: null } }));
    await page.goto('http://127.0.0.1:3000/workspace', { timeout: 90000 });
    await page.getByText('هنوز سندی ندارید.', { exact: false }).waitFor();
    assert.equal(await page.getByText('ساخت اولین گواهی', { exact: true }).count(), 0);
    assert.equal(await page.locator('a[href*="first-certificate"]').count(), 0);
    assert.ok(await page.locator('.template-tile').isVisible());
    assert.ok(await page.locator('.template-section a[href="/workspace/imports/new"]').isVisible());
    const response = await page.goto('http://127.0.0.1:3000/workspace/first-certificate');
    assert.equal(response.status(), 404);
    console.log('PASS: guided section and route removed, blank template and import remain');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
