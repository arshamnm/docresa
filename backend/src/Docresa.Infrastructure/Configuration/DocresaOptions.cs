namespace Docresa.Infrastructure.Configuration;

public sealed class DocresaOptions
{
    public string ConfigVersion { get; set; } = string.Empty;
    public SiteOptions Site { get; set; } = new();
    public AccountOptions Accounts { get; set; } = new();
    public ProcessingOptions Processing { get; set; } = new();
    public LimitOptions Limits { get; set; } = new();
    public WorkerOptions Worker { get; set; } = new();
    public RetentionOptions Retention { get; set; } = new();
    public OutputOptions Output { get; set; } = new();
    public DatabaseSecrets Database { get; set; } = new();
    public StorageSecrets Storage { get; set; } = new();
    public IdentitySecrets Identity { get; set; } = new();
    public SmtpSecrets Smtp { get; set; } = new();

    public void CopyFrom(DocresaOptions source)
    {
        ConfigVersion = source.ConfigVersion;
        Site = source.Site;
        Accounts = source.Accounts;
        Processing = source.Processing;
        Limits = source.Limits;
        Worker = source.Worker;
        Retention = source.Retention;
        Output = source.Output;
        Database = source.Database;
        Storage = source.Storage;
        Identity = source.Identity;
        Smtp = source.Smtp;
    }
}

public sealed class SiteOptions
{
    public string PublicOrigin { get; set; } = string.Empty;
    public string DisplayTimeZone { get; set; } = string.Empty;
}

public sealed class AccountOptions
{
    public bool RegistrationEnabled { get; set; }
    public bool RequireConfirmedEmail { get; set; }
    public bool RecoveryEnabled { get; set; }
    public bool PublicBeta { get; set; }
}

public sealed class ProcessingOptions
{
    public bool BatchAdmissionEnabled { get; set; }
    public bool DesignImportAdmissionEnabled { get; set; }
}

public sealed class LimitOptions
{
    public int DesignUploadMiB { get; set; }
    public int ImageUploadMiB { get; set; }
    public int SvgUploadMiB { get; set; }
    public int DatasetUploadMiB { get; set; }
    public int DocumentJsonMiB { get; set; }
    public int DatasetJsonMiB { get; set; }
    public int MaxElements { get; set; }
    public int MaxGroupDepth { get; set; }
    public int MaxVariables { get; set; }
    public int MaxRows { get; set; }
    public int MaxColumns { get; set; }
    public int MaxCellCharacters { get; set; }
    public int MaxTextCharacters { get; set; }
    public int MaxImageMegapixels { get; set; }
    public int MaxOutputMegapixels { get; set; }
    public int MaxArchiveEntries { get; set; }
    public int MaxExpandedArchiveMiB { get; set; }
    public int MaxExpansionRatio { get; set; }
    public int MaxDecodedImportMiB { get; set; }
    public int MaxActiveBatchesPerUser { get; set; }
    public int MaxActiveImportsPerUser { get; set; }
    public int MaxQueuedBatchesGlobal { get; set; }
    public int MaxStoredBytesPerUserMiB { get; set; }
    public int MaxArtifactMiB { get; set; }
    public int MaxBatchScratchMiB { get; set; }
    public int MinFreeStorageMiB { get; set; }
    public int MaxDocumentsPerUser { get; set; }
    public int MaxDatasetsPerUser { get; set; }
    public int MaxImportsPerUserPerHour { get; set; }
    public int MaxBatchesPerUserPerHour { get; set; }
}

public sealed class WorkerOptions
{
    public int MaxConcurrentBatches { get; set; }
    public int MaxConcurrentItems { get; set; }
    public int PollSeconds { get; set; }
    public int HeartbeatSeconds { get; set; }
    public int LeaseSeconds { get; set; }
    public int MaxLeaseAcquisitions { get; set; }
    public int MaxItemAttempts { get; set; }
    public int RenderTimeoutSeconds { get; set; }
    public int ImportTimeoutSeconds { get; set; }
    public int CleanupIntervalMinutes { get; set; }
}

public sealed class RetentionOptions
{
    public int ArtifactsHours { get; set; }
    public int BatchMetadataDays { get; set; }
    public int ImportSessionHours { get; set; }
    public int UnreferencedAssetGraceHours { get; set; }
    public int UnpinnedRevisionDays { get; set; }
    public int KeepRecentUnpinnedRevisions { get; set; }
    public int AccountPurgeHours { get; set; }
}

public sealed class OutputOptions
{
    public int DefaultDpi { get; set; }
    public List<int> AllowedDpi { get; set; } = [];
    public int JpegQuality { get; set; }
    public string JpegBackground { get; set; } = string.Empty;
}

public sealed class DatabaseSecrets
{
    public string ConnectionString { get; set; } = string.Empty;
}

public sealed class StorageSecrets
{
    public string RootPath { get; set; } = string.Empty;
    public string TemporaryRootPath { get; set; } = string.Empty;
}

public sealed class IdentitySecrets
{
    public string KeyRingPath { get; set; } = string.Empty;
    public string KeyEncryptionCertificatePath { get; set; } = string.Empty;
    public string KeyEncryptionCertificatePassword { get; set; } = string.Empty;
}

public sealed class SmtpSecrets
{
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromAddress { get; set; } = string.Empty;
    public string DevelopmentSinkPath { get; set; } = string.Empty;
}

public sealed class DocresaSecrets
{
    public DatabaseSecrets Database { get; set; } = new();
    public StorageSecrets Storage { get; set; } = new();
    public IdentitySecrets Identity { get; set; } = new();
    public SmtpSecrets Smtp { get; set; } = new();
}
