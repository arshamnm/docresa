using Docresa.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;

namespace Docresa.IntegrationTests;

public sealed class WorkerHeartbeatTests
{
    [Fact]
    public async Task MigrationAndWorkerWriteHeartbeatInIsolatedSchema()
    {
        var connectionString = Environment.GetEnvironmentVariable("DOCRESA_TEST_CONNECTION_STRING");
        Assert.False(string.IsNullOrWhiteSpace(connectionString),
            "Set DOCRESA_TEST_CONNECTION_STRING to an isolated PostgreSQL 17 database before running integration tests.");

        var schema = $"docresa_test_{Guid.NewGuid():N}";
        var admin = new NpgsqlConnectionStringBuilder(connectionString!);
        await using (var connection = new NpgsqlConnection(admin.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE SCHEMA \"{schema}\"", connection);
            await command.ExecuteNonQueryAsync();
        }

        try
        {
            var scoped = new NpgsqlConnectionStringBuilder(connectionString!) { SearchPath = schema };
            var services = new ServiceCollection();
            services.AddDbContext<DocresaDbContext>(options => options.UseNpgsql(scoped.ConnectionString));
            var identity = new WorkerIdentity("integration-worker", "1.0.0");
            services.AddSingleton(identity);
            await using var provider = services.BuildServiceProvider();
            await using (var scope = provider.CreateAsyncScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<DocresaDbContext>();
                await database.Database.MigrateAsync();
            }

            var options = Options.Create(new Docresa.Infrastructure.Configuration.DocresaOptions
            {
                ConfigVersion = "test-v1",
                Worker = new Docresa.Infrastructure.Configuration.WorkerOptions { HeartbeatSeconds = 1 }
            });
            using var heartbeat = new WorkerHeartbeatService(
                provider.GetRequiredService<IServiceScopeFactory>(),
                identity,
                options,
                NullLogger<WorkerHeartbeatService>.Instance);
            await heartbeat.StartAsync(CancellationToken.None);
            WorkerHeartbeat? stored = null;
            for (var attempt = 0; attempt < 20 && stored is null; attempt++)
            {
                await using var verifyScope = provider.CreateAsyncScope();
                stored = await verifyScope.ServiceProvider.GetRequiredService<DocresaDbContext>()
                    .WorkerHeartbeats.SingleOrDefaultAsync(row => row.WorkerId == identity.WorkerId);
                if (stored is null) await Task.Delay(100);
            }
            await heartbeat.StopAsync(CancellationToken.None);

            Assert.NotNull(stored);
            Assert.Equal("test-v1", stored.ConfigVersion);
            Assert.Equal("healthy", stored.HealthCode);
            Assert.True(stored.LastHeartbeatAt > DateTimeOffset.UtcNow.AddMinutes(-1));
        }
        finally
        {
            await using var connection = new NpgsqlConnection(admin.ConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE", connection);
            await command.ExecuteNonQueryAsync();
        }
    }
}
