using System.Security.Claims;
using Docresa.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Docresa.Api.Infrastructure;

public sealed class ActiveAccountMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, DocresaDbContext database)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var id = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(id, out var userId)
                || !await database.Users.AsNoTracking().AnyAsync(user => user.Id == userId && user.AccountState == "active", context.RequestAborted))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(new DocresaProblemDetails
                {
                    Type = "about:blank", Title = "برای انجام این درخواست وارد شوید.", Status = StatusCodes.Status401Unauthorized,
                    Instance = context.Request.Path, Code = "unauthorized", TraceId = context.TraceIdentifier
                }, options: null, contentType: "application/problem+json", cancellationToken: context.RequestAborted);
                return;
            }
        }

        await next(context);
    }
}
