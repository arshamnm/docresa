using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Microsoft.Extensions.Logging;

namespace Docresa.Worker.Rendering;

public enum RenderOutputFormat
{
    Pdf,
    Png,
    Jpeg
}

public sealed record OwnedRenderAsset(string MediaType, byte[] Bytes);

public sealed record RenderCaptureRequest(
    JsonElement Document,
    IReadOnlyDictionary<string, string> ResolvedValues,
    IReadOnlyDictionary<string, OwnedRenderAsset> OwnedAssets,
    RenderOutputFormat Format,
    int Dpi,
    string JpegBackground = "#ffffff",
    int MaxOutputMegapixels = 25,
    long MaxOutputBytes = 64 * 1024 * 1024,
    int TimeoutMilliseconds = 30_000);

public sealed record RenderCaptureResult(
    byte[] Bytes,
    RenderOutputFormat Format,
    int? PixelWidth,
    int? PixelHeight,
    double? PhysicalWidthMm,
    double? PhysicalHeightMm,
    int? PdfPageCount,
    string MediaType,
    int BlockedRequestCount = 0);

public sealed record RenderCaptureFileResult(string Path, RenderOutputFormat Format, int? PixelWidth, int? PixelHeight,
    double? PhysicalWidthMm, double? PhysicalHeightMm, int? PdfPageCount, string MediaType);

/// <summary>One-item browser capture spike. It accepts schema-validated data and owner-resolved assets.</summary>
public sealed class WorkerRenderCapture
{
    public const string RendererReleaseId = "renderer-v1";
    public const string FontReleaseId = "docresa-fonts-1";
    private const string RendererOrigin = "https://renderer.invalid/";
    private const int CaptureTimeoutMilliseconds = 30_000;
    private static readonly Regex PdfPagesPattern = new("^Pages:\\s+(\\d+)$", RegexOptions.Multiline | RegexOptions.CultureInvariant);
    private static readonly Regex PdfMediaBoxPattern = new("^MediaBox:\\s+([-0-9.]+)\\s+([-0-9.]+)\\s+([-0-9.]+)\\s+([-0-9.]+)", RegexOptions.Multiline | RegexOptions.CultureInvariant);
    private static readonly Regex PdfMediaBoxObjectPattern = new("(/MediaBox\\s*\\[\\s*)([-+0-9.]+)\\s+([-+0-9.]+)\\s+([-+0-9.]+)\\s+([-+0-9.]+)(\\s*\\])", RegexOptions.CultureInvariant);
    private readonly string _rendererBundlePath;
    private readonly string _fontRoot;
    private readonly string _pdfInfoExecutable;
    private readonly bool _chromiumSandbox;
    private readonly ILogger<WorkerRenderCapture>? _logger;

    private void Diagnostic(string message)
    {
        if (string.Equals(Environment.GetEnvironmentVariable("DOCRESA_RENDER_DIAGNOSTICS"), "true", StringComparison.OrdinalIgnoreCase))
        {
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "docresa-render-diagnostics.log"),
                $"{DateTimeOffset.UtcNow:O} {message}{Environment.NewLine}");
            _logger?.LogWarning("render-diagnostic: {Message}", message);
        }
    }

    public WorkerRenderCapture(string? assetRoot = null, string pdfInfoExecutable = "pdfinfo", bool chromiumSandbox = true,
        ILogger<WorkerRenderCapture>? logger = null)
    {
        var root = assetRoot ?? Path.Combine(AppContext.BaseDirectory, "rendering");
        _rendererBundlePath = Path.Combine(root, "renderer.iife.js");
        _fontRoot = Path.Combine(root, "fonts");
        _pdfInfoExecutable = pdfInfoExecutable;
        _chromiumSandbox = chromiumSandbox;
        _logger = logger;
    }

    public string CheckGenerationReadiness(string? browserRootOverride = null, string? sandboxPathOverride = null)
    {
        if (!File.Exists(_rendererBundlePath)) return "renderer_missing";
        var manifestPath = Path.Combine(_fontRoot, "manifest.json");
        if (!File.Exists(manifestPath)) return "font_manifest_missing";
        try
        {
            using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
            if (!manifest.RootElement.TryGetProperty("releaseId", out var release)
                || release.GetString() != FontReleaseId) return "font_release_unsupported";
            var fonts = ReadFonts(manifest.RootElement);
            if (!fonts.Any(font => font.Id == "vazirmatn") || !fonts.Any(font => font.Id == "noto-sans")
                || fonts.Any(font => !File.Exists(Path.Combine(_fontRoot, font.File)))) return "font_files_missing";
            var browserRoot = browserRootOverride ?? Environment.GetEnvironmentVariable("PLAYWRIGHT_BROWSERS_PATH");
            if (!string.IsNullOrWhiteSpace(browserRoot)
                && (!Directory.Exists(browserRoot) || !Directory.EnumerateDirectories(browserRoot, "chromium-*").Any()))
                return "chromium_missing";
            var sandboxPath = sandboxPathOverride ?? Environment.GetEnvironmentVariable("CHROME_DEVEL_SANDBOX");
            if (!string.IsNullOrWhiteSpace(sandboxPath) && !File.Exists(sandboxPath)) return "chromium_sandbox_missing";
            return "healthy";
        }
        catch (Exception exception) when (exception is IOException or JsonException or InvalidOperationException)
        {
            return "font_manifest_invalid";
        }
    }

    public async Task<RenderCaptureResult> CaptureAsync(RenderCaptureRequest request, CancellationToken cancellationToken = default)
    {
        Diagnostic("capture request entered WorkerRenderCapture.CaptureAsync");
        ValidateRequest(request);
        Diagnostic("capture request validated");
        if (!File.Exists(_rendererBundlePath)) throw new FileNotFoundException("Renderer bundle is missing. Build packages/renderer first.", _rendererBundlePath);
        Diagnostic("renderer bundle exists");
        var manifestPath = Path.Combine(_fontRoot, "manifest.json");
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(manifestPath, cancellationToken));
        Diagnostic("font manifest loaded");
        var fontFiles = ReadFonts(manifest.RootElement);
        Diagnostic($"font manifest parsed with {fontFiles.Count} files");
        var document = request.Document;
        var page = document.GetProperty("page");
        var widthCssPx = PagePixels(page.GetProperty("width").GetDouble(), page.GetProperty("unit").GetString()!);
        var heightCssPx = PagePixels(page.GetProperty("height").GetDouble(), page.GetProperty("unit").GetString()!);
        Diagnostic($"page dimensions resolved to {widthCssPx}x{heightCssPx} CSS pixels");
        var (widthPx, heightPx) = RasterDimensions(widthCssPx, heightCssPx, request.Dpi);
        var outputMegapixels = (long)widthPx * heightPx / 1_000_000d;
        if (request.Format is not RenderOutputFormat.Pdf && outputMegapixels > request.MaxOutputMegapixels)
            throw new InvalidOperationException("output_pixel_limit_exceeded");
        Diagnostic($"raster dimensions resolved to {widthPx}x{heightPx} pixels");

        Diagnostic($"starting Playwright for {request.Format} capture");
        _logger?.LogInformation("Starting Playwright for {Format} capture.", request.Format);
        using var playwright = await Playwright.CreateAsync();
        Diagnostic($"Playwright ready for {request.Format} capture");
        _logger?.LogInformation("Launching Chromium with sandbox {ChromiumSandbox} for {Format} capture.", _chromiumSandbox, request.Format);
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true,
            ChromiumSandbox = _chromiumSandbox,
            Timeout = request.TimeoutMilliseconds,
        });
        Diagnostic($"Chromium launched for {request.Format} capture");
        _logger?.LogInformation("Chromium launched for {Format} capture.", request.Format);
        var isPdf = request.Format is RenderOutputFormat.Pdf;
        await using var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize
            {
                Width = isPdf ? (int)Math.Ceiling(widthCssPx) : widthPx,
                Height = isPdf ? (int)Math.Ceiling(heightCssPx) : heightPx,
            },
            DeviceScaleFactor = 1,
            AcceptDownloads = false,
            ServiceWorkers = ServiceWorkerPolicy.Block,
        });
        var blockedRequests = 0;
        await context.RouteAsync("**/*", async route =>
        {
            if (string.Equals(route.Request.Url, RendererOrigin, StringComparison.Ordinal))
            {
                await route.FulfillAsync(new RouteFulfillOptions
                {
                    Status = 200,
                    ContentType = "text/html; charset=utf-8",
                    Body = "<!doctype html><html><head><meta charset=\"utf-8\"></head><body><main id=\"render-root\"></main></body></html>",
                });
                return;
            }
            Interlocked.Increment(ref blockedRequests);
            await route.AbortAsync("blockedbyclient");
        });
        var browserPage = await context.NewPageAsync();
        Diagnostic($"Chromium page created for {request.Format} capture");
        _logger?.LogInformation("Chromium page created for {Format} capture.", request.Format);
        browserPage.SetDefaultTimeout(request.TimeoutMilliseconds);
        browserPage.SetDefaultNavigationTimeout(request.TimeoutMilliseconds);
        await browserPage.GotoAsync(RendererOrigin, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        Diagnostic($"renderer page loaded for {request.Format} capture");
        _logger?.LogInformation("Renderer page loaded for {Format} capture.", request.Format);
        await browserPage.AddStyleTagAsync(new PageAddStyleTagOptions
        {
            Content = "html,body,#render-root{box-sizing:border-box;margin:0;padding:0;width:100%;height:100%;overflow:hidden}svg{display:block;width:100%;height:100%}",
        });
        foreach (var font in fontFiles)
        {
            var fontBytes = await File.ReadAllBytesAsync(Path.Combine(_fontRoot, font.File), cancellationToken);
            var data = Convert.ToBase64String(fontBytes);
            await browserPage.AddStyleTagAsync(new PageAddStyleTagOptions
            {
                Content = $"@font-face{{font-family:\"{font.Id}\";src:url(data:font/ttf;base64,{data}) format('truetype');font-weight:100 900;font-style:normal}}",
            });
        }
        await browserPage.AddScriptTagAsync(new PageAddScriptTagOptions { Content = await File.ReadAllTextAsync(_rendererBundlePath, cancellationToken) });
        var supportedFontIds = fontFiles.Select(font => font.Id).ToArray();
        var assetPayload = request.OwnedAssets.ToDictionary(
            pair => pair.Key,
            pair => new
            {
                mediaType = pair.Value.MediaType,
                dataUrl = $"data:{pair.Value.MediaType};base64,{Convert.ToBase64String(pair.Value.Bytes)}",
            });
        var payload = new
        {
            document,
            values = request.ResolvedValues,
            fontIds = supportedFontIds,
            fontCodePointRanges = fontFiles.ToDictionary(font => font.Id, font => font.CodePointRanges),
            assets = assetPayload,
            pageWidthPx = widthCssPx,
            pageHeightPx = heightCssPx,
            rasterWidthPx = widthPx,
            rasterHeightPx = heightPx,
            jpegBackground = request.JpegBackground,
            format = request.Format.ToString().ToLowerInvariant(),
        };
        try
        {
            Diagnostic($"document render started for {request.Format} capture");
            _logger?.LogInformation("Rendering document in Chromium for {Format} capture.", request.Format);
            await browserPage.EvaluateAsync("async payload => { const resolver={resolve: async id => { const asset=payload.assets[id]; if (!asset) throw new Error('asset_not_found'); return asset; }}; const result=await window.DocresaRenderer.renderDocument(payload.document,payload.values,{supportedFontIds:new Set(payload.fontIds),fontCodePointRanges:payload.fontCodePointRanges,assets:resolver}); const host=document.getElementById('render-root'); const renderWidth=payload.format==='pdf'?payload.pageWidthPx:payload.rasterWidthPx; const renderHeight=payload.format==='pdf'?payload.pageHeightPx:payload.rasterHeightPx; host.replaceChildren(result.svg); host.style.width=`${renderWidth}px`; host.style.height=`${renderHeight}px`; document.body.style.width=`${renderWidth}px`; document.body.style.height=`${renderHeight}px`; document.body.style.background=payload.format==='jpeg'?payload.jpegBackground:'transparent'; await document.fonts.ready; for (const fontId of payload.fontIds) await document.fonts.load(`16px \"${fontId}\"`); for (const image of host.querySelectorAll('image')) { const probe=new Image(); probe.src=image.href.baseVal; await probe.decode(); if (probe.naturalWidth===0 || probe.naturalHeight===0) throw new Error('asset_image_decode_failed'); } await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))); if (document.fonts.status !== 'loaded') throw new Error('renderer_not_ready'); for (const block of host.querySelectorAll('[data-overflow-policy=error]')) if (block.scrollWidth > block.clientWidth || block.scrollHeight > block.clientHeight) throw new Error('text_overflow'); return true; }", payload);
            Diagnostic($"document rendered for {request.Format} capture");
            _logger?.LogInformation("Document rendered in Chromium for {Format} capture.", request.Format);
        }
        catch (PlaywrightException exception) when (blockedRequests > 0)
        {
            throw new InvalidDataException("renderer_external_request_blocked", exception);
        }

        byte[] bytes;
        if (request.Format == RenderOutputFormat.Pdf)
        {
            await browserPage.EmulateMediaAsync(new PageEmulateMediaOptions { Media = Media.Print });
            var widthMm = widthCssPx * 25.4 / 96;
            var heightMm = heightCssPx * 25.4 / 96;
            await browserPage.AddStyleTagAsync(new PageAddStyleTagOptions
            {
                Content = $"@page{{size:{widthMm.ToString("0.########", CultureInfo.InvariantCulture)}mm {heightMm.ToString("0.########", CultureInfo.InvariantCulture)}mm;margin:0}}",
            });
            bytes = await browserPage.PdfAsync(new PagePdfOptions
            {
                Width = $"{widthMm.ToString("0.########", CultureInfo.InvariantCulture)}mm",
                Height = $"{heightMm.ToString("0.########", CultureInfo.InvariantCulture)}mm",
                PreferCSSPageSize = true,
                PrintBackground = true,
                Margin = new Margin { Top = "0mm", Right = "0mm", Bottom = "0mm", Left = "0mm" },
            });
            bytes = SetSinglePageMediaBox(bytes, widthCssPx * 72 / 96, heightCssPx * 72 / 96);
            EnsureOutputBound(bytes, request.MaxOutputBytes);
            var inspection = await InspectPdfAsync(bytes, cancellationToken);
            return new RenderCaptureResult(bytes, request.Format, null, null, inspection.WidthMm, inspection.HeightMm, inspection.PageCount, "application/pdf", blockedRequests);
        }

        bytes = await browserPage.ScreenshotAsync(new PageScreenshotOptions
        {
            Type = request.Format == RenderOutputFormat.Png ? ScreenshotType.Png : ScreenshotType.Jpeg,
            Quality = request.Format == RenderOutputFormat.Jpeg ? 90 : null,
            OmitBackground = request.Format == RenderOutputFormat.Png,
            Scale = ScreenshotScale.Device,
            Clip = new Clip { X = 0, Y = 0, Width = widthPx, Height = heightPx },
            Animations = ScreenshotAnimations.Disabled,
        });
        EnsureOutputBound(bytes, request.MaxOutputBytes);
        var actualSize = request.Format == RenderOutputFormat.Png ? InspectPng(bytes) : InspectJpeg(bytes);
        if (actualSize.Width != widthPx || actualSize.Height != heightPx)
            throw new InvalidDataException($"raster_dimension_mismatch:{actualSize.Width}x{actualSize.Height}:{widthPx}x{heightPx}");
        return new RenderCaptureResult(bytes, request.Format, actualSize.Width, actualSize.Height, null, null, null,
            request.Format == RenderOutputFormat.Png ? "image/png" : "image/jpeg", blockedRequests);
    }

    public async Task<RenderCaptureFileResult> CaptureToFileAsync(
        RenderCaptureRequest request,
        string outputDirectory,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(outputDirectory) || string.IsNullOrWhiteSpace(fileName) || fileName is "." or ".." ||
            fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || fileName.Contains('/') || fileName.Contains('\\'))
            throw new ArgumentException("invalid_output_path");
        var root = Path.GetFullPath(outputDirectory);
        var destination = Path.GetFullPath(Path.Combine(root, fileName));
        if (!destination.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new ArgumentException("output_path_outside_root");

        var capture = await CaptureAsync(request, cancellationToken);
        EnsureOutputBound(capture.Bytes, request.MaxOutputBytes);
        Directory.CreateDirectory(root);
        var temporary = Path.Combine(root, $".docresa-{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024,
                             FileOptions.Asynchronous | FileOptions.WriteThrough))
                await stream.WriteAsync(capture.Bytes, cancellationToken);
            File.Move(temporary, destination, overwrite: false);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }

        return new RenderCaptureFileResult(destination, capture.Format, capture.PixelWidth, capture.PixelHeight,
            capture.PhysicalWidthMm, capture.PhysicalHeightMm, capture.PdfPageCount, capture.MediaType);
    }

    public async Task<bool> VerifyNetworkIsolationAsync()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true,
            ChromiumSandbox = _chromiumSandbox,
            Timeout = CaptureTimeoutMilliseconds,
        });
        await using var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            AcceptDownloads = false,
            ServiceWorkers = ServiceWorkerPolicy.Block,
        });
        var blockedRequests = 0;
        await context.RouteAsync("**/*", async route =>
        {
            if (string.Equals(route.Request.Url, RendererOrigin, StringComparison.Ordinal))
            {
                await route.FulfillAsync(new RouteFulfillOptions
                {
                    Status = 200,
                    ContentType = "text/html; charset=utf-8",
                    Body = "<!doctype html><html><body></body></html>",
                });
                return;
            }
            Interlocked.Increment(ref blockedRequests);
            await route.AbortAsync("blockedbyclient");
        });
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(CaptureTimeoutMilliseconds);
        page.SetDefaultNavigationTimeout(CaptureTimeoutMilliseconds);
        await page.GotoAsync(RendererOrigin, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        var reachedExternalNetwork = await page.EvaluateAsync<bool>("async () => { try { await fetch('https://network-canary.invalid/pixel.png'); return true; } catch { return false; } }");
        return !reachedExternalNetwork && blockedRequests == 1;
    }

    public async Task<bool> VerifyBrowserTimeoutAsync()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true,
            ChromiumSandbox = _chromiumSandbox,
            Timeout = CaptureTimeoutMilliseconds,
        });
        await using var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            ServiceWorkers = ServiceWorkerPolicy.Block,
        });
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(100);
        try
        {
            await page.Locator("#never-rendered").WaitForAsync(new LocatorWaitForOptions { Timeout = 100 });
            return false;
        }
        catch (TimeoutException)
        {
            return true;
        }
    }

    private static void EnsureOutputBound(byte[] bytes, long maxBytes)
    {
        if (bytes.LongLength > maxBytes) throw new InvalidDataException("render_output_byte_limit_exceeded");
    }

    private static void ValidateRequest(RenderCaptureRequest request)
    {
        if (request.Dpi is not (72 or 96 or 150 or 300)) throw new ArgumentOutOfRangeException(nameof(request.Dpi));
        if (request.MaxOutputMegapixels < 1) throw new ArgumentOutOfRangeException(nameof(request.MaxOutputMegapixels));
        if (request.MaxOutputBytes < 1) throw new ArgumentOutOfRangeException(nameof(request.MaxOutputBytes));
        if (request.TimeoutMilliseconds is < 100 or > CaptureTimeoutMilliseconds) throw new ArgumentOutOfRangeException(nameof(request.TimeoutMilliseconds));
        if (!Regex.IsMatch(request.JpegBackground, "^#[0-9a-fA-F]{6}$", RegexOptions.CultureInvariant)) throw new ArgumentException("invalid_jpeg_background");
        foreach (var (assetId, asset) in request.OwnedAssets)
        {
            if (string.IsNullOrWhiteSpace(assetId) || asset.Bytes.Length == 0) throw new ArgumentException("invalid_owned_asset");
            if (asset.MediaType is not ("image/png" or "image/jpeg" or "image/webp" or "image/svg+xml")) throw new ArgumentException("unsupported_asset_type");
        }
    }

    private static double PagePixels(double value, string unit) => unit switch
    {
        "px" => value,
        "mm" => value * 96 / 25.4,
        _ => throw new InvalidDataException("unsupported_page_unit"),
    };

    private static (int Width, int Height) RasterDimensions(double widthCssPx, double heightCssPx, int dpi)
    {
        if (!double.IsFinite(widthCssPx) || !double.IsFinite(heightCssPx) || widthCssPx <= 0 || heightCssPx <= 0)
            throw new InvalidDataException("invalid_page_size");
        return (Math.Max(1, checked((int)Math.Round(widthCssPx * dpi / 96, MidpointRounding.AwayFromZero))),
            Math.Max(1, checked((int)Math.Round(heightCssPx * dpi / 96, MidpointRounding.AwayFromZero))));
    }

    private static List<FontFile> ReadFonts(JsonElement manifest)
    {
        return manifest.GetProperty("fonts").EnumerateArray().Select(font => new FontFile(
            font.GetProperty("id").GetString()!,
            font.GetProperty("file").GetString()!,
            font.GetProperty("codePointRanges").EnumerateArray().Select(range => new[]
            {
                range[0].GetInt32(), range[1].GetInt32(),
            }).ToArray())).ToList();
    }

    private async Task<PdfInspection> InspectPdfAsync(byte[] bytes, CancellationToken cancellationToken)
    {
        var temporaryPath = Path.Combine(Path.GetTempPath(), $"docresa-render-{Guid.NewGuid():N}.pdf");
        try
        {
            await File.WriteAllBytesAsync(temporaryPath, bytes, cancellationToken);
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = _pdfInfoExecutable,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                },
            };
            process.StartInfo.ArgumentList.Add("-box");
            process.StartInfo.ArgumentList.Add(temporaryPath);
            if (!process.Start()) throw new InvalidOperationException("pdfinfo_start_failed");
            var stdout = await process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderr = await process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            if (process.ExitCode != 0) throw new InvalidDataException($"pdfinfo_failed:{stderr.Trim()}");
            var pages = PdfPagesPattern.Match(stdout);
            var mediaBox = PdfMediaBoxPattern.Match(stdout);
            if (!pages.Success || !mediaBox.Success) throw new InvalidDataException("pdfinfo_dimensions_missing");
            var count = int.Parse(pages.Groups[1].Value, CultureInfo.InvariantCulture);
            var leftPoints = double.Parse(mediaBox.Groups[1].Value, CultureInfo.InvariantCulture);
            var bottomPoints = double.Parse(mediaBox.Groups[2].Value, CultureInfo.InvariantCulture);
            var rightPoints = double.Parse(mediaBox.Groups[3].Value, CultureInfo.InvariantCulture);
            var topPoints = double.Parse(mediaBox.Groups[4].Value, CultureInfo.InvariantCulture);
            var widthPoints = rightPoints - leftPoints;
            var heightPoints = topPoints - bottomPoints;
            return new PdfInspection(widthPoints * 25.4 / 72, heightPoints * 25.4 / 72, count);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    private static byte[] SetSinglePageMediaBox(byte[] pdfBytes, double widthPoints, double heightPoints)
    {
        // Chromium quantizes fractional CSS-pixel page sizes. Correct only the page box;
        // content streams, text operators and xref offsets remain byte-for-byte intact.
        var latinPdf = Encoding.Latin1.GetString(pdfBytes);
        var matchCount = 0;
        var corrected = PdfMediaBoxObjectPattern.Replace(latinPdf, match =>
        {
            matchCount++;
            var left = double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            var bottom = double.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
            var replacement = $"{match.Groups[1].Value}{match.Groups[2].Value} {match.Groups[3].Value} " +
                $"{(left + widthPoints).ToString("0.##", CultureInfo.InvariantCulture)} " +
                $"{(bottom + heightPoints).ToString("0.##", CultureInfo.InvariantCulture)}{match.Groups[6].Value}";
            if (replacement.Length > match.Length) throw new InvalidDataException("pdf_page_box_correction_would_shift_offsets");
            return replacement + new string(' ', match.Length - replacement.Length);
        });
        if (matchCount != 1) throw new InvalidDataException($"pdf_single_page_media_box_expected:{matchCount}");
        var output = Encoding.Latin1.GetBytes(corrected);
        if (output.Length != pdfBytes.Length) throw new InvalidDataException("pdf_page_box_correction_changed_file_length");
        return output;
    }

    private static RasterSize InspectPng(byte[] bytes)
    {
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        if (bytes.Length < 24 || !bytes.AsSpan(0, 8).SequenceEqual(signature) || !bytes.AsSpan(12, 4).SequenceEqual("IHDR"u8))
            throw new InvalidDataException("invalid_png_output");
        var width = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16, 4));
        var height = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20, 4));
        return new RasterSize(checked((int)width), checked((int)height));
    }

    private static RasterSize InspectJpeg(byte[] bytes)
    {
        if (bytes.Length < 4 || bytes[0] != 0xff || bytes[1] != 0xd8) throw new InvalidDataException("invalid_jpeg_output");
        var index = 2;
        while (index + 3 < bytes.Length)
        {
            while (index < bytes.Length && bytes[index] != 0xff) index++;
            while (index < bytes.Length && bytes[index] == 0xff) index++;
            if (index >= bytes.Length) break;
            var marker = bytes[index++];
            if (marker is 0xd9 or 0xda) break;
            if (marker is 0x01 or >= 0xd0 and <= 0xd7) continue;
            if (index + 1 >= bytes.Length) break;
            var segmentLength = (bytes[index] << 8) | bytes[index + 1];
            if (segmentLength < 2 || index + segmentLength > bytes.Length) throw new InvalidDataException("malformed_jpeg_segment");
            if (marker is 0xc0 or 0xc1 or 0xc2 or 0xc3 or 0xc5 or 0xc6 or 0xc7 or 0xc9 or 0xca or 0xcb or 0xcd or 0xce or 0xcf)
            {
                if (segmentLength < 7) throw new InvalidDataException("malformed_jpeg_frame");
                var height = (bytes[index + 3] << 8) | bytes[index + 4];
                var width = (bytes[index + 5] << 8) | bytes[index + 6];
                return new RasterSize(width, height);
            }
            index += segmentLength;
        }
        throw new InvalidDataException("jpeg_frame_dimensions_missing");
    }

    private sealed record FontFile(string Id, string File, int[][] CodePointRanges);
    private sealed record RasterSize(int Width, int Height);
    private sealed record PdfInspection(double WidthMm, double HeightMm, int PageCount);
}
