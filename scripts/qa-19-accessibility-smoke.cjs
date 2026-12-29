const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage({ viewport: { width: 1280, height: 800 } });
    const id = '10000000-0000-4000-a000-000000000019';
    const design = { schemaVersion: 1, page: { width: 210, height: 297, unit: 'mm', background: { kind: 'color', color: '#ffffff' } }, variables: [], elements: [], guides: [] };
    await page.route(`**/api/v1/documents/${id}`, route => route.fulfill({ json: { id, title: 'گواهی Sara', currentRevisionId: id, eTag: 'v1', design } }));
    await page.goto(`http://127.0.0.1:3000/workspace/documents/${id}/edit`);
    const add = page.getByRole('button', { name: 'افزودن متغیر' }); await add.waitFor(); await add.focus(); await page.keyboard.press('Enter');
    const dialog = page.getByRole('dialog', { name: 'متغیر تازه' }); await dialog.waitFor();
    await dialog.getByLabel('نام متغیر').fill('Sara 00125 فارسی ۲۱۰.pdf');
    assert.equal(await dialog.getByLabel('نام متغیر').inputValue(), 'Sara 00125 فارسی ۲۱۰.pdf');
    await page.keyboard.press('Escape'); await dialog.waitFor({ state: 'detached' });
    assert.equal(await add.evaluate(element => document.activeElement === element), true);
    for (const theme of ['light','dark']) {
      await page.evaluate(theme => { document.documentElement.dataset.theme = theme; document.documentElement.style.zoom = '125%'; }, theme);
      await add.focus(); await page.keyboard.press('Enter'); await dialog.waitFor();
      await page.keyboard.press('Tab'); assert.ok(await dialog.evaluate(element => element.contains(document.activeElement)));
      await page.keyboard.press('Escape');
    }
    await page.setViewportSize({ width: 390, height: 844 });
    await page.getByText(/ویرایشگر به نمایشگر بزرگ‌تر از ۱۰۰۰ پیکسل نیاز دارد/).waitFor();
    console.log('PASS: named dialog, keyboard focus and Escape, mixed text, light/dark, zoom and narrow layout');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
