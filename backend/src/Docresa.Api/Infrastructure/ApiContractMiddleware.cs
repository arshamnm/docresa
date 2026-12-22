using System.Text.RegularExpressions;

namespace Docresa.Api.Infrastructure;

public sealed partial class ApiContractMiddleware(RequestDelegate next)
{
    private const string CorrelationHeader = "X-Correlation-ID";

    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[CorrelationHeader].FirstOrDefault();
        var correlationId = ValidCorrelationIdRegex().IsMatch(incoming ?? string.Empty)
            ? incoming!
            : Guid.NewGuid().ToString("N");
        context.TraceIdentifier = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[CorrelationHeader] = correlationId;
            if (context.Request.Path.StartsWithSegments("/api/v1")
                || context.Request.Path.StartsWithSegments("/auth"))
            {
                context.Response.Headers.CacheControl = "no-store";
                context.Response.Headers.Pragma = "no-cache";
                context.Response.Headers.Expires = "0";
            }
            return Task.CompletedTask;
        });
        await next(context);
    }

    [GeneratedRegex("^[A-Za-z0-9-]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex ValidCorrelationIdRegex();
}
