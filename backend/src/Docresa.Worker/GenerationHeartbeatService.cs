using Docresa.Infrastructure.Persistence;
using Docresa.Worker.Rendering;
using Microsoft.EntityFrameworkCore;

namespace Docresa.Worker;

/// <summary>Reports generation readiness separately from general worker heartbeat availability.</summary>
public sealed class GenerationHeartbeatService(IServiceScopeFactory scopes, WorkerRenderCapture renderer,
    WorkerIdentity identity, ILogger<GenerationHeartbeatService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var database = scope.ServiceProvider.GetRequiredService<DocresaDbContext>();
                var row = await database.WorkerHeartbeats.FindAsync([identity.WorkerId], stoppingToken);
                if (row is not null)
                {
                    row.GenerationHealthCode = renderer.CheckGenerationReadiness();
                    await database.SaveChangesAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Generation readiness heartbeat update failed.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
