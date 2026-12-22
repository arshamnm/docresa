using Microsoft.EntityFrameworkCore;

namespace Docresa.Infrastructure.Persistence;

public sealed class DocumentOwnershipService(DocresaDbContext database)
{
    public Task<Document?> FindActiveDocumentAsync(Guid ownerId, Guid documentId, CancellationToken cancellationToken = default) =>
        database.Documents.SingleOrDefaultAsync(
            document => document.OwnerId == ownerId && document.Id == documentId && document.DeletedAt == null,
            cancellationToken);

    public Task<DocumentRevision?> FindRevisionAsync(Guid ownerId, Guid documentId, Guid revisionId, CancellationToken cancellationToken = default) =>
        database.DocumentRevisions.SingleOrDefaultAsync(
            revision => revision.OwnerId == ownerId && revision.DocumentId == documentId && revision.Id == revisionId,
            cancellationToken);

    public Task<Asset?> FindAssetAsync(Guid ownerId, Guid assetId, CancellationToken cancellationToken = default) =>
        database.Assets.SingleOrDefaultAsync(asset => asset.OwnerId == ownerId && asset.Id == assetId, cancellationToken);

    public Task<UserStorageUsage?> FindUsageAsync(Guid ownerId, CancellationToken cancellationToken = default) =>
        database.UserStorageUsages.SingleOrDefaultAsync(usage => usage.OwnerId == ownerId, cancellationToken);
}
