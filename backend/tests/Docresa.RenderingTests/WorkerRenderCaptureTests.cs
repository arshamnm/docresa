using System.Diagnostics;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using System.Text;
using System.Security.Cryptography;
using Docresa.Worker;
using Docresa.Worker.Rendering;
using Microsoft.Playwright;
using Xunit;

namespace Docresa.RenderingTests;

public sealed class WorkerRenderCaptureTests
{
    private const string MappedDesign = """
    {
      "schemaVersion": 1,
      "page": { "width": 500, "height": 100, "unit": "px", "background": { "kind": "color", "color": "#ffffff" } },
      "elements": [{ "kind": "text", "id": "20000000-0000-4000-a000-000000000011", "name": "Greeting",
        "visible": true, "locked": false, "opacity": 1, "width": 480, "height": 70, "transform": [1,0,0,1,10,10],
        "segments": [{ "kind": "literal", "text": "Hello " }, { "kind": "variable", "variableId": "20000000-0000-4000-a000-000000000001" }, { "kind": "literal", "text": ". How are you?" }],
        "fontId": "noto-sans", "fontSize": 22, "fontWeight": 400, "color": "#173c43", "alignment": "start",
        "direction": "ltr", "lineHeight": 1.3, "wrap": "word", "overflow": "clip" }],
      "variables": [{ "id": "20000000-0000-4000-a000-000000000001", "key": "field_1", "label": "Name", "required": true, "defaultValue": null }],
      "guides": []
    }
    """;
    private const string MappedDataset = """
    { "columns": [{ "id": "30000000-0000-4000-a000-000000000001", "header": "field_1" }],
      "rows": [["Alice"], ["Bob"]] }
    """;
    private static readonly BatchQueueService.Binding[] MappedBindings =
    [
        new(Guid.Parse("20000000-0000-4000-a000-000000000001"), "column", Guid.Parse("30000000-0000-4000-a000-000000000001"))
    ];

    [Fact]
    public void ResolvesDatasetRowsByVariableIdRatherThanKey()
    {
        using var design = JsonDocument.Parse(MappedDesign);
        using var dataset = JsonDocument.Parse(MappedDataset);
        var first = BatchQueueService.ResolveValues(design.RootElement, dataset.RootElement, 0, MappedBindings);
        var second = BatchQueueService.ResolveValues(design.RootElement, dataset.RootElement, 1, MappedBindings);
        Assert.Equal("Alice", first["20000000-0000-4000-a000-000000000001"]);
        Assert.Equal("Bob", second["20000000-0000-4000-a000-000000000001"]);
        Assert.False(first.ContainsKey("field_1"));
    }

    [RendererBrowserFact]
    public async Task RendersMappedDatasetValuesInEveryOutputFormat()
    {
        using var design = JsonDocument.Parse(MappedDesign);
        using var dataset = JsonDocument.Parse(MappedDataset);
        var values = BatchQueueService.ResolveValues(design.RootElement, dataset.RootElement, 0, MappedBindings);
        var literalDesign = MappedDesign.Replace(
            """{ "kind": "variable", "variableId": "20000000-0000-4000-a000-000000000001" }""",
            """{ "kind": "literal", "text": "Alice" }""", StringComparison.Ordinal);
        Assert.NotEqual(MappedDesign, literalDesign);
        using var expected = JsonDocument.Parse(literalDesign);
        var renderer = new WorkerRenderCapture();
        foreach (var format in new[] { RenderOutputFormat.Pdf, RenderOutputFormat.Png, RenderOutputFormat.Jpeg })
        {
            var actual = await renderer.CaptureAsync(new RenderCaptureRequest(design.RootElement, values,
                new Dictionary<string, OwnedRenderAsset>(), format, 96));
            if (format == RenderOutputFormat.Pdf)
                Assert.Contains("Hello Alice. How are you?", await ExtractPdfTextAsync(actual.Bytes), StringComparison.Ordinal);
            else
            {
                var reference = await renderer.CaptureAsync(new RenderCaptureRequest(expected.RootElement,
                    new Dictionary<string, string>(), new Dictionary<string, OwnedRenderAsset>(), format, 96));
                if (format == RenderOutputFormat.Png)
                {
                    var actualImage = DecodeRgbaPng(actual.Bytes);
                    var referenceImage = DecodeRgbaPng(reference.Bytes);
                    Assert.Equal(referenceImage.Pixels, actualImage.Pixels);
                }
                else Assert.True(actual.Bytes.AsSpan().SequenceEqual(reference.Bytes), $"{format} differs from the literal-text reference.");
            }
        }
    }

    [Fact]
    public void GenerationReadinessRequiresConfiguredChromiumAndSandboxAssets()
    {
        var browserRoot = Path.Combine(Path.GetTempPath(), $"docresa-playwright-{Guid.NewGuid():N}");
        var sandboxPath = Path.Combine(browserRoot, "chrome-sandbox-helper");
        try
        {
            Assert.Equal("chromium_missing", new WorkerRenderCapture().CheckGenerationReadiness(browserRoot, sandboxPath));
            Directory.CreateDirectory(Path.Combine(browserRoot, "chromium-1234"));
            Assert.Equal("chromium_sandbox_missing", new WorkerRenderCapture().CheckGenerationReadiness(browserRoot, sandboxPath));
            File.WriteAllBytes(sandboxPath, [0]);
            Assert.Equal("healthy", new WorkerRenderCapture().CheckGenerationReadiness(browserRoot, sandboxPath));
        }
        finally
        {
            if (Directory.Exists(browserRoot)) Directory.Delete(browserRoot, recursive: true);
        }
    }

    [RendererBrowserFact]
    public async Task EnforcesTextOverflowPolicyAndRejectsUnsupportedFonts()
    {
        const string documentJson = """
        {
          "schemaVersion": 1,
          "page": { "width": 160, "height": 100, "unit": "px", "background": { "kind": "transparent" } },
          "elements": [
            { "kind": "text", "id": "10000000-0000-4000-a000-000000000002", "name": "Overflow", "visible": true, "locked": false, "opacity": 1, "width": 80, "height": 24, "transform": [1,0,0,1,0,0], "segments": [{ "kind": "literal", "text": "UNBROKEN-IDENTIFIER-THAT-OVERFLOWS" }], "fontId": "noto-sans", "fontSize": 16, "fontWeight": 700, "color": "#173c43", "alignment": "start", "direction": "ltr", "lineHeight": 1.2, "wrap": "none", "overflow": "error" }
          ],
          "variables": [], "guides": []
        }
        """;
        using var design = JsonDocument.Parse(documentJson);
        var capture = new WorkerRenderCapture();
        var request = new RenderCaptureRequest(design.RootElement, new Dictionary<string, string>(),
            new Dictionary<string, OwnedRenderAsset>(), RenderOutputFormat.Png, 96);

        await Assert.ThrowsAsync<PlaywrightException>(() => capture.CaptureAsync(request));

        using var unsupported = JsonDocument.Parse(documentJson.Replace("noto-sans", "unbundled-font", StringComparison.Ordinal));
        await Assert.ThrowsAsync<PlaywrightException>(() => capture.CaptureAsync(request with { Document = unsupported.RootElement }));
    }

    [RendererBrowserFact]
    public async Task CapturesA4AndCustomPagesAtEverySupportedRasterDpi()
    {
        var capture = new WorkerRenderCapture();
        var pages = new[]
        {
            (Width: 210d, Height: 297d, Unit: "mm", Pixels: new[] { (794, 1123), (1240, 1754), (2480, 3508) }),
            (Width: 203.2d, Height: 152.4d, Unit: "mm", Pixels: new[] { (768, 576), (1200, 900), (2400, 1800) }),
            (Width: 640d, Height: 480d, Unit: "px", Pixels: new[] { (640, 480), (1000, 750), (2000, 1500) }),
        };
        var dpis = new[] { 96, 150, 300 };
        foreach (var page in pages)
        {
            using var design = JsonDocument.Parse($$"""
            {
              "schemaVersion": 1,
              "page": { "width": {{page.Width}}, "height": {{page.Height}}, "unit": "{{page.Unit}}", "background": { "kind": "transparent" } },
              "elements": [], "variables": [], "guides": []
            }
            """);
            foreach (var (dpi, index) in dpis.Select((value, index) => (value, index)))
            {
                var output = await capture.CaptureAsync(new RenderCaptureRequest(design.RootElement,
                    new Dictionary<string, string>(), new Dictionary<string, OwnedRenderAsset>(), RenderOutputFormat.Png, dpi));
                Assert.Equal(page.Pixels[index], (output.PixelWidth, output.PixelHeight));
            }
            var pdf = await capture.CaptureAsync(new RenderCaptureRequest(design.RootElement,
                new Dictionary<string, string>(), new Dictionary<string, OwnedRenderAsset>(), RenderOutputFormat.Pdf, 96));
            var widthMm = page.Unit == "mm" ? page.Width : page.Width * 25.4 / 96;
            var heightMm = page.Unit == "mm" ? page.Height : page.Height * 25.4 / 96;
            Assert.True(Math.Abs(pdf.PhysicalWidthMm!.Value - widthMm) <= 0.1,
                $"pdf_width_mm:{page.Unit}:{page.Width}x{page.Height}:actual={pdf.PhysicalWidthMm.Value}:expected={widthMm}");
            Assert.True(Math.Abs(pdf.PhysicalHeightMm!.Value - heightMm) <= 0.1,
                $"pdf_height_mm:{page.Unit}:{page.Width}x{page.Height}:actual={pdf.PhysicalHeightMm.Value}:expected={heightMm}");
        }
    }

    [RendererBrowserFact]
    public async Task PreservesTransparentPixelsAndElementOpacityInPng()
    {
        using var design = JsonDocument.Parse("""
        {
          "schemaVersion": 1,
          "page": { "width": 64, "height": 64, "unit": "px", "background": { "kind": "transparent" } },
          "elements": [
            { "kind": "rectangle", "id": "10000000-0000-4000-a000-000000000003", "name": "Half-opacity red square", "visible": true, "locked": false, "opacity": 0.5, "width": 20, "height": 20, "transform": [1,0,0,1,20,20], "fill": "#ff0000", "stroke": null, "strokeWidth": 0, "cornerRadius": 0 }
          ], "variables": [], "guides": []
        }
        """);
        var result = await new WorkerRenderCapture().CaptureAsync(new RenderCaptureRequest(design.RootElement,
            new Dictionary<string, string>(), new Dictionary<string, OwnedRenderAsset>(), RenderOutputFormat.Png, 96));
        var image = DecodeRgbaPng(result.Bytes);
        var transparentAlpha = (0 * image.Width + 0) * 4 + 3;
        var squareAlpha = (25 * image.Width + 25) * 4 + 3;
        Assert.Equal((byte)0, image.Pixels[transparentAlpha]);
        Assert.InRange(image.Pixels[squareAlpha], (byte)127, (byte)128);
    }

    [RendererBrowserFact]
    public async Task MatchesPinnedBrowserReferenceForFullPageAndTextRegion()
    {
        using var design = JsonDocument.Parse("""
        {
          "schemaVersion": 1,
          "page": { "width": 320, "height": 160, "unit": "px", "background": { "kind": "color", "color": "#ffffff" } },
          "elements": [
            { "kind": "rectangle", "id": "10000000-0000-4000-a000-000000000004", "name": "Accent", "visible": true, "locked": false, "opacity": 1, "width": 280, "height": 104, "transform": [1,0,0,1,20,28], "fill": "#f2f7f6", "stroke": "#0e5962", "strokeWidth": 1, "cornerRadius": 6 },
            { "kind": "text", "id": "10000000-0000-4000-a000-000000000005", "name": "Mixed bidi reference", "visible": true, "locked": false, "opacity": 1, "width": 240, "height": 64, "transform": [1,0,0,1,40,48], "segments": [{ "kind": "literal", "text": "گواهی · DOC-2026-001 · سلام فارسی" }], "fontId": "vazirmatn", "fontSize": 22, "fontWeight": 700, "color": "#163f46", "alignment": "center", "direction": "auto", "lineHeight": 1.3, "wrap": "word", "overflow": "clip" }
          ], "variables": [], "guides": []
        }
        """);
        var request = new RenderCaptureRequest(design.RootElement, new Dictionary<string, string>(),
            new Dictionary<string, OwnedRenderAsset>(), RenderOutputFormat.Png, 96);
        var actual = await new WorkerRenderCapture().CaptureAsync(request);
        var referenceBytes = await CaptureBrowserReferenceAsync(design.RootElement, 320, 160);
        var actualImage = DecodeRgbaPng(actual.Bytes);
        var referenceImage = DecodeRgbaPng(referenceBytes);

        Assert.Equal((referenceImage.Width, referenceImage.Height), (actualImage.Width, actualImage.Height));
        Assert.True(ChangedPixelRatio(actualImage.Pixels, referenceImage.Pixels, 320, 160, 0, 0, 320, 160) <= 0.005,
            "Full-page raster differs from pinned Chromium reference beyond 0.5% pixels with channel delta above 16/255.");
        Assert.True(ChangedPixelRatio(actualImage.Pixels, referenceImage.Pixels, 320, 160, 40, 40, 240, 80) <= 0.005,
            "Text-region raster differs from pinned Chromium reference beyond 0.5% pixels with channel delta above 16/255.");

        var goldenDirectory = Environment.GetEnvironmentVariable("DOCRESA_RENDER_GOLDEN_OUTPUT_DIR");
        var approvedDirectory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../packages/renderer/fixtures/goldens"));
        var fullGoldenPath = Path.Combine(approvedDirectory, "bidi-mixed-line.full.png");
        var textGoldenPath = Path.Combine(approvedDirectory, "bidi-mixed-line.text.png");
        if (!string.IsNullOrWhiteSpace(goldenDirectory))
        {
            Directory.CreateDirectory(goldenDirectory);
            var textReference = await CaptureBrowserReferenceAsync(design.RootElement, 320, 160, clipX: 40, clipY: 40, clipWidth: 240, clipHeight: 80);
            await File.WriteAllBytesAsync(Path.Combine(goldenDirectory, Path.GetFileName(fullGoldenPath)), referenceBytes);
            await File.WriteAllBytesAsync(Path.Combine(goldenDirectory, Path.GetFileName(textGoldenPath)), textReference);
            var manifest = new
            {
                fixture = "bidi-mixed-line",
                source = "Pinned Chromium rendering the shared schema-v1 renderer bundle in a separate reference context",
                width = 320,
                height = 160,
                textCrop = new { x = 40, y = 40, width = 240, height = 80 },
                maximumPixelsOverChannelDelta16 = 0.005,
                files = new[]
                {
                    new { path = Path.GetFileName(fullGoldenPath), sha256 = Convert.ToHexString(SHA256.HashData(referenceBytes)).ToLowerInvariant() },
                    new { path = Path.GetFileName(textGoldenPath), sha256 = Convert.ToHexString(SHA256.HashData(textReference)).ToLowerInvariant() },
                },
            };
            await File.WriteAllTextAsync(Path.Combine(goldenDirectory, "manifest.json"), JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
        }
        else
        {
            Assert.True(File.Exists(fullGoldenPath), $"approved_visual_golden_missing:{fullGoldenPath}");
            Assert.True(File.Exists(textGoldenPath), $"approved_text_region_golden_missing:{textGoldenPath}");
            var approvedFull = DecodeRgbaPng(await File.ReadAllBytesAsync(fullGoldenPath));
            var approvedText = DecodeRgbaPng(await File.ReadAllBytesAsync(textGoldenPath));
            Assert.Equal((320, 160), (approvedFull.Width, approvedFull.Height));
            Assert.Equal((240, 80), (approvedText.Width, approvedText.Height));
            Assert.True(ChangedPixelRatio(actualImage.Pixels, approvedFull.Pixels, 320, 160, 0, 0, 320, 160) <= 0.005,
                "Worker raster differs from approved immutable full-page golden beyond 0.5% pixels with channel delta above 16/255.");
            Assert.True(ChangedPixelRatio(CropRgba(actualImage.Pixels, 320, 40, 40, 240, 80), approvedText.Pixels, 240, 80, 0, 0, 240, 80) <= 0.005,
                "Worker raster differs from approved immutable text-region golden beyond 0.5% pixels with channel delta above 16/255.");
        }
    }

    [RendererBrowserFact]
    public async Task MatchesConfiguredJpegBackgroundAgainstPinnedBrowserReference()
    {
        using var design = JsonDocument.Parse("""
        {
          "schemaVersion": 1,
          "page": { "width": 64, "height": 64, "unit": "px", "background": { "kind": "transparent" } },
          "elements": [], "variables": [], "guides": []
        }
        """);
        const string background = "#f3f1ed";
        var result = await new WorkerRenderCapture().CaptureAsync(new RenderCaptureRequest(design.RootElement,
            new Dictionary<string, string>(), new Dictionary<string, OwnedRenderAsset>(), RenderOutputFormat.Jpeg, 96,
            JpegBackground: background));
        var reference = await CaptureBrowserReferenceAsync(design.RootElement, 64, 64, jpeg: true, jpegBackground: background);
        Assert.Equal("image/jpeg", result.MediaType);
        Assert.True(result.Bytes.AsSpan().SequenceEqual(reference), "Worker JPEG differs from the pinned browser reference using the configured background.");
    }

    [RendererBrowserFact]
    public async Task RendersRtlLtrAutoParagraphsAndResolvedMixedScriptVariables()
    {
        const string recipientId = "20000000-0000-4000-a000-000000000001";
        const string identifierId = "20000000-0000-4000-a000-000000000002";
        using var design = JsonDocument.Parse("""
        {
          "schemaVersion": 1,
          "page": { "width": 500, "height": 260, "unit": "px", "background": { "kind": "color", "color": "#ffffff" } },
          "elements": [
            { "kind": "text", "id": "20000000-0000-4000-a000-000000000011", "name": "RTL paragraph", "visible": true, "locked": false, "opacity": 1, "width": 480, "height": 62, "transform": [1,0,0,1,10,10], "segments": [{ "kind": "literal", "text": "گواهی فارسی DOC-2026-001 · چند خط متن" }], "fontId": "vazirmatn", "fontSize": 18, "fontWeight": 400, "color": "#173c43", "alignment": "end", "direction": "rtl", "lineHeight": 1.3, "wrap": "word", "overflow": "clip" },
            { "kind": "text", "id": "20000000-0000-4000-a000-000000000012", "name": "LTR paragraph", "visible": true, "locked": false, "opacity": 1, "width": 480, "height": 62, "transform": [1,0,0,1,10,82], "segments": [{ "kind": "literal", "text": "DOCRESA-CERTIFICATE-2026-UNBROKEN-IDENTIFIER-001" }], "fontId": "noto-sans", "fontSize": 16, "fontWeight": 700, "color": "#173c43", "alignment": "center", "direction": "ltr", "lineHeight": 1.2, "wrap": "word", "overflow": "clip" },
            { "kind": "text", "id": "20000000-0000-4000-a000-000000000013", "name": "Auto variable paragraph", "visible": true, "locked": false, "opacity": 1, "width": 480, "height": 92, "transform": [1,0,0,1,10,154], "segments": [{ "kind": "literal", "text": "{literal} / " }, { "kind": "variable", "variableId": "20000000-0000-4000-a000-000000000001" }, { "kind": "literal", "text": " / " }, { "kind": "variable", "variableId": "20000000-0000-4000-a000-000000000002" }], "fontId": "vazirmatn", "fontSize": 18, "fontWeight": 700, "color": "#173c43", "alignment": "center", "direction": "auto", "lineHeight": 1.3, "wrap": "word", "overflow": "clip" }
          ],
          "variables": [
            { "id": "20000000-0000-4000-a000-000000000001", "key": "recipient", "label": "Recipient", "required": false, "defaultValue": "مریم" },
            { "id": "20000000-0000-4000-a000-000000000002", "key": "identifier", "label": "Identifier", "required": false, "defaultValue": "DOC-001" }
          ],
          "guides": []
        }
        """);
        var capture = new WorkerRenderCapture();
        var values = new Dictionary<string, string> { [recipientId] = "سارا Smith", [identifierId] = "ID-2026-07" };
        var request = new RenderCaptureRequest(design.RootElement, values, new Dictionary<string, OwnedRenderAsset>(), RenderOutputFormat.Pdf, 96);
        var result = await capture.CaptureAsync(request);
        var text = await ExtractPdfTextAsync(result.Bytes);
        var raster = await capture.CaptureAsync(new RenderCaptureRequest(design.RootElement, values,
            new Dictionary<string, OwnedRenderAsset>(), RenderOutputFormat.Png, 96));
        await AssertRasterMatchesReference(raster.Bytes,
            design.RootElement, 500, 260, 10, 10, 480, 240,
            "section-6-3-directions-variables.full.png", "section-6-3-directions-variables.text.png", values);

        Assert.Equal(1, result.PdfPageCount);
        Assert.Contains("DOCRESA-CERTIFICATE-2026-UNBROKEN-IDENTIFIER-001", text, StringComparison.Ordinal);
        Assert.Contains("{literal}", text, StringComparison.Ordinal);
        Assert.Contains("Smith", text, StringComparison.Ordinal);
        Assert.Contains("ID-2026-07", text, StringComparison.Ordinal);
        Assert.DoesNotContain("مریم", text, StringComparison.Ordinal);
    }

    [RendererBrowserFact]
    public async Task RendersBothPinnedFontsAtBothSupportedWeights()
    {
        using var design = JsonDocument.Parse("""
        {
          "schemaVersion": 1,
          "page": { "width": 500, "height": 148, "unit": "px", "background": { "kind": "color", "color": "#ffffff" } },
          "elements": [
            { "kind": "text", "id": "50000000-0000-4000-a000-000000000001", "name": "Vazirmatn 400", "visible": true, "locked": false, "opacity": 1, "width": 480, "height": 30, "transform": [1,0,0,1,10,5], "segments": [{ "kind": "literal", "text": "سلام Regular 400" }], "fontId": "vazirmatn", "fontSize": 18, "fontWeight": 400, "color": "#173c43", "alignment": "start", "direction": "auto", "lineHeight": 1.2, "wrap": "none", "overflow": "clip" },
            { "kind": "text", "id": "50000000-0000-4000-a000-000000000002", "name": "Vazirmatn 700", "visible": true, "locked": false, "opacity": 1, "width": 480, "height": 30, "transform": [1,0,0,1,10,39], "segments": [{ "kind": "literal", "text": "سلام Bold 700" }], "fontId": "vazirmatn", "fontSize": 18, "fontWeight": 700, "color": "#173c43", "alignment": "start", "direction": "auto", "lineHeight": 1.2, "wrap": "none", "overflow": "clip" },
            { "kind": "text", "id": "50000000-0000-4000-a000-000000000003", "name": "Noto Sans 400", "visible": true, "locked": false, "opacity": 1, "width": 480, "height": 30, "transform": [1,0,0,1,10,73], "segments": [{ "kind": "literal", "text": "Noto Sans Regular 400" }], "fontId": "noto-sans", "fontSize": 18, "fontWeight": 400, "color": "#173c43", "alignment": "start", "direction": "ltr", "lineHeight": 1.2, "wrap": "none", "overflow": "clip" },
            { "kind": "text", "id": "50000000-0000-4000-a000-000000000004", "name": "Noto Sans 700", "visible": true, "locked": false, "opacity": 1, "width": 480, "height": 30, "transform": [1,0,0,1,10,107], "segments": [{ "kind": "literal", "text": "Noto Sans Bold 700" }], "fontId": "noto-sans", "fontSize": 18, "fontWeight": 700, "color": "#173c43", "alignment": "start", "direction": "ltr", "lineHeight": 1.2, "wrap": "none", "overflow": "clip" }
          ],
          "variables": [], "guides": []
        }
        """);
        var capture = new WorkerRenderCapture();
        var request = new RenderCaptureRequest(design.RootElement, new Dictionary<string, string>(),
            new Dictionary<string, OwnedRenderAsset>(), RenderOutputFormat.Pdf, 96);
        var pdf = await capture.CaptureAsync(request);
        var extracted = await ExtractPdfTextAsync(pdf.Bytes);
        Assert.Contains("Regular 400", extracted, StringComparison.Ordinal);
        Assert.Contains("Bold 700", extracted, StringComparison.Ordinal);
        Assert.Contains("Noto Sans Regular 400", extracted, StringComparison.Ordinal);
        Assert.Contains("Noto Sans Bold 700", extracted, StringComparison.Ordinal);

        var raster = await capture.CaptureAsync(request with { Format = RenderOutputFormat.Png });
        await AssertRasterMatchesReference(raster.Bytes,
            design.RootElement, 500, 148, 10, 5, 480, 132,
            "section-6-3-font-weights.full.png", "section-6-3-font-weights.text.png");
    }

    [RendererBrowserFact]
    public async Task RendersOwnedAssetsInsideNestedGroupsWithRotatedSelectableText()
    {
        const string pngId = "30000000-0000-4000-a000-000000000001";
        const string svgId = "30000000-0000-4000-a000-000000000002";
        using var design = JsonDocument.Parse("""
        {
          "schemaVersion": 1,
          "page": { "width": 192, "height": 128, "unit": "px", "background": { "kind": "transparent" } },
          "elements": [
            { "kind": "group", "id": "30000000-0000-4000-a000-000000000011", "name": "Outer", "visible": true, "locked": false, "opacity": 1, "width": 150, "height": 100, "transform": [1,0,0,1,12,10], "children": [
              { "kind": "image", "id": "30000000-0000-4000-a000-000000000012", "name": "Embedded PNG", "visible": true, "locked": false, "opacity": 1, "width": 28, "height": 28, "transform": [0,1,-1,0,42,22], "assetId": "30000000-0000-4000-a000-000000000001", "fit": "stretch" },
              { "kind": "group", "id": "30000000-0000-4000-a000-000000000013", "name": "Nested SVG and text", "visible": true, "locked": false, "opacity": 0.8, "width": 150, "height": 62, "transform": [1,0,0,1,26,34], "children": [
                { "kind": "svg", "id": "30000000-0000-4000-a000-000000000014", "name": "Owned SVG", "visible": true, "locked": false, "opacity": 1, "width": 30, "height": 30, "transform": [1,0,0,1,0,0], "assetId": "30000000-0000-4000-a000-000000000002", "fit": "contain" },
                { "kind": "text", "id": "30000000-0000-4000-a000-000000000015", "name": "Rotated text", "visible": true, "locked": false, "opacity": 1, "width": 120, "height": 28, "transform": [0.866,0.5,-0.5,0.866,28,10], "segments": [{ "kind": "literal", "text": "ROTATED-ID-007" }], "fontId": "noto-sans", "fontSize": 15, "fontWeight": 700, "color": "#173c43", "alignment": "start", "direction": "ltr", "lineHeight": 1.2, "wrap": "none", "overflow": "clip" }
              ] }
            ] }
          ],
          "variables": [], "guides": []
        }
        """);
        var svg = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"16\" height=\"16\"><path d=\"M1 1h14v14H1z\" fill=\"#17656d\"/><circle cx=\"8\" cy=\"8\" r=\"3\" fill=\"#fff\"/></svg>");
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jH6sAAAAASUVORK5CYII=");
        var assets = new Dictionary<string, OwnedRenderAsset>
        {
            [pngId] = new("image/png", png),
            [svgId] = new("image/svg+xml", svg),
        };
        var capture = new WorkerRenderCapture();
        var common = new RenderCaptureRequest(design.RootElement, new Dictionary<string, string>(), assets, RenderOutputFormat.Png, 96);
        var raster = await capture.CaptureAsync(common);
        var pdf = await capture.CaptureAsync(common with { Format = RenderOutputFormat.Pdf });
        var extractedText = await ExtractPdfTextAsync(pdf.Bytes);

        Assert.Equal((192, 128), (raster.PixelWidth, raster.PixelHeight));
        Assert.Equal(0, raster.BlockedRequestCount);
        Assert.Equal(1, pdf.PdfPageCount);
        Assert.Contains("ROTATED-ID-007", string.Concat(extractedText.Where(character => !char.IsWhiteSpace(character))), StringComparison.Ordinal);
    }

    [RendererBrowserFact]
    public async Task RejectsGlyphMissingFromPinnedFontInsteadOfUsingHostFallback()
    {
        using var design = JsonDocument.Parse("""
        {
          "schemaVersion": 1,
          "page": { "width": 64, "height": 64, "unit": "px", "background": { "kind": "color", "color": "#ffffff" } },
          "elements": [
            { "kind": "text", "id": "40000000-0000-4000-a000-000000000001", "name": "Missing glyph", "visible": true, "locked": false, "opacity": 1, "width": 60, "height": 32, "transform": [1,0,0,1,2,2], "segments": [{ "kind": "literal", "text": "Snowman ☃" }], "fontId": "noto-sans", "fontSize": 16, "fontWeight": 400, "color": "#000000", "alignment": "start", "direction": "ltr", "lineHeight": 1.2, "wrap": "word", "overflow": "clip" }
          ],
          "variables": [], "guides": []
        }
        """);

        var exception = await Assert.ThrowsAsync<PlaywrightException>(() => new WorkerRenderCapture().CaptureAsync(
            new RenderCaptureRequest(design.RootElement, new Dictionary<string, string>(),
                new Dictionary<string, OwnedRenderAsset>(), RenderOutputFormat.Png, 96)));

        Assert.Contains("unsupported_glyph:U+2603", exception.Message, StringComparison.Ordinal);
    }

    private static async Task<byte[]> CaptureBrowserReferenceAsync(JsonElement design, int width, int height,
        bool jpeg = false, string jpegBackground = "#ffffff", int clipX = 0, int clipY = 0, int? clipWidth = null, int? clipHeight = null,
        IReadOnlyDictionary<string, string>? resolvedValues = null)
    {
        var renderingRoot = Path.Combine(AppContext.BaseDirectory, "rendering");
        var manifestPath = Path.Combine(renderingRoot, "fonts", "manifest.json");
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(manifestPath));
        var fonts = manifest.RootElement.GetProperty("fonts").EnumerateArray()
            .Select(font => (Id: font.GetProperty("id").GetString()!, File: font.GetProperty("file").GetString()!,
                CodePointRanges: font.GetProperty("codePointRanges").EnumerateArray().Select(range => new[] { range[0].GetInt32(), range[1].GetInt32() }).ToArray())).ToArray();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true, ChromiumSandbox = true });
        await using var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = width, Height = height },
            DeviceScaleFactor = 1,
            ServiceWorkers = ServiceWorkerPolicy.Block,
        });
        var page = await context.NewPageAsync();
        await page.SetContentAsync("<!doctype html><html><head><meta charset=\"utf-8\"></head><body><main id=\"render-root\"></main></body></html>");
        await page.AddStyleTagAsync(new PageAddStyleTagOptions
        {
            Content = "html,body,#render-root{box-sizing:border-box;margin:0;padding:0;width:100%;height:100%;overflow:hidden}svg{display:block;width:100%;height:100%}",
        });
        foreach (var font in fonts)
        {
            var bytes = await File.ReadAllBytesAsync(Path.Combine(renderingRoot, "fonts", font.File));
            var data = Convert.ToBase64String(bytes);
            await page.AddStyleTagAsync(new PageAddStyleTagOptions
            {
                Content = $"@font-face{{font-family:\"{font.Id}\";src:url(data:font/ttf;base64,{data}) format('truetype');font-weight:100 900;font-style:normal}}",
            });
        }
        await page.AddScriptTagAsync(new PageAddScriptTagOptions { Path = Path.Combine(renderingRoot, "renderer.iife.js") });
        var ids = fonts.Select(font => font.Id).ToArray();
        await page.EvaluateAsync("async payload => { const assets={resolve:async id=>{throw new Error('unexpected_asset:'+id)}}; const rendered=await window.DocresaRenderer.renderDocument(payload.design,payload.values,{supportedFontIds:new Set(payload.fontIds),fontCodePointRanges:payload.fontCodePointRanges,assets}); const host=document.getElementById('render-root'); host.replaceChildren(rendered.svg); await document.fonts.ready; for (const id of payload.fontIds) await document.fonts.load(`16px \"${id}\"`); await new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))); }", new { design, values = resolvedValues ?? new Dictionary<string, string>(), fontIds = ids, fontCodePointRanges = fonts.ToDictionary(font => font.Id, font => font.CodePointRanges) });
        if (jpeg) await page.EvaluateAsync("color => { document.body.style.background = color; }", jpegBackground);
        return await page.ScreenshotAsync(new PageScreenshotOptions
        {
            Type = jpeg ? ScreenshotType.Jpeg : ScreenshotType.Png,
            Quality = jpeg ? 90 : null,
            OmitBackground = !jpeg,
            Scale = ScreenshotScale.Device,
            Clip = new Clip { X = clipX, Y = clipY, Width = clipWidth ?? width, Height = clipHeight ?? height },
            Animations = ScreenshotAnimations.Disabled,
        });
    }

    private static async Task SaveGoldenCandidateAsync(string fileName, byte[] bytes)
    {
        var directory = Environment.GetEnvironmentVariable("DOCRESA_RENDER_GOLDEN_OUTPUT_DIR");
        if (string.IsNullOrWhiteSpace(directory)) return;
        Directory.CreateDirectory(directory);
        await File.WriteAllBytesAsync(Path.Combine(directory, fileName), bytes);
    }

    private static async Task AssertRasterMatchesReference(byte[] actualBytes, JsonElement design,
        int width, int height, int textX, int textY, int textWidth, int textHeight,
        string fullFileName, string textFileName, IReadOnlyDictionary<string, string>? resolvedValues = null)
    {
        var actual = DecodeRgbaPng(actualBytes);
        var referenceBytes = await CaptureBrowserReferenceAsync(design, width, height, resolvedValues: resolvedValues);
        var reference = DecodeRgbaPng(referenceBytes);
        var textReferenceBytes = await CaptureBrowserReferenceAsync(design, width, height,
            clipX: textX, clipY: textY, clipWidth: textWidth, clipHeight: textHeight, resolvedValues: resolvedValues);
        var textReference = DecodeRgbaPng(textReferenceBytes);
        var outputDirectory = Environment.GetEnvironmentVariable("DOCRESA_RENDER_GOLDEN_OUTPUT_DIR");
        if (!string.IsNullOrWhiteSpace(outputDirectory))
        {
            var workerFileName = fullFileName.Replace(".full.png", ".worker.png", StringComparison.Ordinal);
            await SaveGoldenCandidateAsync(workerFileName, actualBytes);
            await SaveGoldenCandidateAsync(fullFileName, referenceBytes);
            await SaveGoldenCandidateAsync(textFileName, textReferenceBytes);
        }
        Assert.Equal((width, height), (actual.Width, actual.Height));
        Assert.Equal((width, height), (reference.Width, reference.Height));
        Assert.Equal((textWidth, textHeight), (textReference.Width, textReference.Height));
        var fullDiff = ChangedPixelRatio(actual.Pixels, reference.Pixels, width, height, 0, 0, width, height);
        var textDiff = ChangedPixelRatio(actual.Pixels, reference.Pixels, width, height, textX, textY, textWidth, textHeight);
        Assert.True(fullDiff <= 0.005,
            $"Full-page worker raster differs from the separate pinned Chromium context: {fullDiff:P4} changed pixels; maximum 0.50%.");
        Assert.True(textDiff <= 0.005,
            $"Text-region worker raster differs from the separate pinned Chromium context: {textDiff:P4} changed pixels; maximum 0.50%.");

        if (!string.IsNullOrWhiteSpace(outputDirectory)) return;

        var approvedDirectory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../packages/renderer/fixtures/goldens"));
        var approvedFull = DecodeRgbaPng(await File.ReadAllBytesAsync(Path.Combine(approvedDirectory, fullFileName)));
        var approvedText = DecodeRgbaPng(await File.ReadAllBytesAsync(Path.Combine(approvedDirectory, textFileName)));
        Assert.Equal((width, height), (approvedFull.Width, approvedFull.Height));
        Assert.Equal((textWidth, textHeight), (approvedText.Width, approvedText.Height));
        Assert.True(ChangedPixelRatio(actual.Pixels, approvedFull.Pixels, width, height, 0, 0, width, height) <= 0.005,
            "Worker raster differs from approved immutable full-page golden beyond 0.5% pixels with channel delta above 16/255.");
        Assert.True(ChangedPixelRatio(CropRgba(actual.Pixels, width, textX, textY, textWidth, textHeight),
                approvedText.Pixels, textWidth, textHeight, 0, 0, textWidth, textHeight) <= 0.005,
            "Worker raster differs from approved immutable text-region golden beyond 0.5% pixels with channel delta above 16/255.");
    }

    private static double ChangedPixelRatio(byte[] left, byte[] right, int imageWidth, int imageHeight,
        int cropX, int cropY, int cropWidth, int cropHeight, int channelDelta = 16)
    {
        if (left.Length != right.Length || left.Length != imageWidth * imageHeight * 4) throw new InvalidDataException("reference_png_pixel_length_mismatch");
        var changed = 0;
        for (var y = cropY; y < cropY + cropHeight; y++)
        for (var x = cropX; x < cropX + cropWidth; x++)
        {
            var start = (y * imageWidth + x) * 4;
            if (Enumerable.Range(0, 4).Any(channel => Math.Abs(left[start + channel] - right[start + channel]) > channelDelta)) changed++;
        }
        return changed / (double)(cropWidth * cropHeight);
    }

    private static byte[] CropRgba(byte[] pixels, int imageWidth, int x, int y, int width, int height)
    {
        var crop = new byte[checked(width * height * 4)];
        for (var row = 0; row < height; row++)
            Buffer.BlockCopy(pixels, ((y + row) * imageWidth + x) * 4, crop, row * width * 4, width * 4);
        return crop;
    }

    private static (int Width, int Height, byte[] Pixels) DecodeRgbaPng(byte[] png)
    {
        if (png.Length < 33 || !png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            throw new InvalidDataException("invalid_png_signature");
        var width = checked((int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16, 4)));
        var height = checked((int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20, 4)));
        if (png[24] != 8 || png[25] is not (2 or 6)) throw new InvalidDataException("png_expected_8bit_rgb_or_rgba");
        var channels = png[25] == 6 ? 4 : 3;
        using var compressed = new MemoryStream();
        var offset = 8;
        while (offset + 12 <= png.Length)
        {
            var length = checked((int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset, 4)));
            var kind = Encoding.ASCII.GetString(png, offset + 4, 4);
            if (offset + 12L + length > png.Length) throw new InvalidDataException("invalid_png_chunk_length");
            if (kind == "IDAT") compressed.Write(png, offset + 8, length);
            offset += length + 12;
            if (kind == "IEND") break;
        }
        compressed.Position = 0;
        using var zlib = new ZLibStream(compressed, CompressionMode.Decompress);
        using var decoded = new MemoryStream();
        zlib.CopyTo(decoded);
        var raw = decoded.ToArray();
        var stride = checked(width * channels);
        if (raw.Length != checked(height * (stride + 1))) throw new InvalidDataException("invalid_png_scanline_data");
        var pixels = new byte[checked(width * height * 4)];
        var previous = new byte[stride];
        var row = new byte[stride];
        for (var y = 0; y < height; y++)
        {
            var rawStart = y * (stride + 1);
            var filter = raw[rawStart];
            for (var i = 0; i < stride; i++)
            {
                var left = i >= channels ? row[i - channels] : 0;
                var above = previous[i];
                var upperLeft = i >= channels ? previous[i - channels] : 0;
                var predictor = filter switch
                {
                    0 => 0,
                    1 => left,
                    2 => above,
                    3 => (left + above) / 2,
                    4 => Paeth(left, above, upperLeft),
                    _ => throw new InvalidDataException("unsupported_png_filter"),
                };
                row[i] = unchecked((byte)(raw[rawStart + 1 + i] + predictor));
            }
            for (var x = 0; x < width; x++)
            {
                var source = x * channels;
                var target = (y * width + x) * 4;
                pixels[target] = row[source];
                pixels[target + 1] = row[source + 1];
                pixels[target + 2] = row[source + 2];
                pixels[target + 3] = channels == 4 ? row[source + 3] : byte.MaxValue;
            }
            (previous, row) = (row, previous);
        }
        return (width, height, pixels);
    }

    private static int Paeth(int left, int above, int upperLeft)
    {
        var estimate = left + above - upperLeft;
        var leftDistance = Math.Abs(estimate - left);
        var aboveDistance = Math.Abs(estimate - above);
        var upperLeftDistance = Math.Abs(estimate - upperLeft);
        return leftDistance <= aboveDistance && leftDistance <= upperLeftDistance ? left
            : aboveDistance <= upperLeftDistance ? above : upperLeft;
    }

    [RendererBrowserFact]
    public async Task CapturesPngJpegAndSinglePagePdfWithInspectedDimensions()
    {
        using var design = JsonDocument.Parse("""
        {
          "schemaVersion": 1,
          "page": { "width": 96, "height": 96, "unit": "px", "background": { "kind": "transparent" } },
          "elements": [
            { "kind": "text", "id": "10000000-0000-4000-a000-000000000001", "name": "Mixed text", "visible": true, "locked": false, "opacity": 1, "width": 96, "height": 48, "transform": [1,0,0,1,0,0], "segments": [{ "kind": "literal", "text": "سلام · DOC-001" }], "fontId": "vazirmatn", "fontSize": 16, "fontWeight": 700, "color": "#173c43", "alignment": "center", "direction": "auto", "lineHeight": 1.2, "wrap": "word", "overflow": "clip" }
          ],
          "variables": [],
          "guides": []
        }
        """);
        var capture = new WorkerRenderCapture();
        var common = new RenderCaptureRequest(design.RootElement, new Dictionary<string, string>(),
            new Dictionary<string, OwnedRenderAsset>(), RenderOutputFormat.Png, 150, MaxOutputMegapixels: 25);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => capture.CaptureAsync(common with { TimeoutMilliseconds = 31_000 }));

        var png = await capture.CaptureAsync(common);
        var jpeg = await capture.CaptureAsync(common with { Format = RenderOutputFormat.Jpeg });
        var pdf = await capture.CaptureAsync(common with { Format = RenderOutputFormat.Pdf });

        Assert.Equal((150, 150), (png.PixelWidth, png.PixelHeight));
        Assert.Equal("image/png", png.MediaType);
        Assert.Equal(0, png.BlockedRequestCount);
        Assert.Equal((150, 150), (jpeg.PixelWidth, jpeg.PixelHeight));
        Assert.Equal("image/jpeg", jpeg.MediaType);
        Assert.Equal(1, pdf.PdfPageCount);
        Assert.Equal("application/pdf", pdf.MediaType);
        Assert.InRange(Math.Abs(pdf.PhysicalWidthMm!.Value - 25.4), 0, 0.1);
        Assert.InRange(Math.Abs(pdf.PhysicalHeightMm!.Value - 25.4), 0, 0.1);
        var extractedText = await ExtractPdfTextAsync(pdf.Bytes);
        Assert.Contains("DOC-", extractedText, StringComparison.Ordinal);
        Assert.Contains("001", extractedText, StringComparison.Ordinal);
        Assert.Contains("س", extractedText, StringComparison.Ordinal);

        var outputRoot = Path.Combine(Path.GetTempPath(), $"docresa-render-tests-{Guid.NewGuid():N}");
        try
        {
            await Assert.ThrowsAsync<ArgumentException>(() => capture.CaptureToFileAsync(common, outputRoot, "../outside.png"));
            await Assert.ThrowsAsync<InvalidDataException>(() => capture.CaptureToFileAsync(common with { MaxOutputBytes = 1 }, outputRoot, "bounded.png"));
            Assert.False(File.Exists(Path.Combine(outputRoot, "bounded.png")));
            var file = await capture.CaptureToFileAsync(common, outputRoot, "bounded.png");
            Assert.Equal("image/png", file.MediaType);
            Assert.Equal((150, 150), (file.PixelWidth, file.PixelHeight));
            Assert.True(new FileInfo(file.Path).Length <= common.MaxOutputBytes);
            Assert.True(await capture.VerifyNetworkIsolationAsync(), "An external canary request must be aborted.");
            Assert.True(await capture.VerifyBrowserTimeoutAsync(), "A missing render target must time out within the configured deadline.");
        }
        finally
        {
            if (Directory.Exists(outputRoot)) Directory.Delete(outputRoot, recursive: true);
        }
    }

    private static async Task<string> ExtractPdfTextAsync(byte[] bytes)
    {
        var path = Path.Combine(Path.GetTempPath(), $"docresa-selectable-{Guid.NewGuid():N}.pdf");
        try
        {
            await File.WriteAllBytesAsync(path, bytes);
            var start = new ProcessStartInfo("pdftotext")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                UseShellExecute = false,
            };
            start.ArgumentList.Add("-enc");
            start.ArgumentList.Add("UTF-8");
            start.ArgumentList.Add("-layout");
            start.ArgumentList.Add(path);
            start.ArgumentList.Add("-");
            using var process = Process.Start(start) ?? throw new InvalidOperationException("pdftotext_start_failed");
            var output = await process.StandardOutput.ReadToEndAsync();
            var error = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            if (process.ExitCode != 0) throw new InvalidOperationException($"pdftotext_failed:{error}");
            return output;
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}

public sealed class RendererBrowserFactAttribute : FactAttribute
{
    public RendererBrowserFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("DOCRESA_RUN_RENDER_TESTS") != "1")
            Skip = "Set DOCRESA_RUN_RENDER_TESTS=1 after installing the pinned Playwright Chromium and pdfinfo runtime prerequisites.";
    }
}
