using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Documents;
using Docresa.Infrastructure.Persistence;
using Docresa.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace Docresa.Worker;

/// <summary>Consumes supported design-import sessions; all image normalization runs in the bounded Node child process.</summary>
public sealed class DesignImportQueueService(IServiceScopeFactory scopes, WorkerIdentity identity, DocresaOptions options,
    IPrivateFileStore files, SvgAssetSanitizer svgSanitizer, ILogger<DesignImportQueueService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var database = scope.ServiceProvider.GetRequiredService<DocresaDbContext>();
                var leases = new DesignImportLeaseService(database);
                var lease = await ClaimNextSupportedAsync(leases, stoppingToken);
                if (lease is null)
                {
                    await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(options.Worker.PollSeconds, 1, 30)), stoppingToken);
                    continue;
                }
                await ProcessAsync(database, leases, lease, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception)
            {
                logger.LogError(exception, "Design import worker pass failed.");
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
        }
    }

    private async Task ProcessAsync(DocresaDbContext database, DesignImportLeaseService leases, DesignImportLease lease,
        CancellationToken cancellationToken)
    {
        var promoted = new List<(Guid Id, PrivateFileKey Key, long Bytes)>();
        try
        {
            await RemoveImportAssetsAsync(database, lease.OwnerId, lease.ImportId, cancellationToken);
            await using var source = await files.OpenReadAsync(new PrivateFileKey((await database.Assets.AsNoTracking()
                .Where(asset => asset.OwnerId == lease.OwnerId && asset.Id == lease.SourceAssetId)
                .Select(asset => asset.StorageKey).SingleAsync(cancellationToken))), cancellationToken);
            var maximumArchiveBytes = checked(options.Limits.DesignUploadMiB * 1024 * 1024);
            var sourceBytes = await ReadBoundedAsync(source, maximumArchiveBytes, cancellationToken);
            if (lease.Format == "svg")
            {
                var sanitized = svgSanitizer.Sanitize(sourceBytes, options.Limits.MaxElements, options.Limits.MaxGroupDepth);
                var assetId = Guid.NewGuid();
                await using var vectorStream = new MemoryStream(sanitized.Bytes, writable: false);
                var vectorKey = await files.StageAsync(vectorStream, PrivateStorageArea.Staging, lease.OwnerId, assetId,
                    maximumArchiveBytes, cancellationToken);
                var vectorAsset = (vectorKey, sanitized.Width, sanitized.Height, (long)sanitized.Bytes.Length);
                await PromoteAsync(database, lease.OwnerId, lease.ImportId, assetId, vectorAsset, promoted, cancellationToken, "image/svg+xml");
                var rasterDraft = RasterDocumentDraftBuilder.Build(sanitized.Width, sanitized.Height, assetId, "SVG vector fallback");
                var report = "{\"entries\":[{\"id\":\"svg-vector-fallback\",\"code\":\"svg_sanitized_vector_fallback\",\"severity\":\"warning\",\"result\":\"approximated\",\"message\":\"The document was imported as a sanitized bounded SVG image.\",\"sourcePath\":null,\"affectedElementIds\":[]}]}";
                if (!await CompleteImportAsync(database, leases, lease, rasterDraft.DraftJson, report, cancellationToken))
                    await RemoveAssetsAsync(database, lease.OwnerId, promoted, CancellationToken.None);
                return;
            }
            if (lease.Format == "psd")
            {
                await ImportPsdAsync(database, leases, lease, sourceBytes, promoted, cancellationToken);
                return;
            }
            if (lease.Format is "png" or "jpeg")
            {
                var assetId = Guid.NewGuid();
                var normalized = await NormalizeAsync(sourceBytes, lease.OwnerId, assetId, cancellationToken);
                try
                {
                    await PromoteAsync(database, lease.OwnerId, lease.ImportId, assetId, normalized, promoted, cancellationToken);
                    var rasterResult = RasterDocumentDraftBuilder.Build(normalized.Width, normalized.Height, assetId);
                    if (!await CompleteImportAsync(database, leases, lease, rasterResult.DraftJson, rasterResult.ReportJson, cancellationToken))
                        await RemoveAssetsAsync(database, lease.OwnerId, promoted, cancellationToken);
                }
                catch
                {
                    if (promoted.Count == 0) await files.RemoveAsync(normalized.Key, CancellationToken.None);
                    throw;
                }
                return;
            }
            if (lease.Format != "ora") throw new InvalidDataException("unsupported_import_format");
            var ora = new OraArchiveReader().Read(sourceBytes, maximumArchiveBytes,
                checked(options.Limits.MaxExpandedArchiveMiB * 1024 * 1024), options.Limits.MaxArchiveEntries,
                maximumLayers: options.Limits.MaxElements, maximumDepth: options.Limits.MaxGroupDepth,
                maximumDecodedBytes: checked((long)options.Limits.MaxDecodedImportMiB * 1024 * 1024));

            var assetIds = new Dictionary<byte[], Guid>();
            foreach (var layer in Flatten(ora.Layers))
            {
                if (!await leases.RenewAsync(lease.ImportId, lease.LeaseToken, TimeSpan.FromMinutes(10), cancellationToken))
                    throw new InvalidOperationException("Import lease was lost.");
                var assetId = Guid.NewGuid();
                var normalized = await NormalizeAsync(layer.PngBytes!, lease.OwnerId, assetId, cancellationToken);
                await PromoteAsync(database, lease.OwnerId, lease.ImportId, assetId, normalized, promoted, cancellationToken);
                assetIds[layer.PngBytes!] = assetId;
            }
            var result = OraDocumentDraftBuilder.Build(ora, png => assetIds[ png ]);
            if (!await CompleteImportAsync(database, leases, lease, result.DraftJson, result.ReportJson, cancellationToken))
                await RemoveAssetsAsync(database, lease.OwnerId, promoted, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            await RemoveAssetsAsync(database, lease.OwnerId, promoted, CancellationToken.None);
            throw;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await RemoveAssetsAsync(database, lease.OwnerId, promoted, cancellationToken);
            var code = exception is SvgTextRequiresOutlineException ? "svg_text_requires_outline"
                : exception.Message == "import_storage_quota_exceeded" ? "storage_quota_exceeded"
                : lease.Format == "ora" ? "invalid_ora" : lease.Format == "psd" ? "invalid_psd" : "invalid_image";
            var reportCode = code;
            await leases.CompleteAsync(lease.ImportId, lease.LeaseToken, null,
                $"{{\"entries\":[{{\"id\":\"import-blocked\",\"code\":\"{reportCode}\",\"severity\":\"blocking\",\"result\":\"rejected\",\"message\":\"The source file could not be imported within the supported limits.\",\"sourcePath\":null,\"affectedElementIds\":[]}}]}}",
                code, cancellationToken);
            logger.LogWarning("Design import {ImportId} failed with {Code}.", lease.ImportId, code);
        }
    }

    private async Task ImportPsdAsync(DocresaDbContext database, DesignImportLeaseService leases, DesignImportLease lease,
        byte[] sourceBytes, List<(Guid Id, PrivateFileKey Key, long Bytes)> promoted, CancellationToken cancellationToken)
    {
        var temporary = Directory.CreateTempSubdirectory("docresa-psd-");
        var outputDirectory = Path.Combine(temporary.FullName, "layers");
        using var process = new Process { StartInfo = CreatePsdStartInfo(outputDirectory) };
        var started = false;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        try
        {
            if (!process.Start()) throw new InvalidOperationException("PSD importer did not start.");
            started = true;
            var outputTask = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var errorTask = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.StandardInput.BaseStream.WriteAsync(sourceBytes, timeout.Token);
            process.StandardInput.Close();
            await process.WaitForExitAsync(timeout.Token);
            var manifestText = await outputTask;
            _ = await errorTask;
            if (process.ExitCode != 0) throw new InvalidDataException("invalid_psd");
            using var manifest = JsonDocument.Parse(manifestText);
            var assetIds = new Dictionary<string, Guid>(StringComparer.Ordinal);
            foreach (var fileName in EnumeratePsdRasterFiles(manifest.RootElement.GetProperty("layers")))
            {
                if (!await leases.RenewAsync(lease.ImportId, lease.LeaseToken, TimeSpan.FromMinutes(10), timeout.Token))
                    throw new InvalidOperationException("Import lease was lost.");
                var path = Path.GetFullPath(Path.Combine(outputDirectory, fileName));
                if (!path.StartsWith(outputDirectory + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(path))
                    throw new InvalidDataException("PSD importer output path is invalid.");
                var assetId = Guid.NewGuid();
                var normalized = await NormalizeAsync(await File.ReadAllBytesAsync(path, timeout.Token), lease.OwnerId, assetId, timeout.Token);
                await PromoteAsync(database, lease.OwnerId, lease.ImportId, assetId, normalized, promoted, timeout.Token);
                assetIds.Add(fileName, assetId);
            }
            var result = PsdDocumentDraftBuilder.Build(manifest.RootElement,
                fileName => assetIds.GetValueOrDefault(fileName));
            if (!await CompleteImportAsync(database, leases, lease, result.DraftJson, result.ReportJson, timeout.Token))
                await RemoveAssetsAsync(database, lease.OwnerId, promoted, CancellationToken.None);
        }
        catch
        {
            if (started && !process.HasExited) process.Kill(entireProcessTree: true);
            throw;
        }
        finally
        {
            try { Directory.Delete(temporary.FullName, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private ProcessStartInfo CreatePsdStartInfo(string outputDirectory)
    {
        var script = FindPsdScript();
        var memory = checked((long)Math.Max(8192, options.Limits.MaxDecodedImportMiB * 2) * 1024 * 1024);
        var start = new ProcessStartInfo { FileName = "prlimit", UseShellExecute = false, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        start.ArgumentList.Add($"--as={memory}"); start.ArgumentList.Add("--cpu=90"); start.ArgumentList.Add("--");
        start.ArgumentList.Add("node"); start.ArgumentList.Add("--max-old-space-size=256"); start.ArgumentList.Add(script);
        start.ArgumentList.Add(checked(options.Limits.DesignUploadMiB * 1024 * 1024).ToString(System.Globalization.CultureInfo.InvariantCulture));
        start.ArgumentList.Add(checked(options.Limits.MaxDecodedImportMiB * 1024 * 1024).ToString(System.Globalization.CultureInfo.InvariantCulture));
        start.ArgumentList.Add(outputDirectory);
        return start;
    }

    private static IEnumerable<string> EnumeratePsdRasterFiles(JsonElement layers)
    {
        foreach (var layer in layers.EnumerateArray())
        {
            if (layer.GetProperty("kind").GetString() == "group")
            {
                foreach (var nested in EnumeratePsdRasterFiles(layer.GetProperty("children"))) yield return nested;
            }
            else if (layer.GetProperty("kind").GetString() == "raster")
                yield return layer.GetProperty("fileName").GetString() ?? throw new InvalidDataException("PSD raster output has no file name.");
        }
    }

    private static string FindPsdScript()
    {
        var current = Path.GetFullPath(Directory.GetCurrentDirectory());
        for (var i = 0; i < 8; i++)
        {
            var candidate = Path.Combine(current, "packages", "design-importer", "src", "import-psd.mjs");
            if (File.Exists(candidate)) return candidate;
            current = Directory.GetParent(current)?.FullName ?? current;
        }
        throw new FileNotFoundException("Design importer PSD decoder is missing.");
    }

    private async Task<bool> CompleteImportAsync(DocresaDbContext database, DesignImportLeaseService leases,
        DesignImportLease lease, string draftJson, string reportJson, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        if (!await leases.CompleteAsync(lease.ImportId, lease.LeaseToken, draftJson, reportJson, null, cancellationToken))
            return false;
        await database.Assets.Where(asset => asset.OwnerId == lease.OwnerId && asset.DesignImportId == lease.ImportId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(asset => asset.DesignImportId, (Guid?)null)
                .SetProperty(asset => asset.State, "ready"), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task RemoveImportAssetsAsync(DocresaDbContext database, Guid ownerId, Guid importId,
        CancellationToken cancellationToken)
    {
        var assets = await database.Assets.AsNoTracking()
            .Where(asset => asset.OwnerId == ownerId && asset.DesignImportId == importId)
            .Select(asset => new { asset.Id, asset.StorageKey, asset.ByteSize }).ToListAsync(cancellationToken);
        if (assets.Count == 0) return;
        await RemoveAssetsAsync(database, ownerId,
            assets.Select(asset => (asset.Id, new PrivateFileKey(asset.StorageKey), asset.ByteSize)).ToArray(), cancellationToken);
    }

    private async Task<DesignImportLease?> ClaimNextSupportedAsync(DesignImportLeaseService leases, CancellationToken cancellationToken)
    {
        foreach (var format in new[] { "ora", "png", "jpeg", "svg", "psd" })
        {
            var lease = await leases.ClaimNextAsync(identity.WorkerId, TimeSpan.FromMinutes(10), cancellationToken, format);
            if (lease is not null) return lease;
        }
        return null;
    }

    private static async Task<byte[]> ReadBoundedAsync(Stream source, int maximumBytes, CancellationToken cancellationToken)
    {
        using var output = new MemoryStream();
        var buffer = new byte[64 * 1024];
        while (true)
        {
            var read = await source.ReadAsync(buffer, cancellationToken);
            if (read == 0) return output.ToArray();
            if (output.Length + read > maximumBytes) throw new InvalidDataException("import_source_too_large");
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
    }

    private async Task PromoteAsync(DocresaDbContext database, Guid ownerId, Guid importId, Guid assetId,
        (PrivateFileKey Key, int Width, int Height, long Bytes) normalized,
        List<(Guid Id, PrivateFileKey Key, long Bytes)> promoted, CancellationToken cancellationToken,
        string mediaType = "image/png")
    {
        PrivateFileKey? promotedKey = null;
        try
        {
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            var usage = await database.UserStorageUsages.FromSqlInterpolated($"SELECT * FROM \"UserStorageUsage\" WHERE \"OwnerId\" = {ownerId} FOR UPDATE").SingleAsync(cancellationToken);
            var maximumStored = checked((long)options.Limits.MaxStoredBytesPerUserMiB * 1024 * 1024);
            if (checked(usage.UsedBytes + usage.ReservedBytes + normalized.Bytes) > maximumStored)
                throw new InvalidDataException("import_storage_quota_exceeded");
            promotedKey = await files.PromoteAsync(normalized.Key, PrivateStorageArea.Assets, cancellationToken);
            database.Assets.Add(new Asset { Id = assetId, OwnerId = ownerId, DesignImportId = importId, StorageKey = promotedKey.Value.Value,
                MediaType = mediaType, ByteSize = normalized.Bytes, Checksum = await ChecksumAsync(promotedKey.Value, cancellationToken),
                Width = normalized.Width, Height = normalized.Height, State = "staging", CreatedAt = DateTimeOffset.UtcNow });
            usage.UsedBytes += normalized.Bytes; usage.Version++; usage.UpdatedAt = DateTimeOffset.UtcNow;
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            promoted.Add((assetId, promotedKey.Value, normalized.Bytes));
        }
        catch
        {
            await files.RemoveAsync(promotedKey ?? normalized.Key, CancellationToken.None);
            throw;
        }
    }

    private async Task<(PrivateFileKey Key, int Width, int Height, long Bytes)> NormalizeAsync(byte[] png, Guid ownerId,
        Guid assetId, CancellationToken cancellationToken)
    {
        var process = new Process();
        process.StartInfo = CreateNormalizerStartInfo();
        if (!process.Start()) throw new InvalidOperationException("Raster normalizer did not start.");
        using (process)
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(25));
            PrivateFileKey? key = null;
            try
            {
                var diagnosticTask = process.StandardError.ReadToEndAsync(timeout.Token);
                await process.StandardInput.BaseStream.WriteAsync(png, timeout.Token);
                process.StandardInput.Close();
                key = await files.StageAsync(process.StandardOutput.BaseStream, PrivateStorageArea.Staging,
                    ownerId, assetId, checked((long)options.Limits.ImageUploadMiB * 1024 * 1024), timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                var diagnostic = await diagnosticTask;
                if (process.ExitCode != 0) throw new InvalidDataException("ora_layer_normalization_failed");
                using var json = JsonDocument.Parse(diagnostic);
                var width = json.RootElement.GetProperty("width").GetInt32();
                var height = json.RootElement.GetProperty("height").GetInt32();
                var bytes = json.RootElement.GetProperty("outputBytes").GetInt64();
                if (bytes != await files.GetSizeAsync(key.Value, timeout.Token))
                    throw new InvalidDataException("ora_normalized_size_mismatch");
                return (key.Value, width, height, bytes);
            }
            catch
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                if (key is not null) await files.RemoveAsync(key.Value, CancellationToken.None);
                throw;
            }
        }
    }

    private ProcessStartInfo CreateNormalizerStartInfo()
    {
        var script = FindNormalizerScript();
        var memory = checked((long)Math.Max(8192, options.Limits.MaxDecodedImportMiB * 2) * 1024 * 1024);
        var start = new ProcessStartInfo { FileName = "prlimit", UseShellExecute = false, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        start.ArgumentList.Add($"--as={memory}"); start.ArgumentList.Add("--cpu=20"); start.ArgumentList.Add("--");
        start.ArgumentList.Add("node"); start.ArgumentList.Add("--max-old-space-size=128"); start.ArgumentList.Add(script);
        start.ArgumentList.Add(((long)options.Limits.MaxImageMegapixels * 1_000_000).ToString(System.Globalization.CultureInfo.InvariantCulture));
        start.ArgumentList.Add(((long)options.Limits.ImageUploadMiB * 1024 * 1024).ToString(System.Globalization.CultureInfo.InvariantCulture));
        return start;
    }

    private static string FindNormalizerScript()
    {
        var current = Path.GetFullPath(Directory.GetCurrentDirectory());
        for (var i = 0; i < 8; i++)
        {
            var candidate = Path.Combine(current, "packages", "design-importer", "src", "normalize-raster.mjs");
            if (File.Exists(candidate)) return candidate;
            current = Directory.GetParent(current)?.FullName ?? current;
        }
        throw new FileNotFoundException("Design importer raster normalizer is missing.");
    }

    private async Task RemoveAssetsAsync(DocresaDbContext database, Guid ownerId,
        IReadOnlyList<(Guid Id, PrivateFileKey Key, long Bytes)> assets, CancellationToken cancellationToken)
    {
        foreach (var asset in assets)
        {
            await files.RemoveAsync(asset.Key, cancellationToken);
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            var usage = await database.UserStorageUsages.FromSqlInterpolated($"SELECT * FROM \"UserStorageUsage\" WHERE \"OwnerId\" = {ownerId} FOR UPDATE").SingleOrDefaultAsync(cancellationToken);
            if (usage is not null) { usage.UsedBytes = Math.Max(0, usage.UsedBytes - asset.Bytes); usage.Version++; usage.UpdatedAt = DateTimeOffset.UtcNow; }
            await database.Assets.Where(row => row.OwnerId == ownerId && row.Id == asset.Id).ExecuteDeleteAsync(cancellationToken);
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
    }

    private static IEnumerable<OraLayer> Flatten(IEnumerable<OraLayer> layers)
    {
        foreach (var layer in layers)
        {
            if (layer.IsGroup) { foreach (var child in Flatten(layer.Children)) yield return child; }
            else yield return layer;
        }
    }

    private async Task<string> ChecksumAsync(PrivateFileKey key, CancellationToken cancellationToken)
    {
        await using var input = await files.OpenReadAsync(key, cancellationToken);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(input, cancellationToken));
    }
}
