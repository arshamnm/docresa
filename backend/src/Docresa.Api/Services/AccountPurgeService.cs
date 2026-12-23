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
        var dueBefore = now.AddHours(-configuration.Retention.AccountPurgeHours);
        var ownerIds = await database.Users.AsNoTracking()
            .Where(user => user.AccountState == "deletion_pending" && user.DeletionRequestedAt <= dueBefore)
            .OrderBy(user => user.DeletionRequestedAt).Select(user => user.Id).Take(50).ToListAsync(cancellationToken);

        foreach (var ownerId in ownerIds)
        {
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
                        && import.ExpiresAt > now && (import.State == "queued" || import.State == "running" && import.LeaseExpiresAt > now))
                    && !database.DocumentRevisionAssets.Any(reference => reference.OwnerId == asset.OwnerId && reference.AssetId == asset.Id))
                .OrderBy(asset => asset.CreatedAt).Take(100)
                .Select(asset => new { asset.Id, asset.OwnerId, asset.DesignImportId, asset.StorageKey, asset.ByteSize }).ToListAsync(cancellationToken);
            foreach (var candidate in orphanedImportAssets)
            {
                await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
                var import = await database.DesignImports.FromSqlInterpolated($"SELECT * FROM \"DesignImport\" WHERE \"OwnerId\" = {candidate.OwnerId} AND \"Id\" = {candidate.DesignImportId} FOR UPDATE")
                    .SingleOrDefaultAsync(cancellationToken);
                if (import is not null && import.ExpiresAt > now
                    && (import.State == "queued" || import.State == "running" && import.LeaseExpiresAt > now)) continue;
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
    }
}
