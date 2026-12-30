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
    assert.equal(await page.locator('.gallery-empty').textContent(), 'هنوز سندی ندارید.');
    const centered = await page.locator('.gallery-empty').evaluate(el => {
      const section = el.closest('.recent-section').getBoundingClientRect();
      const heading = el.previousElementSibling.getBoundingClientRect();
      const range = document.createRange();
      range.selectNodeContents(el);
      const text = range.getBoundingClientRect();
      return Math.abs((text.left + text.right) / 2 - (section.left + section.right) / 2) < 3 &&
        Math.abs((text.top + text.bottom) / 2 - (heading.bottom + section.bottom) / 2) < 20;
    });
    assert.ok(centered, 'Empty message is centered in the available recent-documents area');
    assert.equal(await page.getByText('ساخت اولین گواهی', { exact: true }).count(), 0);
    assert.equal(await page.locator('a[href*="first-certificate"]').count(), 0);
    assert.ok(await page.locator('a.template-tile').isVisible());
    assert.ok(await page.locator('.template-section a[href="/workspace/imports/new"]').isVisible());
    const response = await page.goto('http://127.0.0.1:3000/workspace/first-certificate');
    assert.equal(response.status(), 404);
    console.log('PASS: guided section and route removed, blank template and import remain');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
