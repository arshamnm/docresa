using Docresa.Api.Infrastructure;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Docresa.Api.Services;

public sealed class DocumentQuotaService(DocresaDbContext database, DocresaOptions options)
{
    public async Task ReserveAsync(Guid ownerId, long bytes, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        await ReserveInTransactionAsync(ownerId, bytes, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task ReserveInTransactionAsync(Guid ownerId, long bytes, CancellationToken cancellationToken)
    {
        if (bytes <= 0) throw new ArgumentOutOfRangeException(nameof(bytes));
        var usage = await LockOrCreateUsageAsync(ownerId, cancellationToken);
        var maximumBytes = checked((long)options.Limits.MaxStoredBytesPerUserMiB * 1024 * 1024);
        if (checked(usage.UsedBytes + usage.ReservedBytes + bytes) > maximumBytes)
            throw new DocresaApiException(StatusCodes.Status413PayloadTooLarge, "storage_quota_exceeded", "فضای ذخیره‌سازی حساب کافی نیست.");
        usage.ReservedBytes = checked(usage.ReservedBytes + bytes);
        usage.Version++;
        usage.UpdatedAt = DateTimeOffset.UtcNow;
        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task CommitReservationAsync(Guid ownerId, long reservedBytes, long actualBytes, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        await CommitReservationInTransactionAsync(ownerId, reservedBytes, actualBytes, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task CommitReservationInTransactionAsync(Guid ownerId, long reservedBytes, long actualBytes, CancellationToken cancellationToken)
    {
        if (reservedBytes <= 0 || actualBytes < 0 || actualBytes > reservedBytes) throw new ArgumentOutOfRangeException(nameof(actualBytes));
        var usage = await LockOrCreateUsageAsync(ownerId, cancellationToken);
        if (usage.ReservedBytes < reservedBytes) throw new InvalidOperationException("Storage quota reservation is missing.");
        usage.ReservedBytes -= reservedBytes;
        usage.UsedBytes = checked(usage.UsedBytes + actualBytes);
        usage.Version++;
        usage.UpdatedAt = DateTimeOffset.UtcNow;
        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task ReleaseReservationAsync(Guid ownerId, long reservedBytes, CancellationToken cancellationToken)
    {
        if (reservedBytes <= 0) return;
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var usage = await LockOrCreateUsageAsync(ownerId, cancellationToken);
        usage.ReservedBytes = Math.Max(0, usage.ReservedBytes - reservedBytes);
        usage.Version++;
        usage.UpdatedAt = DateTimeOffset.UtcNow;
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task AddBytesAsync(Guid ownerId, long bytes, CancellationToken cancellationToken)
    {
        if (bytes < 0) throw new ArgumentOutOfRangeException(nameof(bytes));
        await database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "UserStorageUsage" ("OwnerId", "UsedBytes", "ReservedBytes", "Version", "UpdatedAt")
            VALUES ({ownerId}, 0, 0, 1, now())
            ON CONFLICT ("OwnerId") DO NOTHING
            """, cancellationToken);
        var usage = await database.UserStorageUsages
            .FromSqlInterpolated($"SELECT * FROM \"UserStorageUsage\" WHERE \"OwnerId\" = {ownerId} FOR UPDATE")
            .SingleAsync(cancellationToken);
        var maximumBytes = checked((long)options.Limits.MaxStoredBytesPerUserMiB * 1024 * 1024);
        if (checked(usage.UsedBytes + usage.ReservedBytes + bytes) > maximumBytes)
            throw new DocresaApiException(StatusCodes.Status413PayloadTooLarge, "storage_quota_exceeded", "فضای ذخیره‌سازی حساب کافی نیست.");
        usage.UsedBytes = checked(usage.UsedBytes + bytes);
        usage.Version = checked(usage.Version + 1);
        usage.UpdatedAt = DateTimeOffset.UtcNow;
        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveBytesAsync(Guid ownerId, long bytes, CancellationToken cancellationToken)
    {
        if (bytes < 0) throw new ArgumentOutOfRangeException(nameof(bytes));
        var usage = await database.UserStorageUsages
            .FromSqlInterpolated($"SELECT * FROM \"UserStorageUsage\" WHERE \"OwnerId\" = {ownerId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
        if (usage is null) return;
        usage.UsedBytes = Math.Max(0, usage.UsedBytes - bytes);
        usage.Version++;
        usage.UpdatedAt = DateTimeOffset.UtcNow;
        await database.SaveChangesAsync(cancellationToken);
    }

    private async Task<UserStorageUsage> LockOrCreateUsageAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        await database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "UserStorageUsage" ("OwnerId", "UsedBytes", "ReservedBytes", "Version", "UpdatedAt")
            VALUES ({ownerId}, 0, 0, 1, now())
            ON CONFLICT ("OwnerId") DO NOTHING
            """, cancellationToken);
        return await database.UserStorageUsages
            .FromSqlInterpolated($"SELECT * FROM \"UserStorageUsage\" WHERE \"OwnerId\" = {ownerId} FOR UPDATE")
            .SingleAsync(cancellationToken);
    }
}
