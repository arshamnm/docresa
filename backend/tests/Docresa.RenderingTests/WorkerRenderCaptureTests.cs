using System.Diagnostics;
using System.Text.Json;
using Docresa.Worker.Rendering;
using Microsoft.Playwright;
using Xunit;

namespace Docresa.RenderingTests;

public sealed class WorkerRenderCaptureTests
{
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
                UseShellExecute = false,
            };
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
