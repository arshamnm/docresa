using Docresa.Worker.Rendering;
using Microsoft.Playwright;
using Xunit;

namespace Docresa.RenderingTests;

public sealed class InteractionSandboxTests
{
    [RendererBrowserFact]
    public async Task SelectsDragsZoomsAndPreservesNestedGroupMatricesInsideRtlShell()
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
            ViewportSize = new ViewportSize { Width = 1280, Height = 760 },
            DeviceScaleFactor = 1,
            ServiceWorkers = ServiceWorkerPolicy.Block,
        });
        var page = await context.NewPageAsync();
        await page.GotoAsync("http://127.0.0.1:3000/interaction-sandbox", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        Assert.Equal("rtl", await page.Locator("main.sandbox-shell").GetAttributeAsync("dir"));
        Assert.Equal("ltr", await page.Locator(".sandbox-stage").GetAttributeAsync("dir"));
        await page.Locator("main.sandbox-shell[data-hydrated='true']").WaitForAsync();

        var title = page.Locator("#interaction-item-sandbox-label");
        await title.ClickAsync();
        await page.Locator("#interaction-item-sandbox-label[data-selected='true']").WaitForAsync();
        var originalMatrix = await page.Locator("code").InnerTextAsync();
        var titleBox = await title.BoundingBoxAsync();
        Assert.NotNull(titleBox);
        await page.Mouse.MoveAsync(titleBox.X + titleBox.Width / 2, titleBox.Y + titleBox.Height / 2);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(titleBox.X + titleBox.Width / 2 + 24, titleBox.Y + titleBox.Height / 2 + 16, new MouseMoveOptions { Steps = 4 });
        await page.Mouse.UpAsync();
        await page.WaitForTimeoutAsync(100);
        Assert.NotEqual(originalMatrix, await page.Locator("code").InnerTextAsync());

        await page.GetByTestId("zoom-in").ClickAsync();
        Assert.Equal("125%", (await page.GetByTestId("zoom-level").InnerTextAsync()).Trim());
        Assert.Contains("scale(1.25)", (await page.Locator(".sandbox-stage").GetAttributeAsync("style")) ?? string.Empty);

        var seal = page.Locator("#interaction-item-sandbox-seal");
        await seal.ClickAsync();
        await title.ClickAsync(new LocatorClickOptions { Modifiers = new[] { KeyboardModifier.Shift } });
        Assert.Equal(2, await page.Locator(".sandbox-stage > .interaction-item[data-selected='true']").CountAsync());
        await page.GetByTestId("group-elements").ClickAsync();
        var groups = page.Locator(".sandbox-stage > .interaction-item[data-element-id^='sandbox-group-']");
        Assert.Equal(1, await groups.CountAsync());

        var groupBox = await groups.First.BoundingBoxAsync();
        Assert.NotNull(groupBox);
        await page.Mouse.ClickAsync(groupBox.X + 12, groupBox.Y + groupBox.Height * 0.55f);
        var card = page.Locator("#interaction-item-sandbox-card");
        var cardBox = await card.BoundingBoxAsync();
        Assert.NotNull(cardBox);
        await page.Keyboard.DownAsync("Shift");
        await page.Mouse.ClickAsync(cardBox.X + 10, cardBox.Y + 10);
        await page.Keyboard.UpAsync("Shift");
        Assert.Equal(2, await page.Locator(".sandbox-stage > .interaction-item[data-selected='true']").CountAsync());
        await page.GetByTestId("group-elements").ClickAsync();
        Assert.Equal(2, await page.Locator(".interaction-item[data-element-id^='sandbox-group-']").CountAsync());

        await page.GetByTestId("ungroup-elements").ClickAsync();
        Assert.Equal(0, await page.Locator(".interaction-item[data-element-id^='sandbox-group-']").CountAsync());
        Assert.Equal(3, await page.Locator(".sandbox-stage > .interaction-item").CountAsync());

        var artifactDirectory = Environment.GetEnvironmentVariable("DOCRESA_RENDER_GOLDEN_OUTPUT_DIR");
        if (!string.IsNullOrWhiteSpace(artifactDirectory))
        {
            Directory.CreateDirectory(artifactDirectory);
            await page.ScreenshotAsync(new PageScreenshotOptions
            {
                Path = Path.Combine(artifactDirectory, "interaction-sandbox-final.png"),
                FullPage = true,
            });
        }
    }
}
