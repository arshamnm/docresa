namespace Docresa.Infrastructure.Persistence;

public sealed class Batch
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public Guid DocumentRevisionId { get; set; }
    public Guid DatasetRevisionId { get; set; }
    public string DocumentTitleSnapshot { get; set; } = string.Empty;
    public string DatasetNameSnapshot { get; set; } = string.Empty;
    public string SelectedRowsJson { get; set; } = "[]";
    public string BindingsJson { get; set; } = "[]";
    public string OutputOptionsJson { get; set; } = "{}";
    public string FontReleaseId { get; set; } = string.Empty;
    public string RendererReleaseId { get; set; } = string.Empty;
    public string Status { get; set; } = "queued";
    public int RequestedCount { get; set; }
    public int SucceededCount { get; set; }
    public int FailedCount { get; set; }
    public int CanceledCount { get; set; }
    public long ReservedBytes { get; set; }
    public long Version { get; set; } = 1;
    public DateTimeOffset? CancelRequestedAt { get; set; }
    public string? TerminalErrorCode { get; set; }
    public Guid? LeaseToken { get; set; }
    public string? LeaseOwner { get; set; }
    public DateTimeOffset? LeaseExpiresAt { get; set; }
    public int AcquisitionCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset RetainUntil { get; set; }
}
