namespace Docresa.Infrastructure.Persistence;

public sealed class DatasetImport
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public Guid SourceAssetId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string MediaType { get; set; } = string.Empty;
    public long SourceBytes { get; set; }
    public string WorksheetDescriptorsJson { get; set; } = "[]";
    public string? SelectedWorksheetName { get; set; }
    public string? SelectedDelimiter { get; set; }
    public string? ParsedDataJson { get; set; }
    public string ReportJson { get; set; } = "{\"entries\":[]}";
    public string State { get; set; } = "inspected";
    public long Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public Guid? ResultingDatasetId { get; set; }
    public Guid? ResultingRevisionId { get; set; }
}
