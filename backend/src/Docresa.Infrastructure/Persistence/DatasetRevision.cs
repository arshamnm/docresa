namespace Docresa.Infrastructure.Persistence;

public sealed class DatasetRevision
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public Guid DatasetId { get; set; }
    public int RevisionNumber { get; set; }
    public long DatasetVersion { get; set; } = 1;
    public string DataJson { get; set; } = "{\"schemaVersion\":1,\"columns\":[],\"rows\":[]}";
    public int ColumnCount { get; set; }
    public int RowCount { get; set; }
    public long SerializedBytes { get; set; }
    public string ContentChecksum { get; set; } = string.Empty;
    public Guid? ClientSaveId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
