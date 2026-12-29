const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    let body;
    await page.route('**/auth/csrf', route => route.fulfill({ json: { requestToken: 'test' } }));
    await page.route('**/api/v1/documents', route => { body = route.request().postDataJSON(); return route.fulfill({ json: { id: '10000000-0000-4000-a000-000000000006' } }); });
    await page.goto('http://127.0.0.1:3000/workspace/documents/new');
    const width = page.getByLabel('عرض', { exact: true }), height = page.getByLabel('ارتفاع', { exact: true });
    const unit = page.locator('.dimension-grid select');
    await unit.selectOption('cm'); assert.equal(await width.inputValue(), '21'); assert.equal(await height.inputValue(), '29.7');
    await unit.selectOption('in'); await unit.selectOption('mm'); assert.equal(await width.inputValue(), '210'); assert.equal(await height.inputValue(), '297');
    await width.fill('۲۱۰'); await height.fill('۲۹۷');
    await unit.selectOption('cm'); await width.fill('۰٫۹');
    await page.locator('#width-limit').waitFor();
    await unit.selectOption('mm'); await width.fill('10'); await height.fill('۲۰۰۰');
    await page.getByLabel('عنوان سند').fill('QA');
    await page.getByRole('button', { name: 'ساخت و ورود به ویرایشگر' }).click();
    await page.waitForFunction(() => true);
    assert.equal(body.widthMm, 10); assert.equal(body.heightMm, 2000);
    console.log('PASS: unit conversion, Persian decimals and boundary dimensions');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
