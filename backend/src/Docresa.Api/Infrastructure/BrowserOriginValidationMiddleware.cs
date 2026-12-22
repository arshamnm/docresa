using Docresa.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace Docresa.Api.Infrastructure;

public sealed class BrowserOriginValidationMiddleware(RequestDelegate next)
{
    private static readonly HashSet<string> SafeMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        HttpMethods.Get, HttpMethods.Head, HttpMethods.Options, HttpMethods.Trace
    };
    private static readonly HashSet<string> DevelopmentOrigins = new(StringComparer.OrdinalIgnoreCase)
    {
        "http://localhost:3000",
        "http://127.0.0.1:3000"
    };

    public async Task InvokeAsync(HttpContext context, IOptions<DocresaOptions> configuration, IWebHostEnvironment environment)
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
        var parsed = Uri.TryCreate(supplied, UriKind.Absolute, out var origin);
        var validOriginShape = parsed
            && origin is not null
            && string.IsNullOrEmpty(origin.UserInfo)
            && origin.AbsolutePath == "/"
            && string.IsNullOrEmpty(origin.Query)
            && string.IsNullOrEmpty(origin.Fragment);
        var configuredOrigin = validOriginShape
            && string.Equals(origin!.GetLeftPart(UriPartial.Authority), configured.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);
        var developmentOrigin = environment.IsDevelopment()
            && validOriginShape
            && DevelopmentOrigins.Contains(origin!.GetLeftPart(UriPartial.Authority));
        if (!validOriginShape || (!configuredOrigin && !developmentOrigin))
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
