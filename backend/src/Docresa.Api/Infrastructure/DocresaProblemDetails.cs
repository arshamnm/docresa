using Microsoft.AspNetCore.Mvc;

namespace Docresa.Api.Infrastructure;

public sealed class DocresaProblemDetails : ProblemDetails
{
    public required string Code { get; init; }
    public required string TraceId { get; init; }
    public Dictionary<string, string[]>? FieldErrors { get; init; }
    public int? RetryAfterSeconds { get; init; }
    public long? CurrentVersion { get; init; }
    public Guid? CurrentRevisionId { get; init; }
    public string? CurrentEtag { get; init; }
}
