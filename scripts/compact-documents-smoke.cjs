const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));

(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
    const items = Array.from({ length: 7 }, (_, i) => ({
      id: `10000000-0000-4000-a000-${String(i + 1).padStart(12, '0')}`,
      title: `سند ${i + 1}`, updatedAt: '2026-12-30T10:00:00Z'
    }));
    let query = '';
    await page.route('**/api/v1/documents?*', route => {
      query = new URL(route.request().url()).searchParams.get('search') || '';
      return route.fulfill({ json: { items, nextCursor: null } });
    });
    await page.route('**/api/v1/documents/*', route => route.fulfill({ status: 404 }));
    await page.goto('http://127.0.0.1:3000/workspace', { timeout: 90000 });
    await page.locator('.gallery-card').last().waitFor();
    const cardTops = await page.locator('.gallery-card').evaluateAll(cards => cards.map(card => Math.round(card.getBoundingClientRect().top)));
    assert.equal(new Set(cardTops).size, 1, 'Seven cards fit on one row');
    const title = await page.locator('#recent-title').boundingBox();
    const search = await page.locator('.recent-heading .search-row').boundingBox();
    assert.ok(search.x + search.width <= title.x + 1 && Math.abs(search.y - title.y) < 20);
    const pane = await page.locator('.workspace-main').evaluate(el => ({ height: el.clientHeight, content: el.scrollHeight }));
    const sizes = await page.evaluate(() => Object.fromEntries(['.template-section', '.recent-section', '.document-gallery', '.gallery-card', '.gallery-preview'].map(s => { const r = document.querySelector(s).getBoundingClientRect(); return [s, [r.width, r.height]]; })));
    assert.ok(pane.content <= pane.height + 1, JSON.stringify({ pane, sizes }));
    await page.getByLabel('جست‌وجوی عنوان سند').fill('آزمون');
    await page.getByRole('button', { name: 'جست‌وجو' }).click();
    await page.waitForFunction(() => !document.querySelector('.workspace-main [role="status"]'));
    assert.equal(query, 'آزمون');
    await page.setViewportSize({ width: 390, height: 844 });
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 390);
    console.log('PASS: compact desktop row, left-aligned search, search submission and mobile width');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
