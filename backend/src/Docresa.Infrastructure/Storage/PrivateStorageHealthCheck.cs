using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Docresa.Infrastructure.Storage;

public sealed class PrivateStorageHealthCheck(IPrivateFileStore fileStore, long minimumFreeBytes) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!await fileStore.CheckWritableAsync(cancellationToken))
                return HealthCheckResult.Unhealthy("Private storage is not writable.");
            if (fileStore.GetAvailableBytes(PrivateStorageArea.Staging) < minimumFreeBytes)
                return HealthCheckResult.Unhealthy("Private storage is below its free-space reserve.");
            return HealthCheckResult.Healthy();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return HealthCheckResult.Unhealthy("Private storage check failed.");
        }
    }
}
