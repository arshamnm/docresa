namespace Docresa.Infrastructure.Persistence;

public sealed class DocumentRevision
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public Guid DocumentId { get; set; }
    public int RevisionNumber { get; set; }
    public long DocumentVersion { get; set; } = 1;
    public string SchemaVersion { get; set; } = string.Empty;
    public string DesignJson { get; set; } = "{}";
    public long SerializedBytes { get; set; }
    public string ContentChecksum { get; set; } = string.Empty;
    public Guid? ClientSaveId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
