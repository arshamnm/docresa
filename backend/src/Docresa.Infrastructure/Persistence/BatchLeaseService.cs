using Microsoft.EntityFrameworkCore;

namespace Docresa.Infrastructure.Persistence;

/// <summary>Batch-specific atomic claims and lease-token fencing. Kept separate from import transitions.</summary>
public sealed class BatchLeaseService(DocresaDbContext database)
{
    public Task<bool> IsCancellationRequestedAsync(Guid batchId, Guid leaseToken, CancellationToken cancellationToken) =>
        database.Batches.AsNoTracking().AnyAsync(batch => batch.Id == batchId && batch.Status == "running"
            && batch.LeaseToken == leaseToken && batch.CancelRequestedAt != null, cancellationToken);

    public async Task<BatchLease?> ClaimNextAsync(string workerId, string rendererReleaseId, string fontReleaseId,
        TimeSpan duration, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(workerId) || workerId.Length > 128 || string.IsNullOrWhiteSpace(rendererReleaseId)
            || string.IsNullOrWhiteSpace(fontReleaseId) || duration <= TimeSpan.Zero || duration > TimeSpan.FromMinutes(2))
            throw new ArgumentOutOfRangeException(nameof(duration));
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var batch = await database.Batches.FromSqlInterpolated($"""
                SELECT * FROM "Batch"
                WHERE "RendererReleaseId" = {rendererReleaseId} AND "FontReleaseId" = {fontReleaseId}
                  AND ("Status" = 'queued' OR ("Status" = 'running' AND "LeaseExpiresAt" <= {now}))
                ORDER BY "CreatedAt" LIMIT 1 FOR UPDATE SKIP LOCKED
                """)
            .SingleOrDefaultAsync(cancellationToken);
        if (batch is null) return null;
        if (batch.AcquisitionCount >= 3)
        {
            await database.BatchItems.Where(item => item.OwnerId == batch.OwnerId && item.BatchId == batch.Id
                    && (item.Status == "pending" || item.Status == "running"))
                .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, "failed")
                    .SetProperty(item => item.ErrorCode, "worker_recovery_exhausted")
                    .SetProperty(item => item.UpdatedAt, now), cancellationToken);
            batch.Status = "failed";
            batch.TerminalErrorCode = "worker_recovery_exhausted";
            batch.LeaseToken = null;
            batch.LeaseOwner = null;
            batch.LeaseExpiresAt = null;
            batch.Version++;
            batch.UpdatedAt = now;
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var token = Guid.NewGuid();
        batch.Status = "running";
        batch.LeaseToken = token;
        batch.LeaseOwner = workerId;
        batch.LeaseExpiresAt = now + duration;
        batch.AcquisitionCount++;
        batch.Version++;
        batch.UpdatedAt = now;
        await database.BatchItems.Where(item => item.OwnerId == batch.OwnerId && item.BatchId == batch.Id && item.Status == "running")
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, "pending")
                .SetProperty(item => item.UpdatedAt, now), cancellationToken);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new BatchLease(batch.Id, batch.OwnerId, token, batch.LeaseExpiresAt.Value, batch.AcquisitionCount,
            batch.DocumentRevisionId, batch.DatasetRevisionId, batch.RendererReleaseId, batch.FontReleaseId);
    }

    public async Task<bool> RenewAsync(Guid batchId, Guid leaseToken, TimeSpan duration, CancellationToken cancellationToken)
    {
        if (duration <= TimeSpan.Zero || duration > TimeSpan.FromMinutes(2)) throw new ArgumentOutOfRangeException(nameof(duration));
        var now = DateTimeOffset.UtcNow;
        return await database.Batches.Where(batch => batch.Id == batchId && batch.Status == "running"
                && batch.LeaseToken == leaseToken && batch.LeaseExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(batch => batch.LeaseExpiresAt, now + duration)
                .SetProperty(batch => batch.UpdatedAt, now), cancellationToken) == 1;
    }

    public async Task<bool> BeginItemAsync(Guid batchId, Guid leaseToken, Guid itemId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        return await database.BatchItems.Where(item => item.Id == itemId && item.BatchId == batchId
                && item.Status == "pending" && database.Batches.Any(batch => batch.Id == batchId && batch.Status == "running"
                    && batch.LeaseToken == leaseToken && batch.LeaseExpiresAt > now))
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, "running")
                .SetProperty(item => item.AttemptCount, item => item.AttemptCount + 1)
                .SetProperty(item => item.UpdatedAt, now), cancellationToken) == 1;
    }

    public async Task<bool> CompleteItemAsync(Guid batchId, Guid leaseToken, Guid itemId, string key, long bytes,
        string checksum, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        return await database.BatchItems.Where(item => item.Id == itemId && item.BatchId == batchId && item.Status == "running"
                && database.Batches.Any(batch => batch.Id == batchId && batch.Status == "running"
                    && batch.LeaseToken == leaseToken && batch.LeaseExpiresAt > now))
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, "succeeded")
                .SetProperty(item => item.TemporaryOutputKey, key).SetProperty(item => item.ByteSize, bytes)
                .SetProperty(item => item.Checksum, checksum).SetProperty(item => item.ErrorCode, (string?)null)
                .SetProperty(item => item.UpdatedAt, now), cancellationToken) == 1;
    }

    public async Task<bool> FailItemAsync(Guid batchId, Guid leaseToken, Guid itemId, string errorCode,
        bool retryable, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var item = await database.BatchItems.AsNoTracking().SingleOrDefaultAsync(row => row.Id == itemId && row.BatchId == batchId,
            cancellationToken);
        if (item is null) return false;
        var next = retryable && item.AttemptCount < 3 ? "pending" : "failed";
        return await database.BatchItems.Where(row => row.Id == itemId && row.BatchId == batchId && row.Status == "running"
                && database.Batches.Any(batch => batch.Id == batchId && batch.Status == "running"
                    && batch.LeaseToken == leaseToken && batch.LeaseExpiresAt > now))
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Status, next)
                .SetProperty(row => row.ErrorCode, next == "failed" ? errorCode : null)
                .SetProperty(row => row.UpdatedAt, now), cancellationToken) == 1;
    }

    public async Task<bool> InvalidateSucceededItemAsync(Guid batchId, Guid leaseToken, Guid itemId,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        return await database.BatchItems.Where(item => item.Id == itemId && item.BatchId == batchId && item.Status == "succeeded"
                && database.Batches.Any(batch => batch.Id == batchId && batch.Status == "running"
                    && batch.LeaseToken == leaseToken && batch.LeaseExpiresAt > now))
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, "pending")
                .SetProperty(item => item.TemporaryOutputKey, (string?)null).SetProperty(item => item.ByteSize, (long?)null)
                .SetProperty(item => item.Checksum, (string?)null).SetProperty(item => item.ErrorCode, (string?)null)
                .SetProperty(item => item.UpdatedAt, now), cancellationToken) == 1;
    }
}

public sealed record BatchLease(Guid BatchId, Guid OwnerId, Guid LeaseToken, DateTimeOffset ExpiresAt, int AcquisitionCount,
    Guid DocumentRevisionId, Guid DatasetRevisionId, string RendererReleaseId, string FontReleaseId);
