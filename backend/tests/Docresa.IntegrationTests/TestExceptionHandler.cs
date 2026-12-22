using Microsoft.AspNetCore.Diagnostics;

namespace Docresa.IntegrationTests;

public sealed class TestExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsJsonAsync(new { exception = exception.ToString() }, cancellationToken);
        return true;
    }
}
