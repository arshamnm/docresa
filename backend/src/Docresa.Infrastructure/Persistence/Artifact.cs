namespace Docresa.Infrastructure.Persistence;

public sealed class Artifact
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public Guid BatchId { get; set; }
    public string StorageKey { get; set; } = string.Empty;
    public string MediaType { get; set; } = "application/zip";
    public long ByteSize { get; set; }
    public string Checksum { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}
