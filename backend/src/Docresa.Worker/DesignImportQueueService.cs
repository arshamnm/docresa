using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Documents;
using Docresa.Infrastructure.Persistence;
using Docresa.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace Docresa.Worker;

/// <summary>Consumes OpenRaster sessions; all file normalization runs in the bounded Node child process.</summary>
public sealed class DesignImportQueueService(IServiceScopeFactory scopes, WorkerIdentity identity, DocresaOptions options,
    IPrivateFileStore files, ILogger<DesignImportQueueService> logger) : BackgroundService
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
                var lease = await leases.ClaimNextAsync(identity.WorkerId, TimeSpan.FromMinutes(10), stoppingToken, "ora");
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
                logger.LogError(exception, "OpenRaster import worker pass failed.");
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
            await using var source = await files.OpenReadAsync(new PrivateFileKey((await database.Assets.AsNoTracking()
                .Where(asset => asset.OwnerId == lease.OwnerId && asset.Id == lease.SourceAssetId)
                .Select(asset => asset.StorageKey).SingleAsync(cancellationToken))), cancellationToken);
            using var archive = new MemoryStream();
            var maximumArchiveBytes = checked(options.Limits.DesignUploadMiB * 1024 * 1024);
            var buffer = new byte[64 * 1024];
            while (true)
            {
                var read = await source.ReadAsync(buffer, cancellationToken);
                if (read == 0) break;
                if (archive.Length + read > maximumArchiveBytes) throw new InvalidDataException("ora_source_too_large");
                await archive.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
            var ora = new OraArchiveReader().Read(archive.ToArray(), maximumArchiveBytes,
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
                PrivateFileKey? promotedKey = null;
                try
                {
                    await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
                    var usage = await database.UserStorageUsages.FromSqlInterpolated($"SELECT * FROM \"UserStorageUsage\" WHERE \"OwnerId\" = {lease.OwnerId} FOR UPDATE").SingleAsync(cancellationToken);
                    var maximumStored = checked((long)options.Limits.MaxStoredBytesPerUserMiB * 1024 * 1024);
                    if (checked(usage.UsedBytes + usage.ReservedBytes + normalized.Bytes) > maximumStored)
                        throw new InvalidDataException("import_storage_quota_exceeded");
                    promotedKey = await files.PromoteAsync(normalized.Key, PrivateStorageArea.Assets, cancellationToken);
                    database.Assets.Add(new Asset { Id = assetId, OwnerId = lease.OwnerId, StorageKey = promotedKey.Value.Value,
                        MediaType = "image/png", ByteSize = normalized.Bytes, Checksum = await ChecksumAsync(promotedKey.Value, cancellationToken),
                        Width = normalized.Width, Height = normalized.Height, State = "ready", CreatedAt = DateTimeOffset.UtcNow });
                    usage.UsedBytes += normalized.Bytes; usage.Version++; usage.UpdatedAt = DateTimeOffset.UtcNow;
                    await database.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    promoted.Add((assetId, promotedKey.Value, normalized.Bytes));
                    assetIds[layer.PngBytes!] = assetId;
                }
                catch
                {
                    await files.RemoveAsync(promotedKey ?? normalized.Key, CancellationToken.None);
                    throw;
                }
            }
            var result = OraDocumentDraftBuilder.Build(ora, png => assetIds[ png ]);
            if (!await leases.CompleteAsync(lease.ImportId, lease.LeaseToken, result.DraftJson, result.ReportJson, null, cancellationToken))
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
            var code = exception.Message == "import_storage_quota_exceeded" ? "storage_quota_exceeded" : "invalid_ora";
            await leases.CompleteAsync(lease.ImportId, lease.LeaseToken, null,
                "{\"entries\":[{\"id\":\"ora-import-blocked\",\"code\":\"invalid_ora\",\"severity\":\"blocking\",\"result\":\"rejected\",\"message\":\"OpenRaster could not be imported within the supported limits.\",\"sourcePath\":null,\"affectedElementIds\":[]}]}",
                code, cancellationToken);
            logger.LogWarning("OpenRaster import {ImportId} failed with {Code}.", lease.ImportId, code);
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
