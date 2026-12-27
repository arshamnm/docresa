using Xunit;
using Docresa.Infrastructure.Storage;

namespace Docresa.UnitTests.Storage;

public sealed class PrivateFileStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"docresa-store-{Guid.NewGuid():N}");
    private readonly string _temporary = Path.Combine(Path.GetTempPath(), $"docresa-temp-{Guid.NewGuid():N}");
    private readonly PrivateFileStore _store;

    public PrivateFileStoreTests()
    {
        _store = new PrivateFileStore(_root, _temporary);
    }

    [Fact]
    public async Task StagePromoteOpenAndRemoveStayInsidePrivateRoots()
    {
        var payload = new byte[] { 1, 2, 3, 4 };
        var staged = await _store.StageAsync(new MemoryStream(payload), PrivateStorageArea.Staging,
            Guid.NewGuid(), Guid.NewGuid(), maximumBytes: 4);
        Assert.Equal(4, await _store.GetSizeAsync(staged));

        var promoted = await _store.PromoteAsync(staged, PrivateStorageArea.Assets);
        await Assert.ThrowsAsync<FileNotFoundException>(() => _store.GetSizeAsync(staged));
        await using (var read = await _store.OpenReadAsync(promoted))
        {
            using var result = new MemoryStream();
            await read.CopyToAsync(result);
            Assert.Equal(payload, result.ToArray());
        }
        Assert.True(await _store.CheckWritableAsync());
        Assert.True(_store.GetAvailableBytes(PrivateStorageArea.Assets) > 0);

        await _store.RemoveAsync(promoted);
        await Assert.ThrowsAsync<FileNotFoundException>(() => _store.GetSizeAsync(promoted));
    }

    [Fact]
    public async Task StagedWriteIsBoundedAndCanBeAtomicallyPromoted()
    {
        var ownerId = Guid.NewGuid();
        var resourceId = Guid.NewGuid();
        var staged = await _store.CreateStagedWriteAsync(ownerId, resourceId, maximumBytes: 4);
        await staged.Stream.WriteAsync(new byte[] { 1, 2, 3, 4 });
        await Assert.ThrowsAsync<IOException>(() => staged.Stream.WriteAsync(new byte[] { 5 }).AsTask());
        await staged.Stream.DisposeAsync();
        Assert.Equal(4, await _store.GetSizeAsync(staged.Key));
        var published = await _store.PromoteAsync(staged.Key, PrivateStorageArea.PublishedArtifacts);
        Assert.Equal(4, await _store.GetSizeAsync(published));
        await _store.RemoveAsync(published);
    }

    [Fact]
    public async Task StageRejectsOversizedInputAndDeletesPartialFile()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => _store.StageAsync(
            new MemoryStream(new byte[17]), PrivateStorageArea.Staging, Guid.NewGuid(), Guid.NewGuid(), 16));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_root, "staging"), "*.bin", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData("../../outside.bin")]
    [InlineData("staging/../assets/abcd")]
    [InlineData("staging/not-a-guid/not-a-guid/00000000000000000000000000000000.bin")]
    public async Task RejectsUntrustedPathKeys(string value)
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => _store.GetSizeAsync(new PrivateFileKey(value)));
    }

    [Fact]
    public void RejectsTemporaryRootNestedUnderPrivateRoot()
    {
        Assert.Throws<ArgumentException>(() => new PrivateFileStore(_root, Path.Combine(_root, "tmp")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        if (Directory.Exists(_temporary)) Directory.Delete(_temporary, recursive: true);
    }
}
