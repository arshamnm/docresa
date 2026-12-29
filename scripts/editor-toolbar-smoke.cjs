const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
    const id = '10000000-0000-4000-a000-000000000041';
    const design = { schemaVersion: 1, page: { width: 210, height: 297, unit: 'mm', background: { kind: 'color', color: '#ffffff' } }, variables: [], elements: [], guides: [] };
    await page.route(`**/api/v1/documents/${id}`, route => route.fulfill({ json: { id, title: 'گواهی', currentRevisionId: id, eTag: 'v1', design } }));
    await page.goto(`http://127.0.0.1:3000/workspace/documents/${id}/edit`, { waitUntil: 'domcontentloaded', timeout: 90000 });
    const preview = page.getByRole('button', { name: 'پیش نمایش' });
    const save = page.getByRole('button', { name: 'ذخیرهٔ تغییرها' });
    const generate = page.getByRole('button', { name: 'تنظیم تولید' });
    await preview.waitFor(); assert.equal(await preview.locator('svg').count(), 1); assert.equal(await save.locator('svg').count(), 1);
    const style = await generate.evaluate(el => ({ width: el.getBoundingClientRect().width, color: getComputedStyle(el).backgroundColor }));
    assert.ok(style.width >= 132); assert.equal(style.color, 'rgb(35, 121, 111)');
    await preview.click(); await page.getByRole('dialog', { name: 'پیش نمایش' }).waitFor();
    console.log('PASS: icon actions, preview dialog and primary generation width/color');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
