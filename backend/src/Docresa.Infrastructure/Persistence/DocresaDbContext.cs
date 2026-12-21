using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Docresa.Infrastructure.Persistence;

public sealed class DocresaDbContext(DbContextOptions<DocresaDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<WorkerHeartbeat> WorkerHeartbeats => Set<WorkerHeartbeat>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<AppUser>(entity =>
        {
            entity.Property(user => user.DisplayName).HasMaxLength(120).IsRequired();
            entity.Property(user => user.AccountState).HasMaxLength(32).IsRequired();
            entity.ToTable(table => table.HasCheckConstraint("CK_AspNetUsers_AccountState", "\"AccountState\" IN ('active', 'deletion_pending')"));
        });
        builder.Entity<WorkerHeartbeat>(entity =>
        {
            entity.ToTable("WorkerHeartbeat", table => table.HasCheckConstraint("CK_WorkerHeartbeat_HealthCode", "length(\"HealthCode\") BETWEEN 1 AND 64"));
            entity.HasKey(row => row.WorkerId);
            entity.Property(row => row.WorkerId).HasMaxLength(128);
            entity.Property(row => row.ReleaseVersion).HasMaxLength(64).IsRequired();
            entity.Property(row => row.ConfigVersion).HasMaxLength(64).IsRequired();
            entity.Property(row => row.HealthCode).HasMaxLength(64).IsRequired();
        });
    }
}
