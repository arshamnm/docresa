namespace Docresa.Infrastructure.Persistence;

public sealed class BatchSubmission
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public Guid IdempotencyKey { get; set; }
    public Guid BatchId { get; set; }
    public string PayloadFingerprint { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}
