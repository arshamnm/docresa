namespace Docresa.Infrastructure.Persistence;

public sealed class Asset
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public Guid? DesignImportId { get; set; }
    public string StorageKey { get; set; } = string.Empty;
    public string MediaType { get; set; } = string.Empty;
    public long ByteSize { get; set; }
    public string Checksum { get; set; } = string.Empty;
    public int? Width { get; set; }
    public int? Height { get; set; }
    public string State { get; set; } = "staging";
    public DateTimeOffset CreatedAt { get; set; }
}
