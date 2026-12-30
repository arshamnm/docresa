const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));

(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
    const id = '10000000-0000-4000-a000-000000000043';
    const summary = { id, title: 'گواهی آزمایشی', currentRevisionId: id, updatedAt: '2026-12-30T10:00:00Z', eTag: 'v1', version: 1 };
    const design = { schemaVersion: 1, page: { width: 210, height: 297, unit: 'mm', background: { kind: 'color', color: '#ffffff' } }, variables: [], elements: [], guides: [] };
    await page.route('**/api/v1/documents?*', route => route.fulfill({ json: { items: [summary], nextCursor: null } }));
    await page.route(`**/api/v1/documents/${id}`, route => route.fulfill({ json: { ...summary, design } }));
    await page.goto('http://127.0.0.1:3000/workspace', { timeout: 90000 });
    await page.locator('.gallery-paper svg').waitFor({ timeout: 30000 });
    const centered = await page.locator('.gallery-paper svg').evaluate(svg => {
      const box = svg.viewBox.baseVal;
      const matrix = svg.getScreenCTM();
      const start = new DOMPoint(box.x, box.y).matrixTransform(matrix);
      const end = new DOMPoint(box.x + box.width, box.y + box.height).matrixTransform(matrix);
      const frame = svg.closest('.gallery-preview').getBoundingClientRect();
      return Math.abs(start.x - frame.left) < 2 && Math.abs(start.y - frame.top) < 2 &&
        Math.abs(end.x - frame.right) < 2 && Math.abs(end.y - frame.bottom) < 2;
    });
    assert.ok(centered, 'Rendered page fills the card preview without gutters or cropping');
    assert.equal(await page.locator('a.template-tile').getAttribute('href'), '/workspace/documents/new');
    assert.equal(await page.locator('.template-tile').getByText('A4').count(), 1);
    const ai = page.locator('.ai-template');
    assert.equal(await ai.getByText('ساخت با هوش مصنوعی').count(), 1);
    assert.equal(await ai.locator('a, button, [tabindex]').count(), 0);
    const blankBox = await page.locator('a.template-tile').boundingBox();
    const aiBox = await ai.boundingBox();
    assert.ok(Math.abs(blankBox.y - aiBox.y) < 2 && aiBox.x < blankBox.x);
    assert.equal(await page.locator('.template-section').getByRole('link', { name: 'وارد کردن طرح' }).count(), 1);
    assert.ok((await page.locator('.template-section').boundingBox()).y < (await page.locator('.recent-section').boundingBox()).y);
    const menuTrigger = page.getByRole('button', { name: `عملیات ${summary.title}` });
    await menuTrigger.click();
    const edit = page.getByRole('link', { name: 'ویرایش', exact: true });
    assert.equal(await edit.getAttribute('href'), `/workspace/documents/${id}/edit`);
    await page.getByRole('heading', { name: 'سندهای اخیر' }).click();
    assert.equal(await edit.count(), 0);
    await menuTrigger.click();
    await edit.focus();
    await page.keyboard.press('Escape');
    assert.equal(await edit.count(), 0);
    assert.equal(await menuTrigger.getAttribute('aria-expanded'), 'false');
    assert.ok(await menuTrigger.evaluate(el => el === document.activeElement));
    await page.keyboard.press('Enter');
    assert.ok(await page.getByRole('button', { name: 'تکثیر' }).isVisible());
    await page.getByRole('button', { name: 'حذف' }).click();
    assert.ok(await page.getByRole('dialog', { name: 'حذف سند؟' }).isVisible());
    await page.getByRole('button', { name: 'انصراف' }).click();
    await page.setViewportSize({ width: 390, height: 844 });
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 390);
    await menuTrigger.click();
    await edit.click();
    await page.waitForURL(`**/workspace/documents/${id}/edit`);
    console.log('PASS: template, import, rendered preview, gallery actions and mobile width');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
