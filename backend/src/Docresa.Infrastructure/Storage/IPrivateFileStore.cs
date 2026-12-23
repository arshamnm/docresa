namespace Docresa.Infrastructure.Storage;

public interface IPrivateFileStore
{
    Task<PrivateFileKey> StageAsync(
        Stream source,
        PrivateStorageArea area,
        Guid ownerId,
        Guid resourceId,
        long maximumBytes,
        CancellationToken cancellationToken = default);

    Task<(PrivateFileKey Key, Stream Stream)> CreateStagedWriteAsync(
        Guid ownerId,
        Guid resourceId,
        long maximumBytes,
        CancellationToken cancellationToken = default);

    Task<Stream> OpenReadAsync(PrivateFileKey key, CancellationToken cancellationToken = default);
    Task<PrivateFileKey> PromoteAsync(PrivateFileKey stagedKey, PrivateStorageArea destination, CancellationToken cancellationToken = default);
    Task RemoveAsync(PrivateFileKey key, CancellationToken cancellationToken = default);
    Task<long> GetSizeAsync(PrivateFileKey key, CancellationToken cancellationToken = default);
    long GetAvailableBytes(PrivateStorageArea area);
    Task<bool> CheckWritableAsync(CancellationToken cancellationToken = default);
}
