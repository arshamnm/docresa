using Microsoft.Playwright;
using Xunit;

namespace Docresa.RenderingTests;

public sealed class WorkspaceFlowTests
{
    [RendererBrowserFact]
    public async Task New_user_can_sign_up_create_open_rename_and_delete_a_document()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true,
            ChromiumSandbox = true,
            Timeout = 30_000,
        });
        await using var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = 1280, Height = 800 },
            Locale = "fa-IR",
            ServiceWorkers = ServiceWorkerPolicy.Block,
        });
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(10_000);
        page.SetDefaultNavigationTimeout(10_000);
        Console.WriteLine("[WorkspaceFlow] landing");
        await page.GotoAsync("http://127.0.0.1:3000/", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        Console.WriteLine("[WorkspaceFlow] login and signup form");
        await page.GetByRole(AriaRole.Link, new() { Name = "شروع طراحی" }).ClickAsync();
        await page.WaitForURLAsync("**/login?returnTo=%2Fworkspace");
        await page.GetByRole(AriaRole.Link, new() { Name = "ساخت حساب" }).ClickAsync();
        await page.GetByLabel("نام نمایشی").FillAsync("کاربر آزمایشی");
        var email = $"workspace-{Guid.NewGuid():N}@example.test";
        await page.GetByLabel("ایمیل").FillAsync(email);
        await page.Locator("input[name='password']").FillAsync("WorkspacePassword123!");
        await page.GetByLabel("تکرار گذرواژه").FillAsync("WorkspacePassword123!");
        var registrationResponseTask = page.WaitForResponseAsync(response => response.Url.EndsWith("/auth/register", StringComparison.Ordinal));
        await page.GetByRole(AriaRole.Button, new() { Name = "ساخت حساب" }).ClickAsync();
        var registrationResponse = await registrationResponseTask;
        Console.WriteLine("[WorkspaceFlow] registration response received");
        var registrationBody = await registrationResponse.TextAsync();
        Assert.True(registrationResponse.Ok, $"Registration returned {(int)registrationResponse.Status}: {registrationBody}");
        await page.WaitForURLAsync("**/workspace", new PageWaitForURLOptions { Timeout = 10_000 });
        await page.GetByRole(AriaRole.Heading, new() { Name = "سندهای من" }).WaitForAsync();
        Console.WriteLine("[WorkspaceFlow] workspace loaded");
        await page.GetByRole(AriaRole.Link, new() { Name = "سند جدید" }).ClickAsync();

        const string title = "سند آزمون فضای کار";
        var persistedTitle = title;
        await page.Locator("input[name='title']").FillAsync(title);
        await page.GetByLabel("اندازهٔ صفحه").SelectOptionAsync("a5-landscape");
        await page.GetByLabel("عرض").FillAsync("210");
        await page.GetByLabel("ارتفاع").FillAsync("148");
        await page.GetByLabel("پس‌زمینهٔ صفحه").FillAsync("#123456");
        var formState = await page.Locator("form").EvaluateAsync<string>("form => JSON.stringify({ valid: form.checkValidity(), fields: [...form.querySelectorAll('input,select')].map(field => ({ name: field.name, type: field.type, value: field.value, valid: field.checkValidity() })) })");
        Assert.Contains("\"value\":\"سند آزمون فضای کار\",\"valid\":true", formState);
        var clientErrors = new List<string>();
        page.PageError += (_, message) => clientErrors.Add(message);
        await page.EvaluateAsync("() => { window.__docresaSubmitSeen = false; document.addEventListener('submit', () => { window.__docresaSubmitSeen = true; }, true); }");
        var createResponseTask = page.WaitForResponseAsync(response => response.Request.Method == "POST" && response.Url.EndsWith("/api/v1/documents", StringComparison.Ordinal));
        await page.GetByRole(AriaRole.Button, new() { Name = "ساخت و ورود به ویرایشگر" }).ClickAsync();
        Console.WriteLine("[WorkspaceFlow] document submit clicked");
        await page.WaitForTimeoutAsync(1500);
        var pageText = await page.Locator("body").InnerTextAsync();
        var submitSeen = await page.EvaluateAsync<bool>("() => window.__docresaSubmitSeen");
        Assert.True(createResponseTask.IsCompleted, $"Document create did not send a request. Submit event: {submitSeen}; form: {formState}; browser errors: {string.Join(" | ", clientErrors)}; page: {pageText}");
        var createResponse = await createResponseTask;
        Console.WriteLine("[WorkspaceFlow] document response received");
        var createRequestHeaders = await createResponse.Request.AllHeadersAsync();
        var createOrigin = createRequestHeaders.GetValueOrDefault("origin", "<missing>");
        var hasCreateCsrfHeader = createRequestHeaders.ContainsKey("x-csrf-token");
        var hasAntiforgeryCookie = createRequestHeaders.GetValueOrDefault("cookie", "").Contains("docresa-csrf-dev=", StringComparison.Ordinal);
        Assert.True((int)createResponse.Status == 201, $"Document create returned {(int)createResponse.Status}; origin={createOrigin}; CSRF header present={hasCreateCsrfHeader}; antiforgery cookie present={hasAntiforgeryCookie}");
        await page.WaitForURLAsync(new System.Text.RegularExpressions.Regex("/workspace/documents/[0-9a-f-]+/edit$"), new PageWaitForURLOptions { Timeout = 10_000 });
        await page.GetByRole(AriaRole.Heading, new() { Name = title }).WaitForAsync();
        Console.WriteLine("[WorkspaceFlow] editor loaded");
        await page.GetByRole(AriaRole.Button, new() { Name = "متن", Exact = true }).ClickAsync();
        var textEditor = page.GetByRole(AriaRole.Textbox, new() { Name = "متن", Exact = true });
        await textEditor.DispatchEventAsync("compositionstart", new { data = "" });
        await textEditor.FillAsync("ترکیب فارسی English");
        Assert.DoesNotContain("ترکیب فارسی English", await page.Locator("svg foreignObject div").InnerTextAsync());
        await textEditor.DispatchEventAsync("compositionend", new { data = "ترکیب فارسی English" });
        await page.WaitForFunctionAsync("() => [...document.querySelectorAll('svg foreignObject div')].some(node => node.textContent === 'ترکیب فارسی English')");
        var transformBeforeTextArrow = await page.Locator("svg [data-element-id]").First.GetAttributeAsync("transform");
        await textEditor.PressAsync("ArrowLeft");
        Assert.True(await textEditor.EvaluateAsync<bool>("element => document.activeElement === element"));
        Assert.Equal(transformBeforeTextArrow, await page.Locator("svg [data-element-id]").First.GetAttributeAsync("transform"));
        await textEditor.PressAsync("ArrowRight");
        var keyboardCanvas = page.GetByRole(AriaRole.Region, new() { Name = "بوم طراحی" });
        await keyboardCanvas.FocusAsync();
        Assert.True(await keyboardCanvas.EvaluateAsync<bool>("element => document.activeElement === element"));
        var textElement = page.Locator("svg [data-element-id]").First;
        var transformBeforeNudge = await textElement.GetAttributeAsync("transform");
        await keyboardCanvas.PressAsync("ArrowRight");
        var transformAfterNudge = await textElement.GetAttributeAsync("transform");
        Assert.NotEqual(transformBeforeNudge, transformAfterNudge);
        await keyboardCanvas.PressAsync("Control+z");
        Assert.Equal(transformBeforeNudge, await textElement.GetAttributeAsync("transform"));
        await keyboardCanvas.PressAsync("Control+Shift+z");
        Assert.Equal(transformAfterNudge, await textElement.GetAttributeAsync("transform"));
        await keyboardCanvas.PressAsync("Control+z");
        await keyboardCanvas.PressAsync("Control+d");
        Assert.Equal(2, await page.Locator("svg [data-element-id]").CountAsync());
        await keyboardCanvas.PressAsync("Delete");
        Assert.Single(await page.Locator("svg [data-element-id]").AllAsync());
        var toolbarPanButton = page.GetByRole(AriaRole.Button, new() { Name = "جابجایی دید" });
        await toolbarPanButton.FocusAsync();
        Assert.True(await toolbarPanButton.EvaluateAsync<bool>("element => document.activeElement === element"));
        await toolbarPanButton.PressAsync("Tab");
        Assert.True(await page.GetByRole(AriaRole.Button, new() { Name = "متن", Exact = true }).EvaluateAsync<bool>("element => document.activeElement === element"));
        var firstLayerButton = page.Locator("[data-layer-select]").First;
        await firstLayerButton.FocusAsync();
        Assert.True(await firstLayerButton.EvaluateAsync<bool>("element => document.activeElement === element"));
        await firstLayerButton.PressAsync("Enter");
        await page.GetByLabel("مکان افقی").FocusAsync();
        Assert.True(await page.GetByLabel("مکان افقی").EvaluateAsync<bool>("element => document.activeElement === element"));
        await page.Locator("summary[title='راهنمای میان‌برها']").ClickAsync();
        await page.GetByRole(AriaRole.Region, new() { Name = "راهنمای میان‌برهای ویرایشگر" }).WaitForAsync();
        await page.Locator("summary[title='راهنمای میان‌برها']").ClickAsync();
        await page.GetByLabel("قلم سند").SelectOptionAsync("noto-sans");
        await page.GetByLabel("جهت متن").SelectOptionAsync("ltr");
        await page.GetByLabel("شکستن سطر").SelectOptionAsync("none");
        await page.GetByLabel("سرریز متن").SelectOptionAsync("error");
        await page.GetByLabel("قلم سند").SelectOptionAsync("vazirmatn");
        await page.GetByLabel("جهت متن").SelectOptionAsync("rtl");
        await page.GetByLabel("شکستن سطر").SelectOptionAsync("word");
        await page.GetByLabel("سرریز متن").SelectOptionAsync("clip");
        await page.GetByRole(AriaRole.Button, new() { Name = "افزودن متغیر" }).ClickAsync();
        var variableDialog = page.GetByRole(AriaRole.Dialog);
        await variableDialog.GetByLabel("کلید پایدار").FillAsync("bad-key");
        await variableDialog.GetByRole(AriaRole.Button, new() { Name = "ذخیره" }).ClickAsync();
        await page.GetByText("کلید باید با حرف انگلیسی آغاز شود", new() { Exact = false }).WaitForAsync();
        await variableDialog.GetByLabel("کلید پایدار").FillAsync("field_1");
        await variableDialog.GetByLabel("برچسب نمایشی").FillAsync("نام");
        await variableDialog.GetByLabel("مقدار پیش‌فرض").FillAsync("دوست");
        await variableDialog.GetByRole(AriaRole.Button, new() { Name = "ذخیره" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "افزودن متغیر" }).ClickAsync();
        await variableDialog.GetByLabel("برچسب نمایشی").FillAsync("شهر");
        await variableDialog.GetByLabel("مقدار پیش‌فرض").FillAsync("تهران");
        await variableDialog.GetByRole(AriaRole.Button, new() { Name = "ذخیره" }).ClickAsync();
        await textEditor.FillAsync("سلام ");
        await page.GetByRole(AriaRole.Button, new() { Name = "＋ نام" }).ClickAsync();
        await textEditor.PressSequentiallyAsync(" English و ");
        await page.GetByRole(AriaRole.Button, new() { Name = "＋ شهر" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "ویرایش نام" }).ClickAsync();
        await variableDialog.GetByLabel("مقدار آزمایشی").FillAsync("آزمایشی");
        await variableDialog.GetByRole(AriaRole.Button, new() { Name = "ذخیره" }).ClickAsync();
        await page.GetByLabel("پیش‌نمایش مقدار آزمایشی").CheckAsync();
        try { await page.WaitForFunctionAsync("() => [...document.querySelectorAll('svg foreignObject div')].some(node => node.textContent === 'سلام آزمایشی English و تهران')"); }
        catch (TimeoutException)
        {
            var actual = await page.Locator("svg foreignObject div").AllTextContentsAsync();
            throw new Xunit.Sdk.XunitException($"Variable preview mismatch: {string.Join(" | ", actual)}; page: {await page.Locator("body").InnerTextAsync()}");
        }
        page.Dialog += async (_, dialog) =>
        {
            if (dialog.Type == "prompt") await dialog.AcceptAsync("عنوان تازهٔ آزمون");
            else await dialog.AcceptAsync();
        };
        await page.GetByRole(AriaRole.Button, new() { Name = "حذف شهر" }).ClickAsync();
        await page.WaitForFunctionAsync("() => [...document.querySelectorAll('svg foreignObject div')].some(node => node.textContent === 'سلام آزمایشی English و تهران')");
        await page.GetByRole(AriaRole.Button, new() { Name = "افزودن متغیر" }).ClickAsync();
        await variableDialog.GetByLabel("کلید پایدار").FillAsync("unused");
        await variableDialog.GetByLabel("برچسب نمایشی").FillAsync("موقت");
        await variableDialog.GetByRole(AriaRole.Button, new() { Name = "ذخیره" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "حذف موقت" }).ClickAsync();
        await page.GetByLabel("پیش‌نمایش مقدار آزمایشی").UncheckAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "مستطیل", Exact = true }).ClickAsync();
        await page.GetByLabel("عرض", new() { Exact = true }).FillAsync("180");
        await page.GetByLabel("عرض", new() { Exact = true }).PressAsync("Tab");
        await page.GetByLabel("مکان افقی").FillAsync("300");
        await page.GetByLabel("مکان افقی").PressAsync("Tab");
        await page.GetByLabel("مکان عمودی").FillAsync("200");
        await page.GetByLabel("مکان عمودی").PressAsync("Tab");
        await page.GetByRole(AriaRole.Button, new() { Name = "گروه تازه", Exact = true }).ClickAsync();
        await page.GetByLabel("مکان افقی").FillAsync("500");
        await page.GetByLabel("مکان افقی").PressAsync("Tab");
        await page.GetByLabel("مکان عمودی").FillAsync("300");
        await page.GetByLabel("مکان عمودی").PressAsync("Tab");
        await page.Locator("svg [data-element-id]").Nth(3).WaitForAsync();
        Assert.Equal(4, await page.Locator("svg [data-element-id]").CountAsync());
        var topLevelElements = page.Locator("svg > g[data-element-id]");
        await topLevelElements.Nth(0).ClickAsync();
        await topLevelElements.Nth(1).ClickAsync(new LocatorClickOptions { Modifiers = [KeyboardModifier.Shift] });
        await page.GetByText("2 عنصر انتخاب شده‌اند.", new() { Exact = true }).WaitForAsync();
        var rectangleBeforeDrag = await topLevelElements.Nth(1).GetAttributeAsync("transform");
        var textBounds = await topLevelElements.Nth(0).BoundingBoxAsync();
        Assert.NotNull(textBounds);
        await page.Mouse.MoveAsync(textBounds!.X + textBounds.Width / 2, textBounds.Y + textBounds.Height / 2);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(textBounds.X + textBounds.Width / 2 + 40, textBounds.Y + textBounds.Height / 2 + 30, new MouseMoveOptions { Steps = 4 });
        await page.Mouse.UpAsync();
        var rectangleAfterDrag = await topLevelElements.Nth(1).GetAttributeAsync("transform");
        Assert.NotEqual(rectangleBeforeDrag, rectangleAfterDrag);
        var layerPanel = page.Locator("[aria-label='لایه‌ها']");
        var textLayer = layerPanel.GetByRole(AriaRole.Button, new() { Name = "متن تازه", Exact = true });
        var textLayerName = await textLayer.InnerTextAsync();
        await textLayer.ClickAsync();
        var visibilityToggle = layerPanel.GetByRole(AriaRole.Button, new() { Name = $"پنهان‌کردن {textLayerName}" });
        await visibilityToggle.ClickAsync();
        Assert.Equal("true", await layerPanel.GetByRole(AriaRole.Button, new() { Name = $"نمایش {textLayerName}" }).GetAttributeAsync("aria-pressed"));
        await layerPanel.GetByRole(AriaRole.Button, new() { Name = $"نمایش {textLayerName}" }).ClickAsync();
        var lockToggle = layerPanel.GetByRole(AriaRole.Button, new() { Name = $"قفل‌کردن {textLayerName}" });
        await lockToggle.ClickAsync();
        await layerPanel.GetByRole(AriaRole.Button, new() { Name = $"بازکردن قفل {textLayerName}" }).ClickAsync();
        await layerPanel.GetByRole(AriaRole.Button, new() { Name = "مستطیل", Exact = true }).ClickAsync(new LocatorClickOptions { Modifiers = [KeyboardModifier.Shift] });
        await layerPanel.GetByRole(AriaRole.Button, new() { Name = "گروه‌بندی" }).ClickAsync();
        Assert.Equal(5, await layerPanel.Locator("[data-layer-select]").CountAsync());
        await layerPanel.GetByRole(AriaRole.Button, new() { Name = "گروه تازه", Exact = true }).ClickAsync();
        await layerPanel.GetByRole(AriaRole.Button, new() { Name = "بازکردن گروه" }).ClickAsync();
        Assert.Equal(4, await layerPanel.Locator("[data-layer-select]").CountAsync());
        await layerPanel.GetByRole(AriaRole.Button, new() { Name = "متن تازه", Exact = true }).ClickAsync();
        await layerPanel.GetByRole(AriaRole.Button, new() { Name = "تکثیر" }).ClickAsync();
        Assert.Equal(5, await page.Locator("svg [data-element-id]").CountAsync());
        await layerPanel.GetByRole(AriaRole.Button, new() { Name = "حذف" }).ClickAsync();
        Assert.Equal(4, await page.Locator("svg [data-element-id]").CountAsync());
        var alignmentPanel = page.Locator("[aria-label='تراز و راهنماها']");
        var alignmentTextLayer = layerPanel.GetByRole(AriaRole.Button, new() { Name = "متن تازه", Exact = true });
        var alignmentTextId = await alignmentTextLayer.GetAttributeAsync("data-layer-id");
        Assert.NotNull(alignmentTextId);
        await alignmentTextLayer.ClickAsync();
        await alignmentPanel.GetByRole(AriaRole.Button, new() { Name = "چپ‌چین" }).ClickAsync();
        var alignedTextBounds = await page.Locator($"[aria-label='بوم طراحی'] [data-element-id='{alignmentTextId}']").BoundingBoxAsync();
        var alignedPageBounds = await page.Locator("[aria-label='بوم طراحی'] > svg").BoundingBoxAsync();
        Assert.NotNull(alignedTextBounds);
        Assert.NotNull(alignedPageBounds);
        Assert.InRange(Math.Abs(alignedTextBounds!.X - alignedPageBounds!.X), 0, 2);
        await page.GetByLabel("موقعیت راهنما").FillAsync("300");
        await alignmentPanel.GetByRole(AriaRole.Button, new() { Name = "افزودن راهنمای عمودی" }).ClickAsync();
        await page.GetByLabel("موقعیت راهنما").FillAsync("100");
        await alignmentPanel.GetByRole(AriaRole.Button, new() { Name = "افزودن راهنمای افقی" }).ClickAsync();
        var visibleGuideLines = page.Locator("[title='جابجایی راهنما']");
        Assert.Equal(2, await visibleGuideLines.CountAsync());
        await alignmentPanel.GetByRole(AriaRole.Button, new() { Name = "نمایش راهنماها" }).ClickAsync();
        Assert.Equal(0, await visibleGuideLines.CountAsync());
        await alignmentPanel.GetByRole(AriaRole.Button, new() { Name = "نمایش راهنماها" }).ClickAsync();
        await layerPanel.GetByRole(AriaRole.Button, new() { Name = "متن تازه", Exact = true }).ClickAsync();
        await layerPanel.GetByRole(AriaRole.Button, new() { Name = "مستطیل", Exact = true }).ClickAsync(new LocatorClickOptions { Modifiers = [KeyboardModifier.Shift] });
        await layerPanel.GetByRole(AriaRole.Button, new() { Name = "گروه", Exact = true }).ClickAsync(new LocatorClickOptions { Modifiers = [KeyboardModifier.Shift] });
        var rootTransformsBeforeDistribution = await page.Locator("svg > g[data-element-id]").EvaluateAllAsync<string>("elements => JSON.stringify(elements.map(element => element.getAttribute('transform')))");
        await alignmentPanel.GetByRole(AriaRole.Button, new() { Name = "توزیع افقی" }).ClickAsync();
        var rootTransformsAfterDistribution = await page.Locator("svg > g[data-element-id]").EvaluateAllAsync<string>("elements => JSON.stringify(elements.map(element => element.getAttribute('transform')))");
        Assert.NotEqual(rootTransformsBeforeDistribution, rootTransformsAfterDistribution);
        await alignmentPanel.GetByRole(AriaRole.Button, new() { Name = "چسباندن هنگام جابه‌جایی" }).ClickAsync();
        var snappingToggle = alignmentPanel.GetByRole(AriaRole.Button, new() { Name = "چسباندن هنگام جابه‌جایی" });
        await page.WaitForFunctionAsync("() => [...document.querySelectorAll('button')].some(button => button.getAttribute('aria-label') === 'چسباندن هنگام جابه‌جایی' && button.getAttribute('aria-pressed') === 'false')");
        await snappingToggle.ClickAsync();
        await page.WaitForFunctionAsync("() => [...document.querySelectorAll('button')].some(button => button.getAttribute('aria-label') === 'چسباندن هنگام جابه‌جایی' && button.getAttribute('aria-pressed') === 'true')");
        await layerPanel.GetByRole(AriaRole.Button, new() { Name = "متن تازه", Exact = true }).ClickAsync();
        var canvasSvg = page.Locator("[aria-label='بوم طراحی'] > svg");
        await canvasSvg.ScrollIntoViewIfNeededAsync();
        var guideScreenBounds = await visibleGuideLines.Nth(0).BoundingBoxAsync();
        var textScreenBounds = await page.Locator($"[aria-label='بوم طراحی'] [data-element-id='{alignmentTextId}']").BoundingBoxAsync();
        Assert.NotNull(guideScreenBounds);
        Assert.NotNull(textScreenBounds);
        var textTransformBeforeSnap = await page.Locator($"[aria-label='بوم طراحی'] [data-element-id='{alignmentTextId}']").GetAttributeAsync("transform");
        var snapDx = guideScreenBounds!.X + guideScreenBounds.Width / 2 - textScreenBounds!.X;
        await page.EvaluateAsync("() => { window.__docresaSnapPointerEvents = []; const svg = document.querySelector('[aria-label=\"بوم طراحی\"] > svg'); for (const type of ['pointerdown', 'pointermove', 'pointerup']) svg.addEventListener(type, event => { const target = event.target instanceof Element ? event.target.closest('[data-element-id]') : null; window.__docresaSnapPointerEvents.push({ type, targetId: target?.getAttribute('data-element-id') ?? null, x: event.clientX, y: event.clientY, button: event.button }); }, true); }");
        var pointerStart = new { x = textScreenBounds!.X + textScreenBounds.Width / 2, y = textScreenBounds.Y + textScreenBounds.Height / 4 };
        var pointerHitTest = await page.EvaluateAsync<string>("point => { const target = document.elementFromPoint(point.x, point.y); const element = target instanceof Element ? target.closest('[data-element-id]') : null; return JSON.stringify({ tag: target?.tagName ?? null, className: target?.getAttribute('class'), targetId: element?.getAttribute('data-element-id') ?? null, svg: Boolean(target?.closest('svg')) }); }", pointerStart);
        await page.Mouse.MoveAsync(pointerStart.x, pointerStart.y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(pointerStart.x + snapDx, pointerStart.y, new MouseMoveOptions { Steps = 4 });
        await page.Mouse.UpAsync();
        var snappedText = page.Locator($"[aria-label='بوم طراحی'] [data-element-id='{alignmentTextId}']");
        var snappedTextBounds = await snappedText.BoundingBoxAsync();
        var textTransformAfterSnap = await snappedText.GetAttributeAsync("transform");
        var snapPointerEvents = await page.EvaluateAsync<string>("() => JSON.stringify(window.__docresaSnapPointerEvents)");
        Assert.NotNull(snappedTextBounds);
        Assert.True(Math.Abs(snappedTextBounds!.X - (guideScreenBounds.X + guideScreenBounds.Width / 2)) <= 2, $"Guide X={guideScreenBounds.X}; text before={textScreenBounds.X}; text after={snappedTextBounds.X}; requested screen delta={snapDx}; pointer start={pointerStart}; hit test={pointerHitTest}; transform before={textTransformBeforeSnap}; after={textTransformAfterSnap}; pointer events={snapPointerEvents}");
        await page.GetByLabel("موقعیت راهنما").FillAsync("400");
        await alignmentPanel.GetByRole(AriaRole.Button, new() { Name = "افزودن راهنمای عمودی" }).ClickAsync();
        var saveButton = page.GetByRole(AriaRole.Button, new() { Name = "ذخیرهٔ تغییرها" });
        await page.WaitForFunctionAsync("() => { const button = [...document.querySelectorAll('button')].find(item => item.textContent?.includes('ذخیرهٔ تغییرها')); return button && !button.disabled; }");
        var revisionBodies = new List<string>();
        var revisionResponses = new List<string>();
        await page.RouteAsync("**/api/v1/documents/*/revisions", async route =>
        {
            revisionBodies.Add(route.Request.PostData ?? "");
            var response = await route.FetchAsync();
            revisionResponses.Add(await response.TextAsync());
            if (revisionBodies.Count == 1) await route.AbortAsync();
            else await route.FulfillAsync(new RouteFulfillOptions { Response = response });
        });
        await saveButton.ClickAsync();
        await page.WaitForFunctionAsync("() => [...document.querySelectorAll('[role=status]')].some(status => status.textContent?.startsWith('ذخیره شد'))");
        Assert.Equal(2, revisionBodies.Count);
        using (var firstSave = System.Text.Json.JsonDocument.Parse(revisionBodies[0]))
        using (var retriedSave = System.Text.Json.JsonDocument.Parse(revisionBodies[1]))
        using (var firstResult = System.Text.Json.JsonDocument.Parse(revisionResponses[0]))
        using (var retriedResult = System.Text.Json.JsonDocument.Parse(revisionResponses[1]))
        {
            Assert.Equal(firstSave.RootElement.GetProperty("clientSaveId").GetString(), retriedSave.RootElement.GetProperty("clientSaveId").GetString());
            Assert.Equal(firstSave.RootElement.GetProperty("design").GetRawText(), retriedSave.RootElement.GetProperty("design").GetRawText());
            Assert.Equal(firstResult.RootElement.GetProperty("revisionId").GetString(), retriedResult.RootElement.GetProperty("revisionId").GetString());
        }
        await page.UnrouteAsync("**/api/v1/documents/*/revisions");
        var persistedDocumentUrl = $"http://127.0.0.1:3000/api/v1/documents/{System.Text.RegularExpressions.Regex.Match(page.Url, @"/documents/(?<id>[0-9a-f-]+)/edit$").Groups["id"].Value}";
        var reloadResponseTask = page.WaitForResponseAsync(response => response.Url == persistedDocumentUrl && response.Request.Method == "GET");
        await page.ReloadAsync(new PageReloadOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        using (var saveSnapshot = System.Text.Json.JsonDocument.Parse(revisionBodies[1]))
        using (var reopenedDocument = System.Text.Json.JsonDocument.Parse(await (await reloadResponseTask).TextAsync()))
        {
            var savedDesign = System.Text.Json.Nodes.JsonNode.Parse(saveSnapshot.RootElement.GetProperty("design").GetRawText());
            var reopenedDesign = System.Text.Json.Nodes.JsonNode.Parse(reopenedDocument.RootElement.GetProperty("design").GetRawText());
            Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(savedDesign, reopenedDesign), "The persisted bilingual document design differs from the exact saved revision snapshot.");
        }
        await page.GetByRole(AriaRole.Button, new() { Name = "بزرگ‌نمایی" }).ClickAsync();
        await page.GetByText("120%", new() { Exact = true }).WaitForAsync();
        await page.WaitForFunctionAsync("() => document.querySelector('[aria-label=\"بوم طراحی\"] > svg')?.style.transform.includes('scale(1.2)')");
        Console.WriteLine("[WorkspaceFlow] typed elements rendered and document revision saved");

        var competingPage = await context.NewPageAsync();
        await competingPage.GotoAsync(page.Url, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        await competingPage.GetByRole(AriaRole.Heading, new() { Name = title }).WaitForAsync();
        await competingPage.GetByLabel("موقعیت راهنما").FillAsync("600");
        await competingPage.Locator("[aria-label='تراز و راهنماها']").GetByRole(AriaRole.Button, new() { Name = "افزودن راهنمای عمودی" }).ClickAsync();
        await competingPage.WaitForFunctionAsync("() => [...document.querySelectorAll('[role=status]')].some(status => status.textContent?.startsWith('ذخیره شد'))");
        await page.GetByLabel("موقعیت راهنما").FillAsync("500");
        await page.Locator("[aria-label='تراز و راهنماها']").GetByRole(AriaRole.Button, new() { Name = "افزودن راهنمای عمودی" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "ذخیرهٔ تغییرها" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "ساخت سند از تغییرهای محلی" }).WaitForAsync();
        var conflictedUrl = page.Url;
        await page.GetByRole(AriaRole.Button, new() { Name = "ساخت سند از تغییرهای محلی" }).ClickAsync();
        await page.WaitForFunctionAsync("url => location.href !== url && location.pathname.includes('/workspace/documents/') && location.pathname.endsWith('/edit')", conflictedUrl);
        persistedTitle = $"{title} ـ نسخهٔ تغییرهای محلی";
        await page.GetByRole(AriaRole.Heading, new() { Name = persistedTitle }).WaitForAsync();
        await competingPage.CloseAsync();

        var rejectedForReauthentication = false;
        await page.RouteAsync("**/api/v1/documents/*/revisions", async route =>
        {
            if (!rejectedForReauthentication)
            {
                rejectedForReauthentication = true;
                await route.FulfillAsync(new RouteFulfillOptions
                {
                    Status = 401,
                    ContentType = "application/json",
                    Body = "{\"title\":\"Authentication required\",\"status\":401,\"detail\":\"Sign in again to continue.\"}",
                });
                return;
            }
            await route.FallbackAsync();
        });
        var expiryPage = await context.NewPageAsync();
        await expiryPage.GotoAsync("http://127.0.0.1:3000/workspace", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        await page.GetByLabel("موقعیت راهنما").FillAsync("700");
        await page.Locator("[aria-label='تراز و راهنماها']").GetByRole(AriaRole.Button, new() { Name = "افزودن راهنمای عمودی" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "ذخیرهٔ تغییرها" }).ClickAsync();
        await page.WaitForFunctionAsync("() => [...document.querySelectorAll('[role=status]')].some(status => status.textContent?.startsWith('ورود دوباره لازم است'))");
        await page.UnrouteAsync("**/api/v1/documents/*/revisions");
        await expiryPage.GetByRole(AriaRole.Button, new() { Name = "خروج" }).ClickAsync();
        await expiryPage.WaitForURLAsync("**/login");
        await expiryPage.GetByLabel("ایمیل").FillAsync(email);
        await expiryPage.Locator("input[name='password']").FillAsync("WorkspacePassword123!");
        await expiryPage.GetByRole(AriaRole.Button, new() { Name = "ورود" }).ClickAsync();
        await expiryPage.WaitForURLAsync("**/workspace");
        await page.GetByRole(AriaRole.Button, new() { Name = "پس از ورود، ذخیره را دوباره امتحان کنید" }).ClickAsync();
        await page.WaitForFunctionAsync("() => [...document.querySelectorAll('[role=status]')].some(status => status.textContent?.startsWith('ذخیره شد'))");
        await expiryPage.CloseAsync();

        await page.GetByRole(AriaRole.Link, new() { Name = "بازگشت به سندها" }).ClickAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = persistedTitle }).WaitForAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "خروج" }).ClickAsync();
        await page.WaitForURLAsync("**/login");
        await page.GetByLabel("ایمیل").FillAsync(email);
        await page.Locator("input[name='password']").FillAsync("WorkspacePassword123!");
        await page.GetByRole(AriaRole.Button, new() { Name = "ورود" }).ClickAsync();
        await page.WaitForURLAsync("**/workspace");
        await page.GetByRole(AriaRole.Link, new() { Name = persistedTitle }).WaitForAsync();
        Console.WriteLine("[WorkspaceFlow] logged back in");
        await page.GetByRole(AriaRole.Link, new() { Name = persistedTitle }).ClickAsync();
        await page.Locator("svg [data-element-id]").Nth(3).WaitForAsync();
        Assert.Equal(4, await page.Locator("svg [data-element-id]").CountAsync());
        await page.Locator("[title='جابجایی راهنما']").Nth(2).WaitForAsync();
        Assert.True(await page.Locator("[title='جابجایی راهنما']").CountAsync() >= 3);
        Assert.Contains("سلام {{field_1}} English و تهران", await page.Locator("svg foreignObject div").InnerTextAsync());
        for (var index = 0; index < 96; index++)
            await page.Locator("[aria-label='ابزارهای ویرایشگر']").GetByRole(AriaRole.Button, new() { Name = "مستطیل", Exact = true }).ClickAsync();
        await page.WaitForFunctionAsync("() => document.querySelectorAll('svg [data-element-id]').length === 100");
        await page.EvaluateAsync("() => { window.__docresaFrameSamples = []; const svg = document.querySelector('[aria-label=\"بوم طراحی\"] > svg'); svg.addEventListener('pointermove', () => { const start = performance.now(); requestAnimationFrame(() => window.__docresaFrameSamples.push(performance.now() - start)); }, true); }");
        var performanceTarget = page.Locator("svg [data-element-id]").Last;
        var performanceBounds = await performanceTarget.BoundingBoxAsync();
        Assert.NotNull(performanceBounds);
        var performanceX = performanceBounds!.X + performanceBounds.Width / 2;
        var performanceY = performanceBounds.Y + performanceBounds.Height / 2;
        await page.Mouse.MoveAsync(performanceX, performanceY);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(performanceX + 32, performanceY + 16, new MouseMoveOptions { Steps = 12 });
        await page.Mouse.UpAsync();
        await page.WaitForFunctionAsync("() => window.__docresaFrameSamples.length >= 8");
        var frameSamples = await page.EvaluateAsync<double[]>("() => window.__docresaFrameSamples");
        Array.Sort(frameSamples);
        var p95FrameMs = frameSamples[Math.Clamp((int)Math.Ceiling(frameSamples.Length * 0.95) - 1, 0, frameSamples.Length - 1)];
        var browserMeasurement = await page.EvaluateAsync<string>("() => JSON.stringify({ userAgent: navigator.userAgent, logicalProcessors: navigator.hardwareConcurrency, sampleCount: window.__docresaFrameSamples.length })");
        Console.WriteLine($"[D10] 100 elements; pointermove-to-next-animation-frame p95={p95FrameMs:F2}ms; environment={browserMeasurement}");
        Assert.True(p95FrameMs < 33, $"100-element pointer transaction frame p95 {p95FrameMs:F2}ms exceeded 33ms; environment={browserMeasurement}");
        await page.GetByRole(AriaRole.Link, new() { Name = "بازگشت به سندها" }).ClickAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = title, Exact = true }).WaitForAsync();
        Console.WriteLine("[WorkspaceFlow] reopened saved document");

        var renameResponses = new List<IResponse>();
        page.Response += (_, response) =>
        {
            if (response.Request.Method == "PATCH" && response.Url.Contains("/api/v1/documents/", StringComparison.Ordinal))
                renameResponses.Add(response);
        };
        await page.Locator("article.document-row").Filter(new() { Has = page.GetByRole(AriaRole.Link, new() { Name = title, Exact = true }) }).GetByRole(AriaRole.Button, new() { Name = "تغییر نام", Exact = true }).ClickAsync();
        Console.WriteLine("[WorkspaceFlow] rename clicked");
        await page.WaitForTimeoutAsync(1_500);
        Assert.NotEmpty(renameResponses);
        var renameResponse = renameResponses[0];
        var renameRequestHeaders = await renameResponse.Request.AllHeadersAsync();
        var renameOrigin = renameRequestHeaders.GetValueOrDefault("origin", "<missing>");
        var hasCsrfHeader = renameRequestHeaders.ContainsKey("x-csrf-token");
        Assert.True(renameResponse.Ok, $"Document rename returned {(int)renameResponse.Status}; origin={renameOrigin}; CSRF header present={hasCsrfHeader}");
        await page.GetByRole(AriaRole.Link, new() { Name = "عنوان تازهٔ آزمون" }).WaitForAsync(new LocatorWaitForOptions { Timeout = 10_000 });
        Console.WriteLine("[WorkspaceFlow] renamed");
        await page.Locator("article.document-row").Filter(new() { Has = page.GetByRole(AriaRole.Link, new() { Name = "عنوان تازهٔ آزمون", Exact = true }) }).GetByRole(AriaRole.Button, new() { Name = "حذف", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Button, new() { Name = "حذف سند" }).ClickAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = persistedTitle, Exact = true }).WaitForAsync();
        Console.WriteLine("[WorkspaceFlow] deleted");

        await page.GetByRole(AriaRole.Link, new() { Name = "حساب کاربری" }).First.ClickAsync();
        await page.GetByLabel("نام نمایشی").FillAsync("نام تازه");
        await page.GetByRole(AriaRole.Button, new() { Name = "ذخیرهٔ نام" }).ClickAsync();
        await page.GetByText("نام نمایشی ذخیره شد.").WaitForAsync();
        await page.GetByLabel("گذرواژهٔ فعلی").FillAsync("WorkspacePassword123!");
        await page.GetByLabel("گذرواژهٔ تازه").FillAsync("ChangedWorkspacePassword789");
        await page.GetByRole(AriaRole.Button, new() { Name = "تغییر گذرواژه" }).ClickAsync();
        await page.GetByText("گذرواژه با موفقیت تغییر کرد.").WaitForAsync();
        await page.GetByLabel("گذرواژه", new() { Exact = true }).FillAsync("ChangedWorkspacePassword789");
        var deletionResponseTask = page.WaitForResponseAsync(response => response.Request.Method == "DELETE" && response.Url.EndsWith("/api/v1/account", StringComparison.Ordinal));
        await page.GetByRole(AriaRole.Button, new() { Name = "درخواست حذف حساب" }).ClickAsync();
        var deletionResponse = await deletionResponseTask;
        Assert.Equal(202, deletionResponse.Status);
        await page.GetByText("درخواست حذف ثبت شد و دسترسی حساب غیرفعال شد.", new() { Exact = false }).WaitForAsync();
        Console.WriteLine("[WorkspaceFlow] account profile, password and deletion passed");
    }
}
