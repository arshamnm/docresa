using Microsoft.EntityFrameworkCore;

namespace Docresa.Infrastructure.Persistence;

/// <summary>Worker-side atomic claims and lease-token fencing for design imports.</summary>
public sealed class DesignImportLeaseService(DocresaDbContext database)
{
    public async Task<DesignImportLease?> ClaimNextAsync(string workerId, TimeSpan duration, CancellationToken cancellationToken, string? format = null)
    {
        if (string.IsNullOrWhiteSpace(workerId) || workerId.Length > 128 || duration <= TimeSpan.Zero || duration > TimeSpan.FromMinutes(10))
            throw new ArgumentOutOfRangeException(nameof(duration));
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var eligible = format is null
            ? database.DesignImports.FromSqlInterpolated($"""SELECT * FROM "DesignImport" WHERE "ExpiresAt" > {now} AND ("State" = 'queued' OR ("State" = 'running' AND "LeaseExpiresAt" <= {now})) ORDER BY "CreatedAt" LIMIT 1 FOR UPDATE SKIP LOCKED""")
            : database.DesignImports.FromSqlInterpolated($"""SELECT * FROM "DesignImport" WHERE "ExpiresAt" > {now} AND "DetectedFormat" = {format} AND ("State" = 'queued' OR ("State" = 'running' AND "LeaseExpiresAt" <= {now})) ORDER BY "CreatedAt" LIMIT 1 FOR UPDATE SKIP LOCKED""");
        var row = await eligible.SingleOrDefaultAsync(cancellationToken);
        if (row is null) return null;
        var token = Guid.NewGuid();
        row.State = "running";
        row.LeaseToken = token;
        row.LeaseOwner = workerId;
        row.LeaseExpiresAt = now + duration;
        row.AcquisitionCount++;
        row.Version++;
        row.UpdatedAt = now;
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DesignImportLease(row.Id, row.OwnerId, row.SourceAssetId, row.DetectedFormat, token, row.LeaseExpiresAt.Value, row.AcquisitionCount);
    }

    public async Task<bool> RenewAsync(Guid importId, Guid leaseToken, TimeSpan duration, CancellationToken cancellationToken)
    {
        if (duration <= TimeSpan.Zero || duration > TimeSpan.FromMinutes(10)) throw new ArgumentOutOfRangeException(nameof(duration));
        var now = DateTimeOffset.UtcNow;
        return await database.DesignImports.Where(x => x.Id == importId && x.State == "running" && x.LeaseToken == leaseToken && x.LeaseExpiresAt > now && x.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LeaseExpiresAt, now + duration).SetProperty(x => x.UpdatedAt, now), cancellationToken) == 1;
    }

    public async Task<bool> CompleteAsync(Guid importId, Guid leaseToken, string? normalizedDraftJson, string reportJson, string? errorCode, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var nextState = errorCode is null ? "needs_review" : "failed";
        var updated = await database.DesignImports.Where(x => x.Id == importId && x.State == "running" && x.LeaseToken == leaseToken && x.LeaseExpiresAt > now && x.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.NormalizedDraftJson, normalizedDraftJson)
                .SetProperty(x => x.ReportJson, reportJson)
                .SetProperty(x => x.ErrorCode, errorCode)
                .SetProperty(x => x.State, nextState)
                .SetProperty(x => x.LeaseToken, (Guid?)null)
                .SetProperty(x => x.LeaseOwner, (string?)null)
                .SetProperty(x => x.LeaseExpiresAt, (DateTimeOffset?)null)
                .SetProperty(x => x.Version, x => x.Version + 1)
                .SetProperty(x => x.UpdatedAt, now), cancellationToken);
        return updated == 1;
    }

    public async Task<int> ExpireAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        return await database.DesignImports.Where(x => x.ExpiresAt <= now && x.State != "committed" && x.State != "canceled" && x.State != "failed")
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.State, "failed")
                .SetProperty(x => x.ErrorCode, "import_expired")
                .SetProperty(x => x.LeaseToken, (Guid?)null)
                .SetProperty(x => x.LeaseOwner, (string?)null)
                .SetProperty(x => x.LeaseExpiresAt, (DateTimeOffset?)null)
                .SetProperty(x => x.Version, x => x.Version + 1)
                .SetProperty(x => x.UpdatedAt, now), cancellationToken);
    }

}

public sealed record DesignImportLease(Guid ImportId, Guid OwnerId, Guid SourceAssetId, string Format, Guid LeaseToken, DateTimeOffset ExpiresAt, int AcquisitionCount);
