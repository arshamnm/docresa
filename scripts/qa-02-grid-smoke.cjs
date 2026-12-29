const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));

(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage({ viewport: { width: 1024, height: 768 } });
    const id = '10000000-0000-4000-a000-000000000002';
    const data = { schemaVersion: 1, columns: Array.from({ length: 100 }, (_, i) => ({ id: `c${i}`, header: `c${i}` })), rows: Array.from({ length: 500 }, (_, r) => Array.from({ length: 100 }, (_, c) => `${r}:${c}`)) };
    const dataset = { id, name: 'جدول', version: 1, eTag: '"v1"', currentRevisionId: id, updatedAt: new Date().toISOString(), data };
    await page.route(`**/api/v1/datasets/${id}`, route => route.fulfill({ json: dataset }));
    await page.route('**/auth/csrf', route => route.fulfill({ json: { requestToken: 'test' } }));
    await page.route(`**/api/v1/datasets/${id}/revisions`, route => {
      dataset.data = route.request().postDataJSON().data;
      return route.fulfill({ json: { eTag: '"v2"' } });
    });
    await page.goto(`http://127.0.0.1:3000/workspace/datasets/${id}`);
    const cell = (r, c) => page.locator(`[data-cell="${r}:${c}"]`);
    async function aligned(c, r = 0) {
      await page.locator('.dataset-grid-scroll').evaluate((element, column) => { element.scrollLeft = -column * 160; }, c);
      const header = page.locator(`[data-column="${c}"]`);
      await cell(r, c).waitFor();
      await cell(r, c).scrollIntoViewIfNeeded();
      await header.scrollIntoViewIfNeeded();
      const a = await header.boundingBox(), b = await cell(r, c).boundingBox();
      assert.ok(a && b && Math.abs(a.x - b.x) < 1 && Math.abs(a.width - b.width) < 1, `column ${c}: ${JSON.stringify([a,b])}`);
    }
    for (const c of [0, 49, 99]) { await aligned(c); await cell(0, c).fill(`edited-${c}`); }
    await aligned(0); await cell(0, 0).focus();
    for (let c = 0; c < 15; c++) {
      await cell(0, c).evaluate(element => element.setSelectionRange(element.value.length, element.value.length));
      await page.keyboard.press('ArrowLeft');
      await page.waitForFunction(n => document.activeElement.dataset.cell === `0:${n}`, c + 1);
    }
    await aligned(99);
    await cell(0, 99).focus();
    for (let i = 0; i < 32; i++) await page.keyboard.press('ArrowDown');
    assert.equal(await page.evaluate(() => document.activeElement.dataset.cell), '32:99');
    await page.setViewportSize({ width: 390, height: 844 });
    await page.evaluate(() => { document.documentElement.style.zoom = '125%'; });
    for (const c of [0, 49, 99]) await aligned(c, 32);
    await cell(32, 99).focus();
    await cell(32, 99).evaluate(element => {
      const clipboardData = new DataTransfer(); clipboardData.setData('text/plain', '00125');
      element.dispatchEvent(new ClipboardEvent('paste', { clipboardData, bubbles: true }));
    });
    // A single cell uses native paste; verify a rectangle through the grid handler.
    await cell(32, 99).evaluate(element => {
      const clipboardData = new DataTransfer(); clipboardData.setData('text/plain', '00125\n00126');
      element.dispatchEvent(new ClipboardEvent('paste', { clipboardData, bubbles: true }));
    });
    assert.equal(await cell(32, 99).inputValue(), '00125');
    await page.keyboard.press('Control+z');
    assert.equal(await cell(32, 99).inputValue(), '32:99');
    const save = page.getByRole('button', { name: 'ذخیرهٔ تغییرها' });
    if (await save.isVisible()) await save.click();
    await page.waitForFunction(() => document.querySelector('.save-indicator')?.textContent.includes('ذخیره شده'));
    await page.reload();
    await cell(0, 0).waitFor();
    for (let c = 0; c < 100; c++) assert.equal(dataset.data.rows[0][c], [0,49,99].includes(c) ? `edited-${c}` : `0:${c}`);
    assert.equal(dataset.data.rows[32][99], '32:99');
    console.log('PASS: 100-column alignment, edits, keyboard navigation, phone, zoom and save');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
