using Docresa.Infrastructure.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Docresa.Infrastructure.Persistence;

public static class DocresaPersistenceServiceCollectionExtensions
{
    public static IServiceCollection AddDocresaPersistence(this IServiceCollection services, string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Database.ConnectionString must be supplied through DOCRESA_SECRETS_FILE.");
        }

        services.AddDbContext<DocresaDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<DocumentOwnershipService>();
        services.AddScoped<DesignImportLeaseService>();
        services.AddSingleton(new WorkerIdentity(
            Environment.GetEnvironmentVariable("DOCRESA_WORKER_ID") ?? $"{Environment.MachineName}-{Environment.ProcessId}",
            typeof(DocresaDbContext).Assembly.GetName().Version?.ToString(3) ?? "0.0.0"));
        return services;
    }
}

public sealed record WorkerIdentity(string WorkerId, string ReleaseVersion);
