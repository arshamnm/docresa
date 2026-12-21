namespace Docresa.Api.Infrastructure;

public sealed class DocresaApiException(
    int statusCode,
    string code,
    string title,
    Dictionary<string, string[]>? fieldErrors = null,
    int? retryAfterSeconds = null) : Exception(code)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;
    public string Title { get; } = title;
    public Dictionary<string, string[]>? FieldErrors { get; } = fieldErrors;
    public int? RetryAfterSeconds { get; } = retryAfterSeconds;
}
