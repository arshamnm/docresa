using System.Security.Cryptography;
using System.Text.Json;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Persistence;
using Docresa.Infrastructure.Storage;
using Docresa.Worker.Rendering;
using Microsoft.EntityFrameworkCore;

namespace Docresa.Worker;

/// <summary>Consumes compatible batch snapshots one row at a time; every durable item transition is lease fenced.</summary>
public sealed class BatchQueueService(IServiceScopeFactory scopes, WorkerIdentity identity, DocresaOptions options,
    IPrivateFileStore files, WorkerRenderCapture renderer, ILogger<BatchQueueService> logger) : BackgroundService
{
    private static void RenderDiagnostic(string message)
    {
        if (string.Equals(Environment.GetEnvironmentVariable("DOCRESA_RENDER_DIAGNOSTICS"), "true", StringComparison.OrdinalIgnoreCase))
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "docresa-render-diagnostics.log"), $"{DateTimeOffset.UtcNow:O} {message}{Environment.NewLine}");
    }

    private const string RendererReleaseId = WorkerRenderCapture.RendererReleaseId;
    private const string FontReleaseId = WorkerRenderCapture.FontReleaseId;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                if (renderer.CheckGenerationReadiness() != "healthy")
                {
                    await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(options.Worker.PollSeconds, 1, 30)), stoppingToken);
                    continue;
                }
                var database = scope.ServiceProvider.GetRequiredService<DocresaDbContext>();
                var leases = new BatchLeaseService(database);
                var lease = await leases.ClaimNextAsync(identity.WorkerId, RendererReleaseId, FontReleaseId,
                    TimeSpan.FromSeconds(Math.Clamp(options.Worker.LeaseSeconds, 30, 120)), stoppingToken);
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
                logger.LogError(exception, "Batch worker pass failed.");
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
        }
    }

    private async Task ProcessAsync(DocresaDbContext database, BatchLeaseService leases, BatchLease lease,
        CancellationToken stoppingToken)
    {
        using var leaseLost = new CancellationTokenSource();
        using var work = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, leaseLost.Token);
        var heartbeat = RenewLeaseAsync(leases, lease, leaseLost, stoppingToken);
        try
        {
            var designJson = await database.DocumentRevisions.AsNoTracking()
                .Where(row => row.OwnerId == lease.OwnerId && row.Id == lease.DocumentRevisionId)
                .Select(row => row.DesignJson).SingleAsync(work.Token);
            var datasetJson = await database.DatasetRevisions.AsNoTracking()
                .Where(row => row.OwnerId == lease.OwnerId && row.Id == lease.DatasetRevisionId)
                .Select(row => row.DataJson).SingleAsync(work.Token);
            var snapshot = await database.Batches.AsNoTracking().Where(batch => batch.OwnerId == lease.OwnerId && batch.Id == lease.BatchId)
                .Select(batch => new { batch.BindingsJson, batch.OutputOptionsJson }).SingleAsync(work.Token);
            using var design = JsonDocument.Parse(designJson);
            using var dataset = JsonDocument.Parse(datasetJson);
            using var output = JsonDocument.Parse(snapshot.OutputOptionsJson);
            var bindings = JsonSerializer.Deserialize<Binding[]>(snapshot.BindingsJson,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
            var assets = await LoadAssetsAsync(database, lease, design.RootElement, work.Token);
            var items = await database.BatchItems.Where(item => item.OwnerId == lease.OwnerId && item.BatchId == lease.BatchId)
                .OrderBy(item => item.RowIndex).ToListAsync(work.Token);
            foreach (var item in items)
            {
                work.Token.ThrowIfCancellationRequested();
                if (item.Status == "succeeded")
                {
                    if (await IsValidOutputAsync(item, work.Token)) continue;
                    if (!await leases.InvalidateSucceededItemAsync(lease.BatchId, lease.LeaseToken, item.Id, work.Token))
                        throw new OperationCanceledException("Batch lease was lost.", work.Token);
                    item.Status = "pending";
                }
                if (item.Status != "pending") continue;
                await RenderItemAsync(leases, lease, item, design.RootElement, dataset.RootElement, bindings, output.RootElement, assets, work.Token);
            }
            if (!await new BatchPublicationService(database, files, options).PublishAsync(lease, work.Token))
                throw new OperationCanceledException("Batch lease was lost before publication.", work.Token);
        }
        catch (OperationCanceledException)
        {
            if (stoppingToken.IsCancellationRequested
                || !await leases.IsCancellationRequestedAsync(lease.BatchId, lease.LeaseToken, CancellationToken.None)) throw;
            await new BatchPublicationService(database, files, options).PublishAsync(lease, CancellationToken.None);
        }
        finally
        {
            leaseLost.Cancel();
            try { await heartbeat; }
            catch (OperationCanceledException) { }
        }
    }

    private async Task RenderItemAsync(BatchLeaseService leases, BatchLease lease, BatchItem item, JsonElement design,
        JsonElement dataset, Binding[] bindings, JsonElement output, IReadOnlyDictionary<string, OwnedRenderAsset> assets,
        CancellationToken cancellationToken)
    {
        while (item.AttemptCount < Math.Clamp(options.Worker.MaxItemAttempts, 1, 3))
        {
            cancellationToken.ThrowIfCancellationRequested();
            RenderDiagnostic($"batch item {lease.BatchId}/{item.Id} entering BeginItemAsync");
            if (!await leases.BeginItemAsync(lease.BatchId, lease.LeaseToken, item.Id, cancellationToken))
                throw new OperationCanceledException("Batch lease was lost.", cancellationToken);
            RenderDiagnostic($"batch item {lease.BatchId}/{item.Id} returned from BeginItemAsync");
            item.AttemptCount++;
            RenderDiagnostic($"batch item {lease.BatchId}/{item.Id} advanced local attempt count to {item.AttemptCount}");
            try
            {
                RenderDiagnostic($"batch item {lease.BatchId}/{item.Id} attempt {item.AttemptCount} entered capture");
                logger.LogInformation("Rendering batch item {BatchId}/{ItemId} attempt {AttemptCount} as {Format}; Chromium sandbox setting is {ChromiumSandbox}.",
                    lease.BatchId, item.Id, item.AttemptCount, GetString(output, "Format"),
                    Environment.GetEnvironmentVariable("DOCRESA_CHROMIUM_SANDBOX") ?? "true");
                var values = ResolveValues(design, dataset, item.RowIndex, bindings);
                var root = output;
                var format = GetString(root, "Format") switch
                    {
                        "pdf" => RenderOutputFormat.Pdf,
                        "png" => RenderOutputFormat.Png,
                        "jpeg" => RenderOutputFormat.Jpeg,
                        _ => throw new InvalidDataException("invalid_output_format")
                    };
                var capture = await renderer.CaptureAsync(new RenderCaptureRequest(design, values, assets, format,
                    GetInt(root, "Dpi", options.Output.DefaultDpi), GetString(root, "JpegBackground") ?? options.Output.JpegBackground,
                    options.Limits.MaxOutputMegapixels, checked((long)options.Limits.MaxArtifactMiB * 1024 * 1024),
                    checked(options.Worker.RenderTimeoutSeconds * 1000)), cancellationToken);
                RenderDiagnostic($"batch item {lease.BatchId}/{item.Id} capture completed");
                logger.LogInformation("Chromium capture completed for batch item {BatchId}/{ItemId}; staging {ByteCount} bytes.",
                    lease.BatchId, item.Id, capture.Bytes.LongLength);
                await using var source = new MemoryStream(capture.Bytes, writable: false);
                var key = await files.StageAsync(source, PrivateStorageArea.BatchScratch, lease.OwnerId, item.Id,
                    checked((long)options.Limits.MaxArtifactMiB * 1024 * 1024), cancellationToken);
                var checksum = Convert.ToHexStringLower(SHA256.HashData(capture.Bytes));
                if (!await leases.CompleteItemAsync(lease.BatchId, lease.LeaseToken, item.Id, key.Value,
                        capture.Bytes.LongLength, checksum, cancellationToken))
                {
                    await files.RemoveAsync(key, CancellationToken.None);
                    throw new OperationCanceledException("Batch lease was lost.", cancellationToken);
                }
                return;
            }
            catch (OperationCanceledException) { throw; }
            catch (InvalidDataException exception)
            {
                var code = SafeCode(exception.Message);
                logger.LogWarning(exception, "Batch item {BatchId}/{ItemId} rejected with {ErrorCode}.", lease.BatchId, item.Id, code);
                if (!await leases.FailItemAsync(lease.BatchId, lease.LeaseToken, item.Id, code, false, cancellationToken))
                    throw new OperationCanceledException("Batch lease was lost.", cancellationToken);
                return;
            }
            catch (Exception exception)
            {
                var retry = item.AttemptCount < Math.Clamp(options.Worker.MaxItemAttempts, 1, 3);
                logger.LogWarning(exception,
                    "Rendering batch item {BatchId}/{ItemId} attempt {AttemptCount} failed; retrying: {Retry}.",
                    lease.BatchId, item.Id, item.AttemptCount, retry);
                if (!await leases.FailItemAsync(lease.BatchId, lease.LeaseToken, item.Id, "render_transient_failure", retry, cancellationToken))
                    throw new OperationCanceledException("Batch lease was lost.", cancellationToken);
                if (!retry) return;
                await Task.Delay(item.AttemptCount == 1 ? TimeSpan.FromSeconds(1) : TimeSpan.FromSeconds(3), cancellationToken);
            }
        }
    }

    private async Task<Dictionary<string, OwnedRenderAsset>> LoadAssetsAsync(DocresaDbContext database, BatchLease lease,
        JsonElement design, CancellationToken cancellationToken)
    {
        var ids = new HashSet<Guid>();
        CollectAssetIds(design, ids);
        var result = new Dictionary<string, OwnedRenderAsset>(StringComparer.Ordinal);
        foreach (var asset in await database.Assets.AsNoTracking().Where(row => row.OwnerId == lease.OwnerId && row.State == "ready"
                     && ids.Contains(row.Id) && database.DocumentRevisionAssets.Any(link => link.OwnerId == lease.OwnerId
                         && link.RevisionId == lease.DocumentRevisionId && link.AssetId == row.Id))
                     .Select(row => new { row.Id, row.StorageKey, row.MediaType }).ToListAsync(cancellationToken))
        {
            await using var stream = await files.OpenReadAsync(new PrivateFileKey(asset.StorageKey), cancellationToken);
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory, cancellationToken);
            result.Add(asset.Id.ToString("D"), new OwnedRenderAsset(asset.MediaType, memory.ToArray()));
        }
        if (result.Count != ids.Count) throw new InvalidDataException("asset_not_ready");
        return result;
    }

    private async Task<bool> IsValidOutputAsync(BatchItem item, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(item.TemporaryOutputKey) || item.ByteSize is null || item.Checksum is null) return false;
        try
        {
            await using var stream = await files.OpenReadAsync(new PrivateFileKey(item.TemporaryOutputKey), cancellationToken);
            using var hash = SHA256.Create();
            var digest = Convert.ToHexStringLower(await hash.ComputeHashAsync(stream, cancellationToken));
            return await files.GetSizeAsync(new PrivateFileKey(item.TemporaryOutputKey), cancellationToken) == item.ByteSize
                && string.Equals(digest, item.Checksum, StringComparison.Ordinal);
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    private async Task RenewLeaseAsync(BatchLeaseService leases, BatchLease lease, CancellationTokenSource leaseLost,
        CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
                if (await leases.IsCancellationRequestedAsync(lease.BatchId, lease.LeaseToken, stoppingToken)
                    || !await leases.RenewAsync(lease.BatchId, lease.LeaseToken, TimeSpan.FromSeconds(60), stoppingToken))
                { leaseLost.Cancel(); return; }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Batch lease heartbeat failed.");
            leaseLost.Cancel();
        }
    }

    private static Dictionary<string, string> ResolveValues(JsonElement design, JsonElement dataset, int rowIndex, Binding[] bindings)
    {
        var columns = dataset.GetProperty("columns").EnumerateArray().ToArray();
        var row = dataset.GetProperty("rows")[rowIndex];
        var columnIndexes = columns.Select((column, index) => (Id: column.GetProperty("id").GetGuid(), Index: index))
            .ToDictionary(entry => entry.Id, entry => entry.Index);
        var bindingsByVariable = bindings.ToDictionary(binding => binding.VariableId);
        var referencedIds = new HashSet<Guid>();
        CollectVariableIds(design.GetProperty("elements"), referencedIds);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var variable in design.GetProperty("variables").EnumerateArray())
        {
            var id = variable.GetProperty("id").GetGuid();
            if (!referencedIds.Contains(id)) continue;
            var key = variable.GetProperty("key").GetString()!;
            var required = variable.GetProperty("required").GetBoolean();
            var defaultValue = variable.GetProperty("defaultValue").ValueKind == JsonValueKind.Null
                ? null : variable.GetProperty("defaultValue").GetString();
            string? value = defaultValue;
            if (bindingsByVariable.TryGetValue(id, out var binding))
            {
                if (binding.Source == "column" && binding.ColumnId is { } columnId && columnIndexes.TryGetValue(columnId, out var index))
                    value = row[index].GetString();
                else if (binding.Source == "default") value = defaultValue;
                else throw new InvalidDataException("invalid_binding");
            }
            if (required && string.IsNullOrWhiteSpace(value)) throw new InvalidDataException("missing_required_value");
            if (value is not null) values[key] = value;
        }
        return values;
    }

    private static void CollectVariableIds(JsonElement element, HashSet<Guid> ids)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("kind", out var kind) && kind.GetString() == "variable"
                && element.TryGetProperty("variableId", out var variable) && variable.TryGetGuid(out var id)) ids.Add(id);
            foreach (var property in element.EnumerateObject()) CollectVariableIds(property.Value, ids);
        }
        else if (element.ValueKind == JsonValueKind.Array) foreach (var item in element.EnumerateArray()) CollectVariableIds(item, ids);
    }

    private static void CollectAssetIds(JsonElement element, HashSet<Guid> ids)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("assetId", out var asset) && asset.TryGetGuid(out var id)) ids.Add(id);
            foreach (var property in element.EnumerateObject()) CollectAssetIds(property.Value, ids);
        }
        else if (element.ValueKind == JsonValueKind.Array) foreach (var item in element.EnumerateArray()) CollectAssetIds(item, ids);
    }

    private static string SafeCode(string message) => message.Length is > 0 and <= 64
        && message.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-') ? message : "invalid_render_input";
    private static int GetInt(JsonElement value, string name, int fallback) => value.TryGetProperty(name, out var found) && found.TryGetInt32(out var number) ? number : fallback;
    private static string? GetString(JsonElement value, string name) => value.TryGetProperty(name, out var found) && found.ValueKind == JsonValueKind.String ? found.GetString() : null;
    private sealed record Binding(Guid VariableId, string Source, Guid? ColumnId);
}
