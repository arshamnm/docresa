namespace Docresa.Infrastructure.Persistence;

public sealed class UserStorageUsage
{
    public Guid OwnerId { get; set; }
    public long UsedBytes { get; set; }
    public long ReservedBytes { get; set; }
    public long Version { get; set; } = 1;
    public DateTimeOffset UpdatedAt { get; set; }
}
