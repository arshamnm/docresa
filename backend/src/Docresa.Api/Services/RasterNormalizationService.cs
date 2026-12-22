using System.Diagnostics;
using System.Text.Json;
using Docresa.Api.Infrastructure;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Storage;

namespace Docresa.Api.Services;

public sealed record NormalizedRaster(PrivateFileKey StagedKey, int Width, int Height, long Bytes);

public sealed class RasterNormalizationService(
    IPrivateFileStore files,
    DocresaOptions options,
    IHostEnvironment environment,
    ILogger<RasterNormalizationService> logger)
{
    public async Task<NormalizedRaster> NormalizeAsync(Stream source, Guid ownerId, Guid assetId, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsLinux())
            throw new DocresaApiException(StatusCodes.Status503ServiceUnavailable, "image_processor_unavailable", "پردازش تصویر در دسترس نیست.");
        var maximumBytes = checked((long)options.Limits.ImageUploadMiB * 1024 * 1024);
        var process = new Process();
        try
        {
            process.StartInfo = CreateStartInfo(maximumBytes);
            if (!process.Start()) throw new InvalidOperationException("Raster importer did not start.");
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            throw new DocresaApiException(StatusCodes.Status503ServiceUnavailable, "image_processor_unavailable", "پردازش تصویر در دسترس نیست.");
        }

        using (process)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            PrivateFileKey? staged = null;
            var successful = false;
            try
            {
                var stderrTask = process.StandardError.ReadToEndAsync(timeout.Token);
                await source.CopyToAsync(process.StandardInput.BaseStream, timeout.Token);
                await process.StandardInput.BaseStream.FlushAsync(timeout.Token);
                process.StandardInput.Close();
                staged = await files.StageAsync(process.StandardOutput.BaseStream, PrivateStorageArea.Staging,
                    ownerId, assetId, maximumBytes, timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                var diagnostic = await stderrTask;
                if (process.ExitCode != 0)
                {
                    var safeDiagnostic = SafeDiagnostic(diagnostic, process.ExitCode);
                    logger.LogWarning("Isolated raster importer rejected an image: {Diagnostic}", safeDiagnostic);
                    throw new DocresaApiException(StatusCodes.Status422UnprocessableEntity, "invalid_image", "تصویر معتبر یا پشتیبانی‌شده نیست.", diagnostic: safeDiagnostic);
                }
                using var metadata = JsonDocument.Parse(diagnostic);
                var root = metadata.RootElement;
                var width = root.GetProperty("width").GetInt32();
                var height = root.GetProperty("height").GetInt32();
                var bytes = root.GetProperty("outputBytes").GetInt64();
                if (width < 1 || height < 1 || bytes < 1 || bytes != await files.GetSizeAsync(staged.Value, cancellationToken)
                    || checked((long)width * height) > options.Limits.MaxImageMegapixels * 1_000_000L)
                    throw new JsonException("Image metadata exceeds its configured limits.");
                successful = true;
                return new NormalizedRaster(staged.Value, width, height, bytes);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                TryKill(process);
                throw new DocresaApiException(StatusCodes.Status422UnprocessableEntity, "image_processing_timeout", "پردازش تصویر بیش از زمان مجاز طول کشید.");
            }
            catch (Exception exception) when (exception is JsonException or InvalidDataException)
            {
                throw new DocresaApiException(StatusCodes.Status422UnprocessableEntity, "invalid_image", "تصویر معتبر یا پشتیبانی‌شده نیست.");
            }
            finally
            {
                if (process.HasExited == false) TryKill(process);
                if (staged is not null && !successful)
                    await files.RemoveAsync(staged.Value, CancellationToken.None);
            }
        }
    }

    private ProcessStartInfo CreateStartInfo(long maximumBytes)
    {
        var script = FindScript(environment.ContentRootPath);
        // Node 24 reserves a multi-gigabyte V8 virtual-memory table even with a small heap cap.
        // Keep that reservation possible while bounding the actual V8 heap and decoded raster dimensions separately.
        var memoryBytes = checked(Math.Max(8_192L, options.Limits.MaxDecodedImportMiB * 2L) * 1024 * 1024);
        var start = new ProcessStartInfo
        {
            FileName = "prlimit",
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        start.ArgumentList.Add($"--as={memoryBytes}");
        start.ArgumentList.Add("--cpu=15");
        start.ArgumentList.Add("--");
        start.ArgumentList.Add("node");
        start.ArgumentList.Add("--max-old-space-size=128");
        start.ArgumentList.Add(script);
        start.ArgumentList.Add(checked((options.Limits.MaxImageMegapixels * 1_000_000L)).ToString(System.Globalization.CultureInfo.InvariantCulture));
        start.ArgumentList.Add(maximumBytes.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return start;
    }

    private static void TryKill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }

    private static string SafeDiagnostic(string diagnostic, int exitCode)
    {
        var value = diagnostic;
        try
        {
            using var json = JsonDocument.Parse(diagnostic);
            if (json.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
                value = error.GetString() ?? "decode_failed";
        }
        catch (JsonException) { }
        var safeValue = new string(value.Where(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-').Take(80).ToArray());
        if (safeValue.Length == 0)
        {
            safeValue = "no_diagnostic";
        }
        return $"exit_{exitCode}_{safeValue}";
    }

    private static string FindScript(string contentRoot)
    {
        var roots = new[] { contentRoot, Directory.GetCurrentDirectory(), AppContext.BaseDirectory };
        foreach (var root in roots)
        {
            var current = Path.GetFullPath(root);
            for (var depth = 0; depth < 8; depth++)
            {
                var candidate = Path.Combine(current, "packages", "design-importer", "src", "normalize-raster.mjs");
                if (File.Exists(candidate)) return candidate;
                var parent = Directory.GetParent(current)?.FullName;
                if (parent is null || parent == current) break;
                current = parent;
            }
        }
        throw new InvalidOperationException("The design importer CLI is missing from the application deployment.");
    }
}
