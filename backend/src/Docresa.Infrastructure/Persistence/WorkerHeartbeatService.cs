using Microsoft.Extensions.DependencyInjection;
using Docresa.Infrastructure.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Docresa.Infrastructure.Persistence;

public sealed class WorkerHeartbeatService(
    IServiceScopeFactory scopeFactory,
    WorkerIdentity identity,
    IOptions<DocresaOptions> options,
    ILogger<WorkerHeartbeatService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(options.Value.Worker.HeartbeatSeconds);
        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var database = scope.ServiceProvider.GetRequiredService<DocresaDbContext>();
                var row = await database.WorkerHeartbeats.FindAsync([identity.WorkerId], stoppingToken);
                if (row is null)
                {
                    row = new WorkerHeartbeat { WorkerId = identity.WorkerId };
                    database.WorkerHeartbeats.Add(row);
                }
                row.ReleaseVersion = identity.ReleaseVersion;
                row.ConfigVersion = options.Value.ConfigVersion;
                row.LastHeartbeatAt = DateTimeOffset.UtcNow;
                row.HealthCode = "healthy";
                await database.SaveChangesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Worker heartbeat write failed.");
                throw;
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
