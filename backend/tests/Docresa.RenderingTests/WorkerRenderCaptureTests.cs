using System.Text;
using System.Text.Json;
using Docresa.Worker.Rendering;
using Xunit;

namespace Docresa.RenderingTests;

public sealed class WorkerRenderCaptureTests
{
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

            using var networkDocument = JsonDocument.Parse("""
            { "schemaVersion":1,"page":{"width":96,"height":96,"unit":"px","background":{"kind":"transparent"}},"elements":[{"kind":"image","id":"10000000-0000-4000-a000-000000000003","name":"External reference probe","visible":true,"locked":false,"opacity":1,"width":1,"height":1,"transform":[1,0,0,1,0,0],"assetId":"external-svg","fit":"stretch"}],"variables":[],"guides":[] }
            """);
            var externalSvg = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1\" height=\"1\"><image href=\"https://network-canary.invalid/pixel.png\" width=\"1\" height=\"1\"/></svg>");
            var networkRequest = common with
            {
                Document = networkDocument.RootElement,
                OwnedAssets = new Dictionary<string, OwnedRenderAsset> { ["external-svg"] = new("image/svg+xml", externalSvg) },
            };
            try
            {
                var probe = await capture.CaptureAsync(networkRequest);
                Assert.True(probe.BlockedRequestCount > 0, "The external SVG reference must be intercepted and denied.");
            }
            catch (InvalidDataException exception) when (exception.Message == "renderer_external_request_blocked")
            {
                // A denied nested SVG request can make Chromium report the owned image as not ready.
            }
        }
        finally
        {
            if (Directory.Exists(outputRoot)) Directory.Delete(outputRoot, recursive: true);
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
