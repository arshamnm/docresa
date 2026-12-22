namespace Docresa.Infrastructure.Persistence;

public sealed class DesignImport
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public Guid SourceAssetId { get; set; }
    public string DetectedFormat { get; set; } = string.Empty;
    public string State { get; set; } = "queued";
    public string? NormalizedDraftJson { get; set; }
    public string ReportJson { get; set; } = "{}";
    public Guid? ResultingDocumentId { get; set; }
    public string? ErrorCode { get; set; }
    public long Version { get; set; } = 1;
    public Guid? LeaseToken { get; set; }
    public string? LeaseOwner { get; set; }
    public DateTimeOffset? LeaseExpiresAt { get; set; }
    public int AcquisitionCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}
