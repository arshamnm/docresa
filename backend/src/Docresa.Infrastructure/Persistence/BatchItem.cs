namespace Docresa.Infrastructure.Persistence;

public sealed class BatchItem
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public Guid BatchId { get; set; }
    public int RowIndex { get; set; }
    public string OutputName { get; set; } = string.Empty;
    public string Status { get; set; } = "pending";
    public int AttemptCount { get; set; }
    public string? ErrorCode { get; set; }
    public string? TemporaryOutputKey { get; set; }
    public long? ByteSize { get; set; }
    public string? Checksum { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
