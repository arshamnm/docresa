using System.Diagnostics;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using System.Text;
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

    private static (int Width, int Height, byte[] Pixels) DecodeRgbaPng(byte[] png)
    {
        if (png.Length < 33 || !png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            throw new InvalidDataException("invalid_png_signature");
        var width = checked((int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16, 4)));
        var height = checked((int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20, 4)));
        if (png[24] != 8 || png[25] != 6) throw new InvalidDataException("png_expected_8bit_rgba");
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
        var stride = checked(width * 4);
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
                var left = i >= 4 ? row[i - 4] : 0;
                var above = previous[i];
                var upperLeft = i >= 4 ? previous[i - 4] : 0;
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
            Buffer.BlockCopy(row, 0, pixels, y * stride, stride);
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
