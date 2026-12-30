const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));

(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage({ viewport: { width: 1440, height: 800 } });
    const items = Array.from({ length: 20 }, (_, i) => ({
      id: `10000000-0000-4000-a000-${String(i + 1).padStart(12, '0')}`,
      title: `سند ${i + 1}`, updatedAt: '2026-12-30T10:00:00Z'
    }));
    await page.route('**/api/v1/documents?*', route => route.fulfill({ json: { items, nextCursor: null } }));
    await page.route('**/api/v1/documents/*', route => route.fulfill({ status: 404 }));
    await page.goto('http://127.0.0.1:3000/workspace', { timeout: 90000 });
    await page.locator('.gallery-card').last().waitFor();
    const positions = () => page.evaluate(() => Object.fromEntries(
      ['.app-top', '.side-nav', '.site-notices'].map(selector => {
        const r = document.querySelector(selector).getBoundingClientRect();
        return [selector, [r.x, r.y, r.width, r.height]];
      })
    ));
    const before = await positions();
    const scroll = await page.locator('.workspace-main').evaluate(el => {
      el.scrollTop = 700;
      return { top: el.scrollTop, height: el.clientHeight, content: el.scrollHeight };
    });
    assert.ok(scroll.top > 0 && scroll.content > scroll.height);
    assert.deepEqual(await positions(), before);
    assert.equal(await page.evaluate(() => window.scrollY), 0);
    await page.setViewportSize({ width: 390, height: 600 });
    const mobileBefore = await positions();
    await page.locator('.workspace-main').evaluate(el => { el.scrollTop = el.scrollHeight; });
    assert.deepEqual(await positions(), mobileBefore);
    assert.equal(await page.evaluate(() => window.scrollY), 0);
    console.log('PASS: content pane scrolls while header, navigation and footer stay in place');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
