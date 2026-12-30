const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));

(async () => {
  const browser = await chromium.launch();
  try {
    const context = await browser.newContext({ viewport: { width: 1920, height: 900 } });
    const page = await context.newPage();
    await page.route('**/api/v1/documents*', route => route.fulfill({ json: { items: [], nextCursor: null } }));
    await page.goto('http://127.0.0.1:3000/workspace', { timeout: 90000 });
    const rail = page.locator('.side-nav');
    const main = page.locator('.workspace-main');
    const toggle = page.locator('.rail-toggle');
    await toggle.waitFor();
    await page.waitForFunction(() => document.querySelector('.workspace-layout')?.dataset.rail === 'expanded');
    assert.equal((await page.locator('.app-frame').boundingBox()).width, 1920);
    assert.equal(Math.round((await rail.boundingBox()).width), 205);
    assert.ok((await rail.boundingBox()).x > (await main.boundingBox()).x);
    await toggle.click();
    assert.equal(await toggle.getAttribute('aria-expanded'), 'false');
    assert.equal(Math.round((await rail.boundingBox()).width), 64);
    assert.equal(await rail.getByRole('link', { name: 'مجموعه‌داده‌ها' }).count(), 1);
    assert.equal(await rail.locator('.rail-label:visible').count(), 0);
    await rail.getByRole('link', { name: 'مجموعه‌داده‌ها' }).click();
    await page.waitForURL('**/workspace/datasets');
    await page.waitForFunction(() => document.querySelector('.workspace-layout')?.dataset.rail === 'collapsed');
    await page.reload();
    await page.waitForFunction(() => document.querySelector('.workspace-layout')?.dataset.rail === 'collapsed');
    await toggle.click();
    assert.equal(await toggle.getAttribute('aria-expanded'), 'true');
    await context.close();

    const mobile = await browser.newContext({ viewport: { width: 390, height: 844 } });
    const phone = await mobile.newPage();
    await phone.route('**/api/v1/documents*', route => route.fulfill({ json: { items: [], nextCursor: null } }));
    await phone.goto('http://127.0.0.1:3000/workspace', { timeout: 90000 });
    await phone.waitForFunction(() => document.querySelector('.workspace-layout')?.dataset.rail === 'collapsed');
    await phone.locator('.rail-toggle').click();
    assert.equal(await phone.locator('.rail-toggle').getAttribute('aria-expanded'), 'true');
    assert.equal(await phone.locator('.side-nav .rail-label:visible').count(), 6);
    assert.equal(await phone.evaluate(() => document.documentElement.scrollWidth), 390);
    await phone.locator('.rail-toggle').click();
    assert.equal(await phone.locator('.rail-toggle').getAttribute('aria-expanded'), 'false');
    await phone.locator('.rail-toggle').click();
    await phone.getByRole('link', { name: 'مجموعه‌داده‌ها' }).click();
    await phone.waitForURL('**/workspace/datasets');
    await phone.waitForFunction(() => document.querySelector('.workspace-layout')?.dataset.rail === 'collapsed');
    await mobile.close();
    console.log('PASS: full width, RTL rail, collapse, navigation, persistence and mobile expansion');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
