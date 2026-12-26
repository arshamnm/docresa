using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Persistence;
using Docresa.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace Docresa.Api.Services;

/// <summary>Retries due account purges and stale, unreferenced staging asset cleanup.</summary>
public sealed class AccountPurgeService(
    IServiceScopeFactory scopeFactory,
    DocresaOptions configuration,
    ILogger<AccountPurgeService> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);
        do
        {
            try { await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception) { logger.LogError(exception, "Account and orphan cleanup pass failed; it will retry."); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<DocresaDbContext>();
        var files = scope.ServiceProvider.GetService<IPrivateFileStore>();
        var now = DateTimeOffset.UtcNow;
        await CleanupBatchesAsync(database, files, now, cancellationToken);
        var dueBefore = now.AddHours(-configuration.Retention.AccountPurgeHours);
        var ownerIds = await database.Users.AsNoTracking()
            .Where(user => user.AccountState == "deletion_pending" && user.DeletionRequestedAt <= dueBefore)
            .OrderBy(user => user.DeletionRequestedAt).Select(user => user.Id).Take(50).ToListAsync(cancellationToken);

        foreach (var ownerId in ownerIds)
        {
            if (!await PrepareAccountBatchPurgeAsync(database, files, ownerId, now, cancellationToken))
                continue;
            var keys = await database.Assets.AsNoTracking().Where(asset => asset.OwnerId == ownerId)
                .Select(asset => asset.StorageKey).ToListAsync(cancellationToken);
            if (files is not null)
            {
                foreach (var key in keys)
                    await files.RemoveAsync(new PrivateFileKey(key), cancellationToken);
            }

            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            await database.Database.ExecuteSqlRawAsync("SET CONSTRAINTS \"FK_Document_CurrentRevision\" DEFERRED", cancellationToken);
            await database.Database.ExecuteSqlRawAsync("SET CONSTRAINTS \"FK_Dataset_CurrentRevision\" DEFERRED", cancellationToken);
            await database.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"DatasetImport\" WHERE \"OwnerId\" = {ownerId}", cancellationToken);
            await database.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"DatasetRevision\" WHERE \"OwnerId\" = {ownerId}", cancellationToken);
            await database.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"Dataset\" WHERE \"OwnerId\" = {ownerId}", cancellationToken);
            await database.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"DocumentRevisionAsset\" WHERE \"OwnerId\" = {ownerId}", cancellationToken);
            await database.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"DocumentRevision\" WHERE \"OwnerId\" = {ownerId}", cancellationToken);
            await database.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"Document\" WHERE \"OwnerId\" = {ownerId}", cancellationToken);
            await database.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"Asset\" WHERE \"OwnerId\" = {ownerId}", cancellationToken);
            await database.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"UserStorageUsage\" WHERE \"OwnerId\" = {ownerId}", cancellationToken);
            await database.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"AspNetUsers\" WHERE \"Id\" = {ownerId}", cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            logger.LogInformation("Purged account {OwnerId} after its configured retention period.", ownerId);
        }

        await new DesignImportLeaseService(database).ExpireAsync(cancellationToken);
        var canceledBefore = now.AddMinutes(-5);
        var sourceCleanups = await database.DesignImports.AsNoTracking()
            .Where(row => row.SourceAssetId != Guid.Empty && (
                row.ExpiresAt <= now && row.State != "committed"
                || (row.State == "canceled" || row.State == "committed") && row.UpdatedAt <= canceledBefore))
            .Select(row => new { row.OwnerId, row.SourceAssetId }).Take(100).ToListAsync(cancellationToken);
        foreach (var source in sourceCleanups)
        {
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            var asset = await database.Assets.FromSqlInterpolated($"""SELECT * FROM "Asset" WHERE "OwnerId" = {source.OwnerId} AND "Id" = {source.SourceAssetId} FOR UPDATE""")
                .SingleOrDefaultAsync(cancellationToken);
            if (asset is null || asset.State != "staging") continue;
            if (await database.DocumentRevisionAssets.AnyAsync(row => row.OwnerId == asset.OwnerId && row.AssetId == asset.Id, cancellationToken)) continue;
            if (files is not null) await files.RemoveAsync(new PrivateFileKey(asset.StorageKey), cancellationToken);
            asset.State = "deletion_pending";
            await new DocumentQuotaService(database, configuration).RemoveBytesAsync(asset.OwnerId, asset.ByteSize, cancellationToken);
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        if (files is not null)
        {
            var orphanedImportAssets = await database.Assets.AsNoTracking()
                .Where(asset => asset.DesignImportId != null && asset.State == "staging" && asset.CreatedAt <= now.AddMinutes(-5)
                    && !database.DesignImports.Any(import => import.Id == asset.DesignImportId && import.OwnerId == asset.OwnerId
                        && import.ExpiresAt > now && (import.State == "queued" || import.State == "running"))
                    && !database.DocumentRevisionAssets.Any(reference => reference.OwnerId == asset.OwnerId && reference.AssetId == asset.Id))
                .OrderBy(asset => asset.CreatedAt).Take(100)
                .Select(asset => new { asset.Id, asset.OwnerId, asset.DesignImportId, asset.StorageKey, asset.ByteSize }).ToListAsync(cancellationToken);
            foreach (var candidate in orphanedImportAssets)
            {
                await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
                var import = await database.DesignImports.FromSqlInterpolated($"SELECT * FROM \"DesignImport\" WHERE \"OwnerId\" = {candidate.OwnerId} AND \"Id\" = {candidate.DesignImportId} FOR UPDATE")
                    .SingleOrDefaultAsync(cancellationToken);
                if (import is not null && import.ExpiresAt > now
                    && (import.State == "queued" || import.State == "running")) continue;
                var asset = await database.Assets.FromSqlInterpolated($"SELECT * FROM \"Asset\" WHERE \"OwnerId\" = {candidate.OwnerId} AND \"Id\" = {candidate.Id} FOR UPDATE")
                    .SingleOrDefaultAsync(cancellationToken);
                if (asset is null || asset.State != "staging" || asset.DesignImportId != candidate.DesignImportId) continue;
                if (await database.DocumentRevisionAssets.AnyAsync(reference => reference.OwnerId == asset.OwnerId && reference.AssetId == asset.Id, cancellationToken)) continue;
                await files.RemoveAsync(new PrivateFileKey(asset.StorageKey), cancellationToken);
                asset.State = "deletion_pending";
                asset.DesignImportId = null;
                await new DocumentQuotaService(database, configuration).RemoveBytesAsync(asset.OwnerId, asset.ByteSize, cancellationToken);
                await database.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
        }

        if (files is not null)
        {
            var datasetImports = await database.DatasetImports.AsNoTracking()
                .Where(row => row.ExpiresAt <= now || (row.State == "canceled" || row.State == "committed" || row.State == "failed") && row.UpdatedAt <= now.AddMinutes(-5))
                .OrderBy(row => row.CreatedAt).Take(100)
                .Select(row => new { row.Id, row.OwnerId, row.SourceAssetId }).ToListAsync(cancellationToken);
            foreach (var candidate in datasetImports)
            {
                await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
                var import = await database.DatasetImports.FromSqlInterpolated(
                    $"SELECT * FROM \"DatasetImport\" WHERE \"OwnerId\" = {candidate.OwnerId} AND \"Id\" = {candidate.Id} FOR UPDATE")
                    .SingleOrDefaultAsync(cancellationToken);
                if (import is null || import.ExpiresAt > now && (import.State is not ("canceled" or "committed" or "failed")
                    || import.UpdatedAt > now.AddMinutes(-5))) continue;
                var asset = await database.Assets.FromSqlInterpolated(
                    $"SELECT * FROM \"Asset\" WHERE \"OwnerId\" = {candidate.OwnerId} AND \"Id\" = {candidate.SourceAssetId} FOR UPDATE")
                    .SingleOrDefaultAsync(cancellationToken);
                if (asset is not null)
                {
                    await files.RemoveAsync(new PrivateFileKey(asset.StorageKey), cancellationToken);
                    database.DatasetImports.Remove(import);
                    database.Assets.Remove(asset);
                    await new DocumentQuotaService(database, configuration).RemoveBytesAsync(asset.OwnerId, asset.ByteSize, cancellationToken);
                    await database.SaveChangesAsync(cancellationToken);
                }
                else database.DatasetImports.Remove(import);
                await transaction.CommitAsync(cancellationToken);
            }
        }

        if (files is null) return;
        var staleAssets = await database.Assets.AsNoTracking()
            .Where(asset => asset.State == "staging" && asset.CreatedAt <= now.AddHours(-configuration.Retention.UnreferencedAssetGraceHours)
                && asset.DesignImportId == null
                && !database.DocumentRevisionAssets.Any(reference => reference.OwnerId == asset.OwnerId && reference.AssetId == asset.Id)
                && !database.DesignImports.Any(import => import.OwnerId == asset.OwnerId && import.SourceAssetId == asset.Id)
                && !database.DatasetImports.Any(import => import.OwnerId == asset.OwnerId && import.SourceAssetId == asset.Id))
            .OrderBy(asset => asset.CreatedAt).Take(100).Select(asset => new { asset.Id, asset.OwnerId, asset.StorageKey }).ToListAsync(cancellationToken);
        foreach (var asset in staleAssets)
        {
            await files.RemoveAsync(new PrivateFileKey(asset.StorageKey), cancellationToken);
            await database.Assets.Where(row => row.Id == asset.Id && row.OwnerId == asset.OwnerId && row.State == "staging")
                .ExecuteDeleteAsync(cancellationToken);
            logger.LogInformation("Removed stale unreferenced staging asset {AssetId}.", asset.Id);
        }

        await ReconcileStorageUsageAsync(database, cancellationToken);
        await PruneUnpinnedRevisionsAsync(database, now, cancellationToken);
    }

    private async Task PruneUnpinnedRevisionsAsync(DocresaDbContext database, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var cutoff = now.AddDays(-configuration.Retention.UnpinnedRevisionDays);
        var keepRecent = Math.Max(1, configuration.Retention.KeepRecentUnpinnedRevisions);
        await database.Database.ExecuteSqlInterpolatedAsync($"""
            WITH candidates AS (
                SELECT revision."OwnerId", revision."Id",
                    ROW_NUMBER() OVER (PARTITION BY revision."OwnerId", revision."DocumentId"
                        ORDER BY revision."RevisionNumber" DESC, revision."CreatedAt" DESC, revision."Id") AS recent_rank
                FROM "DocumentRevision" revision
                WHERE revision."CreatedAt" <= {cutoff}
                    AND NOT EXISTS (SELECT 1 FROM "Document" current_doc
                        WHERE current_doc."OwnerId" = revision."OwnerId" AND current_doc."Id" = revision."DocumentId"
                            AND current_doc."CurrentRevisionId" = revision."Id")
                    AND NOT EXISTS (SELECT 1 FROM "Batch" batch
                        WHERE batch."OwnerId" = revision."OwnerId" AND batch."DocumentRevisionId" = revision."Id")
            )
            DELETE FROM "DocumentRevision" revision USING candidates
            WHERE revision."OwnerId" = candidates."OwnerId" AND revision."Id" = candidates."Id"
                AND candidates.recent_rank > {keepRecent}
            """, cancellationToken);
        await database.Database.ExecuteSqlInterpolatedAsync($"""
            WITH candidates AS (
                SELECT revision."OwnerId", revision."Id",
                    ROW_NUMBER() OVER (PARTITION BY revision."OwnerId", revision."DatasetId"
                        ORDER BY revision."RevisionNumber" DESC, revision."CreatedAt" DESC, revision."Id") AS recent_rank
                FROM "DatasetRevision" revision
                WHERE revision."CreatedAt" <= {cutoff}
                    AND NOT EXISTS (SELECT 1 FROM "Dataset" current_dataset
                        WHERE current_dataset."OwnerId" = revision."OwnerId" AND current_dataset."Id" = revision."DatasetId"
                            AND current_dataset."CurrentRevisionId" = revision."Id")
                    AND NOT EXISTS (SELECT 1 FROM "Batch" batch
                        WHERE batch."OwnerId" = revision."OwnerId" AND batch."DatasetRevisionId" = revision."Id")
                    AND NOT EXISTS (SELECT 1 FROM "DatasetImport" import
                        WHERE import."OwnerId" = revision."OwnerId" AND import."ResultingRevisionId" = revision."Id")
            )
            DELETE FROM "DatasetRevision" revision USING candidates
            WHERE revision."OwnerId" = candidates."OwnerId" AND revision."Id" = candidates."Id"
                AND candidates.recent_rank > {keepRecent}
            """, cancellationToken);
    }

    private async Task CleanupBatchesAsync(DocresaDbContext database, IPrivateFileStore? files, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (files is null) return;
        var expiredArtifacts = await database.Artifacts.AsNoTracking().Where(row => row.DeletedAt == null && row.ExpiresAt <= now)
            .OrderBy(row => row.ExpiresAt).Take(100).Select(row => row.Id).ToListAsync(cancellationToken);
        foreach (var id in expiredArtifacts)
        {
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            var artifact = await database.Artifacts.FromSqlInterpolated($"SELECT * FROM \"Artifact\" WHERE \"Id\" = {id} FOR UPDATE")
                .SingleOrDefaultAsync(cancellationToken);
            if (artifact is null || artifact.DeletedAt is not null || artifact.ExpiresAt > DateTimeOffset.UtcNow) continue;
            await files.RemoveAsync(new PrivateFileKey(artifact.StorageKey), cancellationToken);
            artifact.DeletedAt = now;
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        var staleItems = await database.BatchItems.AsNoTracking().Where(item => item.TemporaryOutputKey != null
                && database.Batches.Any(batch => batch.OwnerId == item.OwnerId && batch.Id == item.BatchId
                    && batch.Status != "queued" && batch.Status != "running" && batch.UpdatedAt <= now.AddHours(-1)))
            .OrderBy(item => item.UpdatedAt).Take(200)
            .Select(item => new { item.Id, item.OwnerId, item.TemporaryOutputKey }).ToListAsync(cancellationToken);
        foreach (var item in staleItems)
        {
            var key = item.TemporaryOutputKey!;
            await files.RemoveAsync(new PrivateFileKey(key), cancellationToken);
            await database.BatchItems.Where(row => row.Id == item.Id && row.OwnerId == item.OwnerId && row.TemporaryOutputKey == key)
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.TemporaryOutputKey, (string?)null), cancellationToken);
        }

        var expiredBatches = await database.Batches.AsNoTracking().Where(batch => batch.Status != "queued" && batch.Status != "running"
                && batch.RetainUntil <= now).OrderBy(batch => batch.RetainUntil).Take(50)
            .Select(batch => new { batch.Id, batch.OwnerId, batch.ReservedBytes }).ToListAsync(cancellationToken);
        foreach (var candidate in expiredBatches)
        {
            await RemoveBatchFilesAsync(database, files, candidate.OwnerId, candidate.Id, cancellationToken);
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            if (candidate.ReservedBytes > 0)
            {
                var usage = await database.UserStorageUsages.FromSqlInterpolated(
                        $"SELECT * FROM \"UserStorageUsage\" WHERE \"OwnerId\" = {candidate.OwnerId} FOR UPDATE")
                    .SingleOrDefaultAsync(cancellationToken);
                if (usage is not null)
                {
                    usage.ReservedBytes = Math.Max(0, usage.ReservedBytes - candidate.ReservedBytes);
                    usage.Version++;
                    usage.UpdatedAt = now;
                    await database.SaveChangesAsync(cancellationToken);
                }
            }
            await database.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"BatchSubmission\" WHERE \"OwnerId\" = {candidate.OwnerId} AND \"BatchId\" = {candidate.Id}", cancellationToken);
            await database.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"Artifact\" WHERE \"OwnerId\" = {candidate.OwnerId} AND \"BatchId\" = {candidate.Id}", cancellationToken);
            await database.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"BatchItem\" WHERE \"OwnerId\" = {candidate.OwnerId} AND \"BatchId\" = {candidate.Id}", cancellationToken);
            await database.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"Batch\" WHERE \"OwnerId\" = {candidate.OwnerId} AND \"Id\" = {candidate.Id} AND \"Status\" NOT IN ('queued', 'running')", cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
    }

    private async Task<bool> PrepareAccountBatchPurgeAsync(DocresaDbContext database, IPrivateFileStore? files, Guid ownerId,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using (var transaction = await database.Database.BeginTransactionAsync(cancellationToken))
        {
            var active = await database.Batches.FromSqlInterpolated($"SELECT * FROM \"Batch\" WHERE \"OwnerId\" = {ownerId} AND \"Status\" IN ('queued', 'running') FOR UPDATE")
                .ToListAsync(cancellationToken);
            if (active.Count > 0)
            {
                var queuedReservation = active.Where(batch => batch.Status == "queued").Sum(batch => batch.ReservedBytes);
                var usage = await database.UserStorageUsages.FromSqlInterpolated($"SELECT * FROM \"UserStorageUsage\" WHERE \"OwnerId\" = {ownerId} FOR UPDATE")
                    .SingleOrDefaultAsync(cancellationToken);
                foreach (var batch in active)
                {
                    await database.BatchItems.Where(item => item.OwnerId == ownerId && item.BatchId == batch.Id
                            && (item.Status == "pending" || item.Status == "running"))
                        .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, "canceled")
                            .SetProperty(item => item.UpdatedAt, now), cancellationToken);
                    if (batch.Status == "queued")
                    {
                        batch.CanceledCount = batch.RequestedCount - batch.SucceededCount - batch.FailedCount;
                        batch.Status = "canceled";
                        batch.ReservedBytes = 0;
                        batch.Version++;
                        batch.UpdatedAt = now;
                    }
                    else
                    {
                        batch.CancelRequestedAt ??= now;
                        batch.Version++;
                        batch.UpdatedAt = now;
                    }
                }
                if (usage is not null && queuedReservation > 0)
                {
                    usage.ReservedBytes = Math.Max(0, usage.ReservedBytes - queuedReservation);
                    usage.Version++;
                    usage.UpdatedAt = now;
                }
                await database.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                if (active.Any(batch => batch.Status == "running")) return false;
            }
            else await transaction.CommitAsync(cancellationToken);
        }

        var batches = await database.Batches.AsNoTracking().Where(batch => batch.OwnerId == ownerId)
            .Select(batch => batch.Id).ToListAsync(cancellationToken);
        foreach (var batchId in batches) await RemoveBatchFilesAsync(database, files, ownerId, batchId, cancellationToken);
        await using var purgeTransaction = await database.Database.BeginTransactionAsync(cancellationToken);
        await database.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"BatchSubmission\" WHERE \"OwnerId\" = {ownerId}", cancellationToken);
        await database.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"Artifact\" WHERE \"OwnerId\" = {ownerId}", cancellationToken);
        await database.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"BatchItem\" WHERE \"OwnerId\" = {ownerId}", cancellationToken);
        await database.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"Batch\" WHERE \"OwnerId\" = {ownerId}", cancellationToken);
        await purgeTransaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task RemoveBatchFilesAsync(DocresaDbContext database, IPrivateFileStore? files, Guid ownerId, Guid batchId,
        CancellationToken cancellationToken)
    {
        if (files is null) return;
        var keys = await database.Artifacts.AsNoTracking().Where(row => row.OwnerId == ownerId && row.BatchId == batchId)
            .Select(row => row.StorageKey).Concat(database.BatchItems.AsNoTracking()
                .Where(row => row.OwnerId == ownerId && row.BatchId == batchId && row.TemporaryOutputKey != null)
                .Select(row => row.TemporaryOutputKey!)).ToListAsync(cancellationToken);
        foreach (var key in keys) await files.RemoveAsync(new PrivateFileKey(key), cancellationToken);
    }

    private async Task ReconcileStorageUsageAsync(DocresaDbContext database, CancellationToken cancellationToken)
    {
        var ownerIds = await database.UserStorageUsages.AsNoTracking().Select(row => row.OwnerId).ToListAsync(cancellationToken);
        foreach (var ownerId in ownerIds)
        {
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            var usage = await database.UserStorageUsages.FromSqlInterpolated($"SELECT * FROM \"UserStorageUsage\" WHERE \"OwnerId\" = {ownerId} FOR UPDATE")
                .SingleOrDefaultAsync(cancellationToken);
            if (usage is null) continue;
            var assetBytes = await database.Assets.AsNoTracking().Where(row => row.OwnerId == ownerId && row.State != "deletion_pending")
                .SumAsync(row => (long?)row.ByteSize, cancellationToken) ?? 0;
            var artifactBytes = await database.Artifacts.AsNoTracking().Where(row => row.OwnerId == ownerId && row.DeletedAt == null)
                .SumAsync(row => (long?)row.ByteSize, cancellationToken) ?? 0;
            var batchReservations = await database.Batches.AsNoTracking().Where(row => row.OwnerId == ownerId)
                .GroupBy(row => row.Status).Select(group => new { Status = group.Key, Bytes = group.Sum(batch => batch.ReservedBytes) })
                .ToDictionaryAsync(group => group.Status, group => group.Bytes, cancellationToken);
            var allBatchReserved = batchReservations.Values.Sum();
            var activeBatchReserved = batchReservations.GetValueOrDefault("queued") + batchReservations.GetValueOrDefault("running");
            var otherReserved = Math.Max(0, usage.ReservedBytes - allBatchReserved);
            var expectedReserved = checked(otherReserved + activeBatchReserved);
            await database.Batches.Where(row => row.OwnerId == ownerId && row.Status != "queued" && row.Status != "running"
                    && row.ReservedBytes > 0)
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.ReservedBytes, 0L), cancellationToken);
            if (usage.UsedBytes != checked(assetBytes + artifactBytes) || usage.ReservedBytes != expectedReserved)
            {
                usage.UsedBytes = checked(assetBytes + artifactBytes);
                usage.ReservedBytes = expectedReserved;
                usage.Version++;
                usage.UpdatedAt = DateTimeOffset.UtcNow;
                await database.SaveChangesAsync(cancellationToken);
            }
            await transaction.CommitAsync(cancellationToken);
        }
    }
}
