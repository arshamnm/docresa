using System.Data.Common;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Docresa.Api.Infrastructure;

public sealed class DocresaReadinessHealthCheck(
    IServiceScopeFactory scopeFactory,
    IOptions<DocresaOptions> options) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider.GetService<DocresaDbContext>();
        if (database is null)
            return HealthCheckResult.Unhealthy("Database is not configured.");

        try
        {
            if (!await database.Database.CanConnectAsync(cancellationToken))
                return HealthCheckResult.Unhealthy("Database is unavailable.");
            if ((await database.Database.GetPendingMigrationsAsync(cancellationToken)).Any())
                return HealthCheckResult.Unhealthy("Database schema is not current.");
            if (options.Value.Processing.BatchAdmissionEnabled)
            {
                var latest = await database.WorkerHeartbeats.AsNoTracking()
                    .Select(row => (DateTimeOffset?)row.LastHeartbeatAt)
                    .MaxAsync(cancellationToken);
                var maximumAge = TimeSpan.FromSeconds(options.Value.Worker.HeartbeatSeconds * 3L);
                if (latest is null || DateTimeOffset.UtcNow - latest > maximumAge)
                    return HealthCheckResult.Unhealthy("Worker heartbeat is not current.");
            }
            return HealthCheckResult.Healthy();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            return HealthCheckResult.Unhealthy("Database readiness check failed.");
        }
    }
}
