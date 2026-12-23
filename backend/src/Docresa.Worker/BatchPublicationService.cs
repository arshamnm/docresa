using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Persistence;
using Docresa.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace Docresa.Worker;

/// <summary>Creates a bounded streaming ZIP and publishes its metadata only while the batch lease remains current.</summary>
public sealed class BatchPublicationService(DocresaDbContext database, IPrivateFileStore files, DocresaOptions options)
{
    public async Task<bool> PublishAsync(BatchLease lease, CancellationToken cancellationToken)
    {
        var items = await database.BatchItems.AsNoTracking().Where(item => item.OwnerId == lease.OwnerId && item.BatchId == lease.BatchId)
            .OrderBy(item => item.RowIndex).ToListAsync(cancellationToken);
        var successes = items.Where(item => item.Status == "succeeded").ToArray();
        PrivateFileKey? staged = null;
        PrivateFileKey? published = null;
        Artifact? artifact = null;
        try
        {
            if (successes.Length > 0)
            {
                var cap = checked((long)options.Limits.MaxArtifactMiB * 1024 * 1024);
                var target = await files.CreateStagedWriteAsync(lease.OwnerId, lease.BatchId, cap, cancellationToken);
                staged = target.Key;
                await using (target.Stream)
                using (var archive = new ZipArchive(target.Stream, ZipArchiveMode.Create, leaveOpen: true))
                {
                    foreach (var item in successes)
                    {
                        if (item.TemporaryOutputKey is null || item.ByteSize is null || item.Checksum is null)
                            throw new InvalidDataException("batch_item_output_missing");
                        var outputKey = new PrivateFileKey(item.TemporaryOutputKey);
                        if (await files.GetSizeAsync(outputKey, cancellationToken) != item.ByteSize
                            || !string.Equals(await ChecksumAsync(outputKey, cancellationToken), item.Checksum, StringComparison.Ordinal))
                            throw new InvalidDataException("batch_item_output_checksum_mismatch");
                        await using var source = await files.OpenReadAsync(outputKey, cancellationToken);
                        var entry = archive.CreateEntry(item.OutputName, CompressionLevel.Fastest);
                        await using var destination = entry.Open();
                        await source.CopyToAsync(destination, cancellationToken);
                    }
                    var manifest = archive.CreateEntry("_docresa_manifest.json", CompressionLevel.Fastest);
                    await using var manifestStream = manifest.Open();
                    await JsonSerializer.SerializeAsync(manifestStream, new
                    {
                        manifestVersion = 1,
                        batchId = lease.BatchId,
                        documentRevisionId = lease.DocumentRevisionId,
                        datasetRevisionId = lease.DatasetRevisionId,
                        rendererReleaseId = lease.RendererReleaseId,
                        fontReleaseId = lease.FontReleaseId,
                        requestedCount = items.Count,
                        succeededCount = successes.Length,
                        failedCount = items.Count(item => item.Status == "failed"),
                        canceledCount = items.Count(item => item.Status == "canceled"),
                        rowIndexBase = 0,
                        generatedAt = DateTimeOffset.UtcNow,
                        items = items.Select(item => new { item.RowIndex, item.OutputName, item.Status, errorCode = item.ErrorCode })
                    }, cancellationToken: cancellationToken);
                }
                var size = await files.GetSizeAsync(staged.Value, cancellationToken);
                if (size <= 0 || size > cap) throw new InvalidDataException("artifact_size_limit_exceeded");
                var checksum = await ChecksumAsync(staged.Value, cancellationToken);
                published = await files.PromoteAsync(staged.Value, PrivateStorageArea.PublishedArtifacts, cancellationToken);
                var now = DateTimeOffset.UtcNow;
                artifact = new Artifact
                {
                    Id = Guid.NewGuid(), OwnerId = lease.OwnerId, BatchId = lease.BatchId,
                    StorageKey = published.Value.Value, ByteSize = size, Checksum = checksum,
                    CreatedAt = now, ExpiresAt = now.AddHours(24)
                };
            }

            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            var batch = await database.Batches.FromSqlInterpolated($"""
                    SELECT * FROM "Batch" WHERE "Id" = {lease.BatchId} AND "OwnerId" = {lease.OwnerId}
                      AND "Status" = 'running' AND "LeaseToken" = {lease.LeaseToken} AND "LeaseExpiresAt" > {DateTimeOffset.UtcNow}
                    FOR UPDATE
                    """).SingleOrDefaultAsync(cancellationToken);
            if (batch is null) return false;
            var usage = await database.UserStorageUsages.FromSqlInterpolated(
                    $"SELECT * FROM \"UserStorageUsage\" WHERE \"OwnerId\" = {lease.OwnerId} FOR UPDATE")
                .SingleAsync(cancellationToken);
            var actualBytes = artifact?.ByteSize ?? 0;
            if (actualBytes > batch.ReservedBytes || usage.ReservedBytes < batch.ReservedBytes)
                throw new InvalidOperationException("Batch quota reservation is inconsistent.");
            usage.ReservedBytes -= batch.ReservedBytes;
            usage.UsedBytes = checked(usage.UsedBytes + actualBytes);
            usage.Version++;
            usage.UpdatedAt = DateTimeOffset.UtcNow;
            batch.SucceededCount = successes.Length;
            batch.FailedCount = items.Count(item => item.Status == "failed");
            batch.CanceledCount = items.Count(item => item.Status == "canceled");
            batch.Status = successes.Length == 0 ? "failed" : successes.Length == items.Count ? "completed" : "partially_completed";
            batch.TerminalErrorCode = successes.Length == 0 ? "no_items_succeeded" : null;
            batch.ReservedBytes = 0;
            batch.LeaseToken = null;
            batch.LeaseOwner = null;
            batch.LeaseExpiresAt = null;
            batch.Version++;
            batch.UpdatedAt = DateTimeOffset.UtcNow;
            if (artifact is not null) database.Artifacts.Add(artifact);
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            published = null;
            return true;
        }
        finally
        {
            if (staged is not null) await files.RemoveAsync(staged.Value, CancellationToken.None);
            if (published is not null) await files.RemoveAsync(published.Value, CancellationToken.None);
        }
    }

    private async Task<string> ChecksumAsync(PrivateFileKey key, CancellationToken cancellationToken)
    {
        await using var stream = await files.OpenReadAsync(key, cancellationToken);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
    }
}
