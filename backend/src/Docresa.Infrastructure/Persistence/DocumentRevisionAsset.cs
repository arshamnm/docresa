namespace Docresa.Infrastructure.Persistence;

public sealed class DocumentRevisionAsset
{
    public Guid OwnerId { get; set; }
    public Guid DocumentId { get; set; }
    public Guid RevisionId { get; set; }
    public Guid AssetId { get; set; }
}
