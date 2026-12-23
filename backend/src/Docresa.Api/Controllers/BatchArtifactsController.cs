using System.Security.Claims;
using Docresa.Api.Infrastructure;
using Docresa.Infrastructure.Persistence;
using Docresa.Infrastructure.Storage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Docresa.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/batches")]
[Produces("application/json")]
public sealed class BatchArtifactsController(DocresaDbContext database, IPrivateFileStore files) : ControllerBase
{
    [HttpGet("{id:guid}/artifact")]
    [Produces("application/zip")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status410Gone, "application/problem+json")]
    public async Task<IActionResult> Download(Guid id)
    {
        var ownerId = CurrentOwnerId();
        var artifact = await database.Artifacts.AsNoTracking().SingleOrDefaultAsync(row => row.OwnerId == ownerId
            && row.BatchId == id && row.DeletedAt == null, HttpContext.RequestAborted);
        if (artifact is null) return NotFound();
        if (artifact.ExpiresAt <= DateTimeOffset.UtcNow) return StatusCode(StatusCodes.Status410Gone);
        var stream = await files.OpenReadAsync(new PrivateFileKey(artifact.StorageKey), HttpContext.RequestAborted);
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.ContentLength = artifact.ByteSize;
        return File(stream, "application/zip", $"batch_{id:N}.zip", enableRangeProcessing: false);
    }

    private Guid CurrentOwnerId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var ownerId) ? ownerId
            : throw new DocresaApiException(StatusCodes.Status401Unauthorized, "unauthorized", "برای انجام این درخواست وارد شوید.");
    }
}
