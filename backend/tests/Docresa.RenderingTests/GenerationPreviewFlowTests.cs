using System.Text.Json;
using Microsoft.Playwright;
using Xunit;

namespace Docresa.RenderingTests;

public sealed class GenerationPreviewFlowTests
{
    [RendererBrowserFact]
    public async Task Saved_mapping_validates_and_previews_selected_rows_with_the_shared_renderer()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true, ChromiumSandbox = true, Timeout = 30_000 });
        await using var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = 1280, Height = 900 }, Locale = "fa-IR", ServiceWorkers = ServiceWorkerPolicy.Block,
        });
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(10_000);
        page.SetDefaultNavigationTimeout(10_000);
        await page.GotoAsync("http://127.0.0.1:3000/", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        await page.GetByRole(AriaRole.Link, new() { Name = "شروع طراحی" }).ClickAsync();
        await page.WaitForURLAsync("**/login?returnTo=%2Fworkspace");
        await page.GetByRole(AriaRole.Link, new() { Name = "ساخت حساب" }).ClickAsync();
        await page.GetByLabel("نام نمایشی").FillAsync("کاربر تولید");
        await page.GetByLabel("ایمیل").FillAsync($"generation-preview-{Guid.NewGuid():N}@example.test");
        await page.Locator("input[name='password']").FillAsync("GenerationPassword123!");
        await page.GetByLabel("تکرار گذرواژه").FillAsync("GenerationPassword123!");
        await page.GetByRole(AriaRole.Button, new() { Name = "ساخت حساب" }).ClickAsync();
        await page.WaitForURLAsync("**/workspace");

        var revisionsJson = await page.EvaluateAsync<string>(
            """
            async () => {
          const csrf = await fetch('/auth/csrf', { credentials: 'include', cache: 'no-store' }).then(response => response.json());
          async function post(path, body, etag) {
            const headers = { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf.requestToken };
            if (etag) headers['If-Match'] = etag;
            const response = await fetch(path, { method: 'POST', credentials: 'include', headers, body: JSON.stringify(body) });
            if (!response.ok) throw new Error(`${path} returned ${response.status}: ${await response.text()}`);
            return response.json();
          }
          const document = await post('/api/v1/documents', { title: 'کارت پیش‌نمایش', widthMm: 120, heightMm: 80, backgroundColor: '#ffffff' });
          const variableId = crypto.randomUUID();
          const design = {
            schemaVersion: 1,
            page: { width: 120, height: 80, unit: 'mm', background: { kind: 'color', color: '#ffffff' } },
            elements: [{ kind: 'text', id: crypto.randomUUID(), name: 'نام', visible: true, locked: false, opacity: 1,
              width: 300, height: 56, transform: [1, 0, 0, 1, 20, 20], segments: [{ kind: 'variable', variableId }],
              fontId: 'vazirmatn', fontSize: 24, fontWeight: 400, color: '#102f38', alignment: 'start', direction: 'rtl', lineHeight: 1.3, wrap: 'word', overflow: 'error' }],
            variables: [{ id: variableId, key: 'name', label: 'نام', required: true, defaultValue: null }], guides: []
          };
          const savedDocument = await post(`/api/v1/documents/${document.id}/revisions`, { clientSaveId: crypto.randomUUID(), design }, document.eTag);
          const dataset = await post('/api/v1/datasets', { name: 'نام‌های پیش‌نمایش' });
          const columnId = crypto.randomUUID();
          const savedDataset = await post(`/api/v1/datasets/${dataset.id}/revisions`, {
            clientSaveId: crypto.randomUUID(), data: { schemaVersion: 1, columns: [{ id: columnId, header: 'name' }], rows: [['آناهیتا'], ['مریم']] }
          }, dataset.eTag);
          return JSON.stringify({ documentId: document.id, datasetId: dataset.id, variableId, columnId,
            documentRevisionId: savedDocument.revisionId, datasetRevisionId: savedDataset.revisionId });
            }
          """);
        using var revisions = JsonDocument.Parse(revisionsJson);
        var root = revisions.RootElement;
        await page.GotoAsync("http://127.0.0.1:3000/workspace/generation", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        await page.GetByLabel("سند").SelectOptionAsync(root.GetProperty("documentId").GetString()!);
        await page.GetByLabel("مجموعه‌داده").SelectOptionAsync(root.GetProperty("datasetId").GetString()!);
        await page.GetByLabel("تأیید اتصال").CheckAsync();
        var validationTask = page.WaitForResponseAsync(response => response.Request.Method == "POST" && response.Url.EndsWith("/api/v1/generation/validate", StringComparison.Ordinal));
        await page.GetByRole(AriaRole.Button, new() { Name = "اعتبارسنجی تنظیمات" }).ClickAsync();
        var validationResponse = await validationTask;
        Assert.True(validationResponse.Ok, await validationResponse.TextAsync());
        var validationBody = JsonDocument.Parse(await validationResponse.TextAsync());
        Assert.True(validationBody.RootElement.GetProperty("canGenerate").GetBoolean());
        using var sentRequest = JsonDocument.Parse(validationResponse.Request.PostData!);
        Assert.Equal(root.GetProperty("documentRevisionId").GetString(), sentRequest.RootElement.GetProperty("documentRevisionId").GetString());
        Assert.Equal(root.GetProperty("datasetRevisionId").GetString(), sentRequest.RootElement.GetProperty("datasetRevisionId").GetString());
        await page.WaitForFunctionAsync("() => document.querySelector('.generation-preview svg foreignObject div')?.textContent === 'آناهیتا'");
        await page.GetByRole(AriaRole.Button, new() { Name = "بعدی" }).ClickAsync();
        await page.WaitForFunctionAsync("() => document.querySelector('.generation-preview svg foreignObject div')?.textContent === 'مریم'");
        Assert.Contains("ردیف اصلی 2", await page.Locator(".generation-preview-controls").InnerTextAsync());
    }
}
