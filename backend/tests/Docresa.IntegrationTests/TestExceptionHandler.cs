using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Docresa.Api.Infrastructure;

namespace Docresa.IntegrationTests;

public sealed class TestExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is DocresaApiException apiException)
        {
            context.Response.StatusCode = apiException.StatusCode;
            context.Response.ContentType = "application/problem+json";
            var problem = new DocresaProblemDetails
            {
                Type = "about:blank",
                Title = apiException.Title,
                Status = apiException.StatusCode,
                Instance = context.Request.Path,
                Code = apiException.Code,
                TraceId = context.TraceIdentifier,
                FieldErrors = apiException.FieldErrors,
                RetryAfterSeconds = apiException.RetryAfterSeconds,
                CurrentVersion = apiException.CurrentVersion,
                CurrentRevisionId = apiException.CurrentRevisionId,
                CurrentEtag = apiException.CurrentEtag
            };
            await context.Response.WriteAsJsonAsync(new
            {
                problem.Type,
                problem.Title,
                problem.Status,
                problem.Instance,
                problem.Code,
                problem.TraceId,
                problem.FieldErrors,
                problem.RetryAfterSeconds,
                problem.CurrentVersion,
                problem.CurrentRevisionId,
                problem.CurrentEtag,
                diagnostic = apiException.Diagnostic
            }, cancellationToken);
            return true;
        }
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsJsonAsync(new { exception = exception.ToString() }, cancellationToken);
        return true;
    }
}
