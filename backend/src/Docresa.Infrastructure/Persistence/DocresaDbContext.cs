using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Docresa.Infrastructure.Persistence;

public sealed class DocresaDbContext(DbContextOptions<DocresaDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<WorkerHeartbeat> WorkerHeartbeats => Set<WorkerHeartbeat>();
    public DbSet<UserStorageUsage> UserStorageUsages => Set<UserStorageUsage>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentRevision> DocumentRevisions => Set<DocumentRevision>();
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<DocumentRevisionAsset> DocumentRevisionAssets => Set<DocumentRevisionAsset>();
    public DbSet<DesignImport> DesignImports => Set<DesignImport>();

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
        builder.Entity<UserStorageUsage>(entity =>
        {
            entity.ToTable("UserStorageUsage", table =>
            {
                table.HasCheckConstraint("CK_UserStorageUsage_Nonnegative", "\"UsedBytes\" >= 0 AND \"ReservedBytes\" >= 0");
                table.HasCheckConstraint("CK_UserStorageUsage_Version", "\"Version\" > 0");
            });
            entity.HasKey(row => row.OwnerId);
            entity.HasOne<AppUser>().WithOne().HasForeignKey<UserStorageUsage>(row => row.OwnerId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<Document>(entity =>
        {
            entity.ToTable("Document", table =>
            {
                table.HasCheckConstraint("CK_Document_Title", "length(btrim(\"Title\")) BETWEEN 1 AND 200");
                table.HasCheckConstraint("CK_Document_Version", "\"Version\" > 0");
            });
            entity.HasKey(row => row.Id);
            entity.HasAlternateKey(row => new { row.OwnerId, row.Id });
            entity.Property(row => row.Title).HasMaxLength(200).IsRequired();
            entity.HasIndex(row => new { row.OwnerId, row.UpdatedAt }).IsDescending(false, true).HasDatabaseName("IX_Document_Owner_Updated");
            entity.HasOne<AppUser>().WithMany().HasForeignKey(row => row.OwnerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<DocumentRevision>().WithOne()
                .HasForeignKey<Document>(row => new { row.OwnerId, DocumentId = row.Id, RevisionId = row.CurrentRevisionId })
                .HasPrincipalKey<DocumentRevision>(row => new { row.OwnerId, row.DocumentId, RevisionId = row.Id })
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_Document_CurrentRevision");
        });
        builder.Entity<DocumentRevision>(entity =>
        {
            entity.ToTable("DocumentRevision", table =>
            {
                table.HasCheckConstraint("CK_DocumentRevision_Number", "\"RevisionNumber\" > 0");
                table.HasCheckConstraint("CK_DocumentRevision_DocumentVersion", "\"DocumentVersion\" > 0");
                table.HasCheckConstraint("CK_DocumentRevision_Bytes", "\"SerializedBytes\" > 0");
                table.HasCheckConstraint("CK_DocumentRevision_Checksum", "\"ContentChecksum\" ~ '^[0-9a-f]{64}$'");
            });
            entity.HasKey(row => row.Id);
            entity.HasAlternateKey(row => new { row.OwnerId, row.DocumentId, row.Id });
            entity.Property(row => row.SchemaVersion).HasMaxLength(32).IsRequired();
            entity.Property(row => row.DesignJson).HasColumnType("jsonb").IsRequired();
            entity.Property(row => row.ContentChecksum).HasMaxLength(64).IsRequired();
            entity.HasIndex(row => new { row.DocumentId, row.RevisionNumber }).IsUnique();
            entity.HasIndex(row => new { row.DocumentId, row.ClientSaveId }).IsUnique().HasFilter("\"ClientSaveId\" IS NOT NULL");
            entity.HasOne<Document>().WithMany()
                .HasForeignKey(row => new { row.OwnerId, row.DocumentId })
                .HasPrincipalKey(row => new { row.OwnerId, row.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<Asset>(entity =>
        {
            entity.ToTable("Asset", table =>
            {
                table.HasCheckConstraint("CK_Asset_ByteSize", "\"ByteSize\" > 0");
                table.HasCheckConstraint("CK_Asset_Checksum", "\"Checksum\" ~ '^[0-9a-f]{64}$'");
                table.HasCheckConstraint("CK_Asset_State", "\"State\" IN ('staging', 'ready', 'deletion_pending')");
                table.HasCheckConstraint("CK_Asset_Dimensions", "(\"Width\" IS NULL AND \"Height\" IS NULL) OR (\"Width\" > 0 AND \"Height\" > 0)");
            });
            entity.HasKey(row => row.Id);
            entity.HasAlternateKey(row => new { row.OwnerId, row.Id });
            entity.Property(row => row.StorageKey).HasMaxLength(256).IsRequired();
            entity.Property(row => row.MediaType).HasMaxLength(128).IsRequired();
            entity.Property(row => row.Checksum).HasMaxLength(64).IsRequired();
            entity.Property(row => row.State).HasMaxLength(24).IsRequired();
            entity.HasIndex(row => row.StorageKey).IsUnique();
            entity.HasIndex(row => row.DesignImportId);
            entity.HasIndex(row => new { row.OwnerId, row.CreatedAt });
            entity.HasOne<AppUser>().WithMany().HasForeignKey(row => row.OwnerId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<DesignImport>(entity =>
        {
            entity.ToTable("DesignImport", table =>
            {
                table.HasCheckConstraint("CK_DesignImport_State", "\"State\" IN ('queued', 'running', 'needs_review', 'failed', 'committed', 'canceled')");
                table.HasCheckConstraint("CK_DesignImport_Version", "\"Version\" > 0 AND \"AcquisitionCount\" >= 0");
                table.HasCheckConstraint("CK_DesignImport_Lease", "(\"State\" = 'running' AND \"LeaseToken\" IS NOT NULL AND \"LeaseOwner\" IS NOT NULL AND \"LeaseExpiresAt\" IS NOT NULL) OR (\"State\" <> 'running' AND \"LeaseToken\" IS NULL AND \"LeaseOwner\" IS NULL AND \"LeaseExpiresAt\" IS NULL)");
            });
            entity.HasKey(row => row.Id);
            entity.HasAlternateKey(row => new { row.OwnerId, row.Id });
            entity.Property(row => row.Version).IsConcurrencyToken();
            entity.Property(row => row.DetectedFormat).HasMaxLength(16).IsRequired();
            entity.Property(row => row.State).HasMaxLength(24).IsRequired();
            entity.Property(row => row.NormalizedDraftJson).HasColumnType("jsonb");
            entity.Property(row => row.ReportJson).HasColumnType("jsonb").IsRequired();
            entity.Property(row => row.ErrorCode).HasMaxLength(64);
            entity.Property(row => row.LeaseOwner).HasMaxLength(128);
            entity.HasIndex(row => new { row.OwnerId, row.UpdatedAt }).IsDescending(false, true);
            entity.HasIndex(row => new { row.State, row.LeaseExpiresAt, row.CreatedAt });
            entity.HasOne<AppUser>().WithMany().HasForeignKey(row => row.OwnerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Asset>().WithMany().HasForeignKey(row => new { row.OwnerId, row.SourceAssetId })
                .HasPrincipalKey(row => new { row.OwnerId, row.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Document>().WithMany().HasForeignKey(row => new { row.OwnerId, DocumentId = row.ResultingDocumentId })
                .HasPrincipalKey(row => new { row.OwnerId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<DocumentRevisionAsset>(entity =>
        {
            entity.ToTable("DocumentRevisionAsset");
            entity.HasKey(row => new { row.OwnerId, row.DocumentId, row.RevisionId, row.AssetId });
            entity.HasOne<DocumentRevision>().WithMany()
                .HasForeignKey(row => new { row.OwnerId, row.DocumentId, row.RevisionId })
                .HasPrincipalKey(row => new { row.OwnerId, row.DocumentId, row.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Asset>().WithMany()
                .HasForeignKey(row => new { row.OwnerId, row.AssetId })
                .HasPrincipalKey(row => new { row.OwnerId, row.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
