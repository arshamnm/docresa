using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Docresa.Api.Infrastructure;

public sealed class DocresaExceptionHandler(ILogger<DocresaExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, code, title) = exception switch
        {
            DocresaApiException apiException => (apiException.StatusCode, apiException.Code, apiException.Title),
            JsonException => (StatusCodes.Status400BadRequest, "malformed_request", "درخواست خوانده نشد."),
            InvalidDataException => (StatusCodes.Status400BadRequest, "invalid_request", "درخواست معتبر نیست."),
            KeyNotFoundException => (StatusCodes.Status404NotFound, "not_found", "مورد درخواست یافت نشد."),
            _ => (StatusCodes.Status500InternalServerError, "internal_error", "امکان انجام درخواست وجود ندارد.")
        };

        if (status == StatusCodes.Status500InternalServerError)
            logger.LogError("Unhandled API exception. CorrelationId {CorrelationId}; exception type {ExceptionType}; stack trace {StackTrace}.",
                httpContext.TraceIdentifier, exception.GetType().Name, exception.StackTrace);

        httpContext.Response.StatusCode = status;
        httpContext.Response.ContentType = "application/problem+json";
        var problem = new DocresaProblemDetails
        {
            Type = "about:blank",
            Title = title,
            Status = status,
            Instance = httpContext.Request.Path,
            Code = code,
            TraceId = httpContext.TraceIdentifier,
            FieldErrors = (exception as DocresaApiException)?.FieldErrors,
            RetryAfterSeconds = (exception as DocresaApiException)?.RetryAfterSeconds,
            CurrentVersion = (exception as DocresaApiException)?.CurrentVersion,
            CurrentRevisionId = (exception as DocresaApiException)?.CurrentRevisionId,
            CurrentEtag = (exception as DocresaApiException)?.CurrentEtag
        };
        await httpContext.Response.WriteAsJsonAsync(
            problem, options: null, contentType: "application/problem+json", cancellationToken: cancellationToken);
        return true;
    }
}
