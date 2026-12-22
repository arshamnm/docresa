using Docresa.Api.Infrastructure;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Docresa.Api.Services;

public sealed class DocumentQuotaService(DocresaDbContext database, DocresaOptions options)
{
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
}
