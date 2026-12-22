using Microsoft.AspNetCore.Antiforgery;

namespace Docresa.Api.Infrastructure;

public sealed class AntiforgeryValidationMiddleware(RequestDelegate next)
{
    private static readonly HashSet<string> SafeMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        HttpMethods.Get, HttpMethods.Head, HttpMethods.Options, HttpMethods.Trace
    };

    public async Task InvokeAsync(HttpContext context, IAntiforgery antiforgery)
    {
        var isAuthOrApi = context.Request.Path.StartsWithSegments("/auth")
            || context.Request.Path.StartsWithSegments("/api/v1");
        if (!isAuthOrApi || SafeMethods.Contains(context.Request.Method))
        {
            await next(context);
            return;
        }

        try
        {
            await antiforgery.ValidateRequestAsync(context);
        }
        catch (AntiforgeryValidationException)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new DocresaProblemDetails
            {
                Type = "about:blank",
                Title = "درخواست امنیتی معتبر نیست.",
                Status = StatusCodes.Status403Forbidden,
                Instance = context.Request.Path,
                Code = "csrf_invalid",
                TraceId = context.TraceIdentifier
            }, options: null, contentType: "application/problem+json");
            return;
        }

        await next(context);
    }
}
