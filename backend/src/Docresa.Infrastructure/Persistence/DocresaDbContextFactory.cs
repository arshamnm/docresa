using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Docresa.Infrastructure.Persistence;

public sealed class DocresaDbContextFactory : IDesignTimeDbContextFactory<DocresaDbContext>
{
    public DocresaDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("DOCRESA_EF_CONNECTION_STRING")
            ?? "Host=127.0.0.1;Port=5432;Database=docresa;Username=docresa;Password=design-time-only";
        var options = new DbContextOptionsBuilder<DocresaDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        return new DocresaDbContext(options);
    }
}
