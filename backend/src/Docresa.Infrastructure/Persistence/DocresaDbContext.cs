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
    public DbSet<Dataset> Datasets => Set<Dataset>();
    public DbSet<DatasetRevision> DatasetRevisions => Set<DatasetRevision>();
    public DbSet<DatasetImport> DatasetImports => Set<DatasetImport>();
    public DbSet<Batch> Batches => Set<Batch>();
    public DbSet<BatchSubmission> BatchSubmissions => Set<BatchSubmission>();
    public DbSet<BatchItem> BatchItems => Set<BatchItem>();
    public DbSet<Artifact> Artifacts => Set<Artifact>();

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
            entity.ToTable("WorkerHeartbeat", table =>
            {
                table.HasCheckConstraint("CK_WorkerHeartbeat_HealthCode", "length(\"HealthCode\") BETWEEN 1 AND 64");
                table.HasCheckConstraint("CK_WorkerHeartbeat_GenerationHealthCode", "length(\"GenerationHealthCode\") BETWEEN 1 AND 64");
            });
            entity.HasKey(row => row.WorkerId);
            entity.Property(row => row.WorkerId).HasMaxLength(128);
            entity.Property(row => row.ReleaseVersion).HasMaxLength(64).IsRequired();
            entity.Property(row => row.ConfigVersion).HasMaxLength(64).IsRequired();
            entity.Property(row => row.HealthCode).HasMaxLength(64).IsRequired();
            entity.Property(row => row.GenerationHealthCode).HasMaxLength(64).HasDefaultValue("not_started").IsRequired();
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
            entity.HasAlternateKey(row => new { row.OwnerId, row.Id });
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
        builder.Entity<Dataset>(entity =>
        {
            entity.ToTable("Dataset", table =>
            {
                table.HasCheckConstraint("CK_Dataset_Name", "length(btrim(\"Name\")) BETWEEN 1 AND 200");
                table.HasCheckConstraint("CK_Dataset_Version", "\"Version\" > 0");
            });
            entity.HasKey(row => row.Id);
            entity.HasAlternateKey(row => new { row.OwnerId, row.Id });
            entity.Property(row => row.Name).HasMaxLength(200).IsRequired();
            entity.Property(row => row.Version).IsConcurrencyToken();
            entity.HasIndex(row => new { row.OwnerId, row.UpdatedAt }).IsDescending(false, true).HasDatabaseName("IX_Dataset_Owner_Updated");
            entity.HasOne<AppUser>().WithMany().HasForeignKey(row => row.OwnerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Document>().WithMany()
                .HasForeignKey(row => new { row.OwnerId, row.SourceDocumentId })
                .HasPrincipalKey(row => new { row.OwnerId, row.Id })
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_Dataset_Document_Source");
            entity.HasOne<DatasetRevision>().WithOne()
                .HasForeignKey<Dataset>(row => new { row.OwnerId, DatasetId = row.Id, RevisionId = row.CurrentRevisionId })
                .HasPrincipalKey<DatasetRevision>(row => new { row.OwnerId, row.DatasetId, RevisionId = row.Id })
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_Dataset_CurrentRevision");
        });
        builder.Entity<DatasetRevision>(entity =>
        {
            entity.ToTable("DatasetRevision", table =>
            {
                table.HasCheckConstraint("CK_DatasetRevision_Number", "\"RevisionNumber\" > 0");
                table.HasCheckConstraint("CK_DatasetRevision_DatasetVersion", "\"DatasetVersion\" > 0");
                table.HasCheckConstraint("CK_DatasetRevision_Counts", "\"ColumnCount\" >= 0 AND \"RowCount\" >= 0");
                table.HasCheckConstraint("CK_DatasetRevision_Bytes", "\"SerializedBytes\" > 0");
                table.HasCheckConstraint("CK_DatasetRevision_Checksum", "\"ContentChecksum\" ~ '^[0-9a-f]{64}$'");
            });
            entity.HasKey(row => row.Id);
            entity.HasAlternateKey(row => new { row.OwnerId, row.DatasetId, row.Id });
            entity.HasAlternateKey(row => new { row.OwnerId, row.Id });
            entity.Property(row => row.DatasetVersion).IsConcurrencyToken();
            entity.Property(row => row.DataJson).HasColumnType("jsonb").IsRequired();
            entity.Property(row => row.ContentChecksum).HasMaxLength(64).IsRequired();
            entity.HasIndex(row => new { row.DatasetId, row.RevisionNumber }).IsUnique();
            entity.HasIndex(row => new { row.DatasetId, row.ClientSaveId }).IsUnique().HasFilter("\"ClientSaveId\" IS NOT NULL");
            entity.HasOne<Dataset>().WithMany()
                .HasForeignKey(row => new { row.OwnerId, row.DatasetId })
                .HasPrincipalKey(row => new { row.OwnerId, row.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<DatasetImport>(entity =>
        {
            entity.ToTable("DatasetImport", table =>
            {
                table.HasCheckConstraint("CK_DatasetImport_State", "\"State\" IN ('inspected', 'parsed', 'committed', 'canceled', 'failed')");
                table.HasCheckConstraint("CK_DatasetImport_Version", "\"Version\" > 0");
                table.HasCheckConstraint("CK_DatasetImport_SourceBytes", "\"SourceBytes\" > 0");
            });
            entity.HasKey(row => row.Id);
            entity.HasAlternateKey(row => new { row.OwnerId, row.Id });
            entity.Property(row => row.FileName).HasMaxLength(255).IsRequired();
            entity.Property(row => row.MediaType).HasMaxLength(128).IsRequired();
            entity.Property(row => row.WorksheetDescriptorsJson).HasColumnType("jsonb").IsRequired();
            entity.Property(row => row.ParsedDataJson).HasColumnType("jsonb");
            entity.Property(row => row.ReportJson).HasColumnType("jsonb").IsRequired();
            entity.Property(row => row.State).HasMaxLength(24).IsRequired();
            entity.Property(row => row.SelectedWorksheetName).HasMaxLength(255);
            entity.Property(row => row.SelectedDelimiter).HasMaxLength(8);
            entity.HasIndex(row => new { row.OwnerId, row.UpdatedAt }).IsDescending(false, true);
            entity.HasIndex(row => new { row.State, row.ExpiresAt, row.CreatedAt });
            entity.HasOne<AppUser>().WithMany().HasForeignKey(row => row.OwnerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Asset>().WithMany()
                .HasForeignKey(row => new { row.OwnerId, row.SourceAssetId })
                .HasPrincipalKey(row => new { row.OwnerId, row.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Dataset>().WithMany()
                .HasForeignKey(row => new { row.OwnerId, row.ResultingDatasetId })
                .HasPrincipalKey(row => new { row.OwnerId, row.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<DatasetRevision>().WithMany()
                .HasForeignKey(row => new { row.OwnerId, DatasetId = row.ResultingDatasetId, RevisionId = row.ResultingRevisionId })
                .HasPrincipalKey(row => new { row.OwnerId, row.DatasetId, RevisionId = row.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<Batch>(entity =>
        {
            entity.ToTable("Batch", table =>
            {
                table.HasCheckConstraint("CK_Batch_State", "\"Status\" IN ('queued', 'running', 'completed', 'partially_completed', 'failed', 'canceled')");
                table.HasCheckConstraint("CK_Batch_Counts", "\"RequestedCount\" >= 0 AND \"SucceededCount\" >= 0 AND \"FailedCount\" >= 0 AND \"CanceledCount\" >= 0 AND \"SucceededCount\" + \"FailedCount\" + \"CanceledCount\" <= \"RequestedCount\"");
                table.HasCheckConstraint("CK_Batch_Reservation", "\"ReservedBytes\" >= 0");
                table.HasCheckConstraint("CK_Batch_Version", "\"Version\" > 0 AND \"AcquisitionCount\" >= 0");
                table.HasCheckConstraint("CK_Batch_Lease", "(\"Status\" = 'running' AND \"LeaseToken\" IS NOT NULL AND \"LeaseOwner\" IS NOT NULL AND \"LeaseExpiresAt\" IS NOT NULL) OR (\"Status\" <> 'running' AND \"LeaseToken\" IS NULL AND \"LeaseOwner\" IS NULL AND \"LeaseExpiresAt\" IS NULL)");
            });
            entity.HasKey(row => row.Id);
            entity.HasAlternateKey(row => new { row.OwnerId, row.Id });
            entity.Property(row => row.Version).IsConcurrencyToken();
            entity.Property(row => row.DocumentTitleSnapshot).HasMaxLength(200).IsRequired();
            entity.Property(row => row.DatasetNameSnapshot).HasMaxLength(200).IsRequired();
            entity.Property(row => row.SelectedRowsJson).HasColumnType("jsonb").IsRequired();
            entity.Property(row => row.BindingsJson).HasColumnType("jsonb").IsRequired();
            entity.Property(row => row.OutputOptionsJson).HasColumnType("jsonb").IsRequired();
            entity.Property(row => row.FontReleaseId).HasMaxLength(64).IsRequired();
            entity.Property(row => row.RendererReleaseId).HasMaxLength(64).IsRequired();
            entity.Property(row => row.Status).HasMaxLength(32).IsRequired();
            entity.Property(row => row.LeaseOwner).HasMaxLength(128);
            entity.Property(row => row.TerminalErrorCode).HasMaxLength(64);
            entity.HasIndex(row => new { row.OwnerId, row.UpdatedAt }).IsDescending(false, true);
            entity.HasIndex(row => new { row.Status, row.LeaseExpiresAt, row.CreatedAt });
            entity.HasIndex(row => row.OwnerId).IsUnique().HasFilter("\"Status\" IN ('queued', 'running')")
                .HasDatabaseName("IX_Batch_OneActivePerOwner");
            entity.HasOne<AppUser>().WithMany().HasForeignKey(row => row.OwnerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<DocumentRevision>().WithMany()
                .HasForeignKey(row => new { row.OwnerId, row.DocumentRevisionId })
                .HasPrincipalKey(row => new { row.OwnerId, row.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<DatasetRevision>().WithMany()
                .HasForeignKey(row => new { row.OwnerId, row.DatasetRevisionId })
                .HasPrincipalKey(row => new { row.OwnerId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<BatchSubmission>(entity =>
        {
            entity.ToTable("BatchSubmission", table =>
                table.HasCheckConstraint("CK_BatchSubmission_Fingerprint", "\"PayloadFingerprint\" ~ '^[0-9a-f]{64}$'"));
            entity.HasKey(row => row.Id);
            entity.Property(row => row.PayloadFingerprint).HasMaxLength(64).IsRequired();
            entity.HasIndex(row => new { row.OwnerId, row.IdempotencyKey }).IsUnique();
            entity.HasIndex(row => row.BatchId).IsUnique();
            entity.HasOne<AppUser>().WithMany().HasForeignKey(row => row.OwnerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Batch>().WithOne()
                .HasForeignKey<BatchSubmission>(row => new { row.OwnerId, row.BatchId })
                .HasPrincipalKey<Batch>(row => new { row.OwnerId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<BatchItem>(entity =>
        {
            entity.ToTable("BatchItem", table =>
            {
                table.HasCheckConstraint("CK_BatchItem_State", "\"Status\" IN ('pending', 'running', 'succeeded', 'failed', 'canceled')");
                table.HasCheckConstraint("CK_BatchItem_Counts", "\"RowIndex\" >= 0 AND \"AttemptCount\" >= 0 AND (\"ByteSize\" IS NULL OR \"ByteSize\" > 0)");
                table.HasCheckConstraint("CK_BatchItem_Checksum", "\"Checksum\" IS NULL OR \"Checksum\" ~ '^[0-9a-f]{64}$'");
            });
            entity.HasKey(row => row.Id);
            entity.HasAlternateKey(row => new { row.OwnerId, row.Id });
            entity.Property(row => row.OutputName).HasMaxLength(160).IsRequired();
            entity.Property(row => row.Status).HasMaxLength(24).IsRequired();
            entity.Property(row => row.ErrorCode).HasMaxLength(64);
            entity.Property(row => row.TemporaryOutputKey).HasMaxLength(256);
            entity.Property(row => row.Checksum).HasMaxLength(64);
            entity.HasIndex(row => new { row.BatchId, row.RowIndex }).IsUnique();
            entity.HasIndex(row => new { row.BatchId, row.OutputName }).IsUnique();
            entity.HasIndex(row => new { row.BatchId, row.Status });
            entity.HasOne<Batch>().WithMany()
                .HasForeignKey(row => new { row.OwnerId, row.BatchId })
                .HasPrincipalKey(row => new { row.OwnerId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<Artifact>(entity =>
        {
            entity.ToTable("Artifact", table =>
            {
                table.HasCheckConstraint("CK_Artifact_ByteSize", "\"ByteSize\" > 0");
                table.HasCheckConstraint("CK_Artifact_Checksum", "\"Checksum\" ~ '^[0-9a-f]{64}$'");
                table.HasCheckConstraint("CK_Artifact_MediaType", "\"MediaType\" = 'application/zip'");
            });
            entity.HasKey(row => row.Id);
            entity.HasAlternateKey(row => new { row.OwnerId, row.Id });
            entity.Property(row => row.StorageKey).HasMaxLength(256).IsRequired();
            entity.Property(row => row.MediaType).HasMaxLength(128).IsRequired();
            entity.Property(row => row.Checksum).HasMaxLength(64).IsRequired();
            entity.HasIndex(row => row.StorageKey).IsUnique();
            entity.HasIndex(row => row.BatchId).IsUnique();
            entity.HasIndex(row => new { row.ExpiresAt, row.DeletedAt });
            entity.HasOne<Batch>().WithOne()
                .HasForeignKey<Artifact>(row => new { row.OwnerId, row.BatchId })
                .HasPrincipalKey<Batch>(row => new { row.OwnerId, row.Id }).OnDelete(DeleteBehavior.Restrict);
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
