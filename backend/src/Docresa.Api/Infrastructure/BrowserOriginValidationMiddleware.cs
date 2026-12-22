using Docresa.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace Docresa.Api.Infrastructure;

public sealed class BrowserOriginValidationMiddleware(RequestDelegate next)
{
    private static readonly HashSet<string> SafeMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        HttpMethods.Get, HttpMethods.Head, HttpMethods.Options, HttpMethods.Trace
    };

    public async Task InvokeAsync(HttpContext context, IOptions<DocresaOptions> configuration)
    {
        var isAuthOrApi = context.Request.Path.StartsWithSegments("/auth")
            || context.Request.Path.StartsWithSegments("/api/v1");
        if (!isAuthOrApi || SafeMethods.Contains(context.Request.Method))
        {
            await next(context);
            return;
        }

        var configured = new Uri(configuration.Value.Site.PublicOrigin, UriKind.Absolute);
        var supplied = context.Request.Headers.Origin.FirstOrDefault();
        if (!Uri.TryCreate(supplied, UriKind.Absolute, out var origin)
            || !string.IsNullOrEmpty(origin.UserInfo)
            || origin.AbsolutePath != "/"
            || !string.IsNullOrEmpty(origin.Query)
            || !string.IsNullOrEmpty(origin.Fragment)
            || !string.Equals(origin.GetLeftPart(UriPartial.Authority), configured.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new DocresaProblemDetails
            {
                Type = "about:blank",
                Title = "مبدأ درخواست معتبر نیست.",
                Status = StatusCodes.Status403Forbidden,
                Instance = context.Request.Path,
                Code = "origin_denied",
                TraceId = context.TraceIdentifier
            }, options: null, contentType: "application/problem+json");
            return;
        }

        await next(context);
    }
}
