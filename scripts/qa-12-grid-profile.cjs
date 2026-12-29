const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require(path.resolve('backend/src/Docresa.Worker/bin/Release/net10.0/.playwright/package'));
const run = process.argv[2] || 'sample';
fs.mkdirSync('.local/qa12', { recursive: true });
(async () => {
  const browser = await chromium.launch();
  try {
    const results = [];
    for (const [rows, columns] of [[2,1], [500,100]]) {
      const context = await browser.newContext({ viewport: { width: 1024, height: 768 } });
      await context.tracing.start({ screenshots: true, snapshots: true });
      const page = await context.newPage();
      const id = '10000000-0000-4000-a000-000000000012';
      const data = { schemaVersion: 1, columns: Array.from({ length: columns }, (_, i) => ({ id: `c${i}`, header: `c${i}` })), rows: Array.from({ length: rows }, () => Array(columns).fill('')) };
      await page.route(`**/api/v1/datasets/${id}`, route => route.fulfill({ json: { id, name: 'profile', version: 1, eTag: 'v1', data } }));
      await page.route('**/auth/csrf', route => route.fulfill({ json: { requestToken: 'test' } }));
      await page.route(`**/api/v1/datasets/${id}/revisions`, route => route.fulfill({ json: { eTag: 'v2' } }));
      await page.goto(`http://127.0.0.1:3100/workspace/datasets/${id}`);
      const cell = page.locator('[data-cell="0:0"]'); await cell.waitFor(); await cell.focus();
      await page.evaluate(() => { window.timings = []; document.addEventListener('keydown', () => { const t = performance.now(); requestAnimationFrame(() => requestAnimationFrame(() => window.timings.push(performance.now() - t))); }); });
      await page.keyboard.type('0123456789', { delay: 130 });
      await page.waitForFunction(() => window.timings.length === 10);
      assert.equal(await cell.inputValue(), '0123456789');
      const timings = await page.evaluate(() => window.timings);
      const sorted = [...timings].sort((a,b) => a-b);
      results.push({ rows, columns, mountedInputs: await page.locator('.dataset-grid-row input').count(), medianMs: (sorted[4]+sorted[5])/2, maxMs: sorted[9], timings });
      await context.tracing.stop({ path: `.local/qa12/${run}-${rows}.zip` }); await context.close();
    }
    fs.writeFileSync(`.local/qa12/${run}.json`, JSON.stringify(results, null, 2));
    console.log(JSON.stringify(results));
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
