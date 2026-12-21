using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Docresa.Infrastructure.Storage;

public static class DocresaStorageServiceCollectionExtensions
{
    public static IServiceCollection AddDocresaPrivateStorage(
        this IServiceCollection services,
        string privateRoot,
        string temporaryRoot,
        long minimumFreeBytes)
    {
        if (minimumFreeBytes < 0) throw new ArgumentOutOfRangeException(nameof(minimumFreeBytes));
        var store = new PrivateFileStore(privateRoot, temporaryRoot);
        services.AddSingleton<IPrivateFileStore>(store);
        services.AddHealthChecks().AddCheck(
            "private_storage",
            new PrivateStorageHealthCheck(store, minimumFreeBytes),
            failureStatus: HealthStatus.Unhealthy,
            tags: ["ready"]);
        return services;
    }
}
