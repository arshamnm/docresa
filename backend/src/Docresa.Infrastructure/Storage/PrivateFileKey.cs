namespace Docresa.Infrastructure.Storage;

public readonly record struct PrivateFileKey(string Value)
{
    public override string ToString() => Value;
}

public enum PrivateStorageArea
{
    Staging,
    Assets,
    BatchScratch,
    PublishedArtifacts,
    Temporary
}
