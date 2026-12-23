using System.Text.RegularExpressions;

namespace Docresa.Infrastructure.Storage;

public sealed class PrivateFileStore : IPrivateFileStore
{
    private static readonly Regex GuidSegment = new("^[0-9a-f]{32}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private readonly string _privateRoot;
    private readonly string _temporaryRoot;

    public PrivateFileStore(string privateRoot, string temporaryRoot)
    {
        _privateRoot = NormalizeRoot(privateRoot, nameof(privateRoot));
        _temporaryRoot = NormalizeRoot(temporaryRoot, nameof(temporaryRoot));
        if (PathsOverlap(_privateRoot, _temporaryRoot))
        {
            throw new ArgumentException("TemporaryRootPath must be separate from the private storage root.", nameof(temporaryRoot));
        }

        Directory.CreateDirectory(_privateRoot);
        Directory.CreateDirectory(_temporaryRoot);
        foreach (var area in Enum.GetValues<PrivateStorageArea>())
        {
            Directory.CreateDirectory(GetAreaRoot(area));
        }
    }

    public async Task<PrivateFileKey> StageAsync(
        Stream source,
        PrivateStorageArea area,
        Guid ownerId,
        Guid resourceId,
        long maximumBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead) throw new ArgumentException("Source stream must be readable.", nameof(source));
        if (maximumBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maximumBytes));
        var key = CreateKey(area, ownerId, resourceId);
        var path = Resolve(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        long total = 0;
        try
        {
            await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                64 * 1024, FileOptions.Asynchronous | FileOptions.WriteThrough);
            var buffer = new byte[64 * 1024];
            while (true)
            {
                var read = await source.ReadAsync(buffer, cancellationToken);
                if (read == 0) break;
                total = checked(total + read);
                if (total > maximumBytes) throw new InvalidDataException("File exceeds the configured byte limit.");
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
            await output.FlushAsync(cancellationToken);
            output.Flush(flushToDisk: true);
            return key;
        }
        catch
        {
            File.Delete(path);
            throw;
        }
    }

    public Task<(PrivateFileKey Key, Stream Stream)> CreateStagedWriteAsync(Guid ownerId, Guid resourceId,
        long maximumBytes, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (maximumBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maximumBytes));
        var key = CreateKey(PrivateStorageArea.Staging, ownerId, resourceId);
        var path = Resolve(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024,
            FileOptions.Asynchronous | FileOptions.WriteThrough);
        return Task.FromResult((key, (Stream)new LimitedWriteStream(file, maximumBytes)));
    }

    public Task<Stream> OpenReadAsync(PrivateFileKey key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Stream result = new FileStream(Resolve(key), FileMode.Open, FileAccess.Read, FileShare.Read,
            64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Task.FromResult(result);
    }

    public Task<PrivateFileKey> PromoteAsync(PrivateFileKey stagedKey, PrivateStorageArea destination,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ParseArea(stagedKey) != PrivateStorageArea.Staging)
            throw new InvalidDataException("Only staged files can be promoted.");
        if (destination is PrivateStorageArea.Staging or PrivateStorageArea.Temporary)
            throw new ArgumentOutOfRangeException(nameof(destination), "Promotion destination must be durable private storage.");
        var segments = Parse(stagedKey);
        var promoted = CreateKey(destination, segments.OwnerId, segments.ResourceId);
        var sourcePath = Resolve(stagedKey);
        var targetPath = Resolve(promoted);
        Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
        File.Move(sourcePath, targetPath, overwrite: false);
        return Task.FromResult(promoted);
    }

    public Task RemoveAsync(PrivateFileKey key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = Resolve(key);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    public Task<long> GetSizeAsync(PrivateFileKey key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new FileInfo(Resolve(key)).Length);
    }

    public long GetAvailableBytes(PrivateStorageArea area)
    {
        var root = GetAreaRoot(area);
        Directory.CreateDirectory(root);
        return new DriveInfo(Path.GetPathRoot(root)!).AvailableFreeSpace;
    }

    public async Task<bool> CheckWritableAsync(CancellationToken cancellationToken = default)
    {
        var probe = Path.Combine(_temporaryRoot, $"probe-{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                1, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await stream.WriteAsync(new byte[] { 0x44 }, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }
            return File.ReadAllBytes(probe).AsSpan().SequenceEqual(new byte[] { 0x44 });
        }
        catch (IOException)
        {
            return false;
        }
        finally
        {
            File.Delete(probe);
        }
    }

    private PrivateFileKey CreateKey(PrivateStorageArea area, Guid ownerId, Guid resourceId)
    {
        if (!Enum.IsDefined(area)) throw new ArgumentOutOfRangeException(nameof(area));
        var key = new PrivateFileKey(string.Join('/', AreaName(area), ownerId.ToString("N"), resourceId.ToString("N"), Guid.NewGuid().ToString("N") + ".bin"));
        _ = Resolve(key);
        return key;
    }

    private string Resolve(PrivateFileKey key)
    {
        var segments = Parse(key);
        var root = GetAreaRoot(segments.Area);
        var candidate = Path.GetFullPath(Path.Combine(root, segments.OwnerId.ToString("N"), segments.ResourceId.ToString("N"), segments.FileName));
        if (!candidate.StartsWith(RootPrefix(root), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("Storage key resolves outside its configured root.");
        return candidate;
    }

    private (PrivateStorageArea Area, Guid OwnerId, Guid ResourceId, string FileName) Parse(PrivateFileKey key)
    {
        var segments = (key.Value ?? string.Empty).Split('/');
        if (segments.Length != 4 || !TryParseArea(segments[0], out var area)
            || !GuidSegment.IsMatch(segments[1]) || !GuidSegment.IsMatch(segments[2])
            || segments[3].Length != 36 || !segments[3].EndsWith(".bin", StringComparison.Ordinal)
            || !GuidSegment.IsMatch(segments[3][..32]))
            throw new InvalidDataException("Storage key is not a generated private key.");
        return (area, Guid.ParseExact(segments[1], "N"), Guid.ParseExact(segments[2], "N"), segments[3]);
    }

    private PrivateStorageArea ParseArea(PrivateFileKey key) => Parse(key).Area;

    private string GetAreaRoot(PrivateStorageArea area) => area == PrivateStorageArea.Temporary
        ? _temporaryRoot
        : Path.Combine(_privateRoot, AreaName(area));

    private static string AreaName(PrivateStorageArea area) => area switch
    {
        PrivateStorageArea.Staging => "staging",
        PrivateStorageArea.Assets => "assets",
        PrivateStorageArea.BatchScratch => "batch-scratch",
        PrivateStorageArea.PublishedArtifacts => "published-artifacts",
        PrivateStorageArea.Temporary => "temporary",
        _ => throw new ArgumentOutOfRangeException(nameof(area))
    };

    private static bool TryParseArea(string value, out PrivateStorageArea area)
    {
        foreach (var candidate in Enum.GetValues<PrivateStorageArea>())
        {
            if (AreaName(candidate) == value)
            {
                area = candidate;
                return true;
            }
        }
        area = default;
        return false;
    }

    private static string NormalizeRoot(string path, string name)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new ArgumentException("Storage roots must be absolute paths.", name);
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    private static bool PathsOverlap(string first, string second)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return first.Equals(second, comparison)
            || first.StartsWith(RootPrefix(second), comparison)
            || second.StartsWith(RootPrefix(first), comparison);
    }

    private static string RootPrefix(string path) => Path.EndsInDirectorySeparator(path)
        ? path
        : path + Path.DirectorySeparatorChar;

    private sealed class LimitedWriteStream(Stream inner, long maximumBytes) : Stream
    {
        private long _written;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => _written;
        public override long Position { get => _written; set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
        public override void Write(byte[] buffer, int offset, int count)
        {
            EnsureAvailable(count);
            inner.Write(buffer, offset, count);
            _written += count;
        }
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            EnsureAvailable(buffer.Length);
            await inner.WriteAsync(buffer, cancellationToken);
            _written += buffer.Length;
        }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            EnsureAvailable(count);
            return WriteAndCountAsync(buffer, offset, count, cancellationToken);
        }
        private async Task WriteAndCountAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            await inner.WriteAsync(buffer.AsMemory(offset, count), cancellationToken);
            _written += count;
        }
        private void EnsureAvailable(int count)
        {
            if (count < 0 || checked(_written + count) > maximumBytes)
                throw new IOException("Private staged output exceeded its configured size limit.");
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }
        public override async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync();
            GC.SuppressFinalize(this);
        }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
