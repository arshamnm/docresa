using System.Security.Claims;
using System.Text.Json;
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
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<BatchStatusResponse>>> List([FromQuery] int limit = 50)
    {
        var ownerId = CurrentOwnerId();
        limit = Math.Clamp(limit, 1, 100);
        var rows = await database.Batches.AsNoTracking().Where(row => row.OwnerId == ownerId)
            .OrderByDescending(row => row.CreatedAt).Take(limit)
            .Select(row => new BatchStatusResponse(row.Id, row.Status, row.RequestedCount, 0, 0, row.SucceededCount,
                row.FailedCount, row.CanceledCount, row.Version, row.DocumentRevisionId, row.DatasetRevisionId,
                row.CancelRequestedAt != null, row.RetainUntil)).ToListAsync(HttpContext.RequestAborted);
        var batchIds = rows.Select(row => row.Id).ToArray();
        var expiry = await database.Artifacts.AsNoTracking().Where(row => row.OwnerId == ownerId && batchIds.Contains(row.BatchId)
                ).ToDictionaryAsync(row => row.BatchId, row => row.ExpiresAt, HttpContext.RequestAborted);
        var counts = await database.BatchItems.AsNoTracking().Where(row => row.OwnerId == ownerId && batchIds.Contains(row.BatchId))
            .GroupBy(row => new { row.BatchId, row.Status }).Select(group => new { group.Key.BatchId, group.Key.Status, Count = group.Count() })
            .ToListAsync(HttpContext.RequestAborted);
        return Ok(rows.Select(row => row with {
            ArtifactExpiresAt = expiry.TryGetValue(row.Id, out var date) ? date : null,
            PendingCount = counts.Where(count => count.BatchId == row.Id && count.Status == "pending").Sum(count => count.Count),
            RunningCount = counts.Where(count => count.BatchId == row.Id && count.Status == "running").Sum(count => count.Count)
        }).ToArray());
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<BatchStatusResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<BatchStatusResponse>> Get(Guid id)
    {
        var ownerId = CurrentOwnerId();
        var batch = await database.Batches.AsNoTracking().SingleOrDefaultAsync(row => row.OwnerId == ownerId && row.Id == id,
            HttpContext.RequestAborted);
        if (batch is null) return NotFound();
        var artifactExpiresAt = await database.Artifacts.AsNoTracking().Where(row => row.OwnerId == ownerId && row.BatchId == id
                ).Select(row => (DateTimeOffset?)row.ExpiresAt).SingleOrDefaultAsync(HttpContext.RequestAborted);
        var itemCounts = await database.BatchItems.AsNoTracking().Where(row => row.OwnerId == ownerId && row.BatchId == id)
            .GroupBy(row => row.Status).Select(group => new { Status = group.Key, Count = group.Count() }).ToDictionaryAsync(
                group => group.Status, group => group.Count, HttpContext.RequestAborted);
        return new BatchStatusResponse(batch.Id, batch.Status, batch.RequestedCount, itemCounts.GetValueOrDefault("pending"),
            itemCounts.GetValueOrDefault("running"), itemCounts.GetValueOrDefault("succeeded"), itemCounts.GetValueOrDefault("failed"),
            itemCounts.GetValueOrDefault("canceled"), batch.Version, batch.DocumentRevisionId, batch.DatasetRevisionId,
            batch.CancelRequestedAt is not null, batch.RetainUntil, artifactExpiresAt);
    }

    [HttpGet("{id:guid}/items")]
    public async Task<ActionResult<IReadOnlyList<BatchItemResponse>>> Items(Guid id)
    {
        var ownerId = CurrentOwnerId();
        if (!await database.Batches.AsNoTracking().AnyAsync(row => row.OwnerId == ownerId && row.Id == id, HttpContext.RequestAborted))
            return NotFound();
        var items = await database.BatchItems.AsNoTracking().Where(row => row.OwnerId == ownerId && row.BatchId == id)
            .OrderBy(row => row.RowIndex).Select(row => new BatchItemResponse(row.RowIndex, row.OutputName, row.Status,
                row.AttemptCount, row.ErrorCode)).ToListAsync(HttpContext.RequestAborted);
        return Ok(items);
    }

    [HttpGet("{id:guid}/rerun-setup")]
    [ProducesResponseType<BatchRerunSetupResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<BatchRerunSetupResponse>> RerunSetup(Guid id)
    {
        var ownerId = CurrentOwnerId();
        var batch = await database.Batches.AsNoTracking().SingleOrDefaultAsync(row => row.OwnerId == ownerId && row.Id == id,
            HttpContext.RequestAborted);
        if (batch is null) return NotFound();
        var documentId = await database.DocumentRevisions.AsNoTracking().Where(row => row.OwnerId == ownerId
                && row.Id == batch.DocumentRevisionId).Select(row => (Guid?)row.DocumentId).SingleOrDefaultAsync(HttpContext.RequestAborted);
        var datasetId = await database.DatasetRevisions.AsNoTracking().Where(row => row.OwnerId == ownerId
                && row.Id == batch.DatasetRevisionId).Select(row => (Guid?)row.DatasetId).SingleOrDefaultAsync(HttpContext.RequestAborted);
        if (documentId is null || datasetId is null) return NotFound();
        using var outputSnapshot = JsonDocument.Parse(batch.OutputOptionsJson);
        var outputJson = outputSnapshot.RootElement;
        var output = new GenerationOutputV1(outputJson.GetProperty("Format").GetString()!, outputJson.GetProperty("Dpi").GetInt32(),
            outputJson.GetProperty("JpegBackground").ValueKind == JsonValueKind.Null ? null : outputJson.GetProperty("JpegBackground").GetString(),
            outputJson.GetProperty("FilenameColumnId").ValueKind == JsonValueKind.Null ? null : outputJson.GetProperty("FilenameColumnId").GetGuid());
        return new BatchRerunSetupResponse(batch.Id, documentId.Value, batch.DocumentRevisionId, datasetId.Value,
            batch.DatasetRevisionId, JsonSerializer.Deserialize<int[]>(batch.SelectedRowsJson) ?? [],
            JsonSerializer.Deserialize<GenerationBindingV1[]>(batch.BindingsJson) ?? [], output, batch.RetainUntil);
    }

    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<BatchStatusResponse>> Cancel(Guid id)
    {
        var ownerId = CurrentOwnerId();
        await using var transaction = await database.Database.BeginTransactionAsync(HttpContext.RequestAborted);
        var batch = await database.Batches.FromSqlInterpolated($"SELECT * FROM \"Batch\" WHERE \"Id\" = {id} AND \"OwnerId\" = {ownerId} FOR UPDATE")
            .SingleOrDefaultAsync(HttpContext.RequestAborted);
        if (batch is null) return NotFound();
        if (batch.Status == "queued")
        {
            var now = DateTimeOffset.UtcNow;
            var canceled = await database.BatchItems.Where(row => row.OwnerId == ownerId && row.BatchId == id
                    && (row.Status == "pending" || row.Status == "running"))
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Status, "canceled")
                    .SetProperty(row => row.UpdatedAt, now), HttpContext.RequestAborted);
            var usage = await database.UserStorageUsages.FromSqlInterpolated($"SELECT * FROM \"UserStorageUsage\" WHERE \"OwnerId\" = {ownerId} FOR UPDATE")
                .SingleOrDefaultAsync(HttpContext.RequestAborted);
            if (usage is not null && batch.ReservedBytes > 0)
            {
                usage.ReservedBytes = Math.Max(0, usage.ReservedBytes - batch.ReservedBytes);
                usage.Version++;
                usage.UpdatedAt = now;
            }
            batch.CanceledCount = canceled;
            batch.ReservedBytes = 0;
            batch.Status = "canceled";
            batch.Version++;
            batch.UpdatedAt = now;
        }
        else if (batch.Status == "running" && batch.CancelRequestedAt is null)
        {
            batch.CancelRequestedAt = DateTimeOffset.UtcNow;
            batch.Version++;
            batch.UpdatedAt = batch.CancelRequestedAt.Value;
            await database.BatchItems.Where(row => row.OwnerId == ownerId && row.BatchId == id && row.Status == "pending")
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Status, "canceled")
                    .SetProperty(row => row.UpdatedAt, batch.CancelRequestedAt.Value), HttpContext.RequestAborted);
        }
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        await transaction.CommitAsync(HttpContext.RequestAborted);
        return await Get(id);
    }

    [HttpGet("{id:guid}/artifact")]
    [Produces("application/zip")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status410Gone, "application/problem+json")]
    public async Task<IActionResult> Download(Guid id)
    {
        var ownerId = CurrentOwnerId();
        var artifact = await database.Artifacts.AsNoTracking().SingleOrDefaultAsync(row => row.OwnerId == ownerId
            && row.BatchId == id, HttpContext.RequestAborted);
        if (artifact is null) return NotFound();
        if (artifact.DeletedAt is not null || artifact.ExpiresAt <= DateTimeOffset.UtcNow) return StatusCode(StatusCodes.Status410Gone);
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

public sealed record BatchStatusResponse(Guid Id, string Status, int RequestedCount, int PendingCount, int RunningCount,
    int SucceededCount, int FailedCount, int CanceledCount, long Version, Guid DocumentRevisionId,
    Guid DatasetRevisionId, bool CancellationRequested, DateTimeOffset RetainUntil, DateTimeOffset? ArtifactExpiresAt = null);
public sealed record BatchItemResponse(int RowIndex, string OutputName, string Status, int AttemptCount, string? ErrorCode);
public sealed record BatchRerunSetupResponse(Guid BatchId, Guid DocumentId, Guid DocumentRevisionId, Guid DatasetId,
    Guid DatasetRevisionId, int[] SelectedRows, GenerationBindingV1[] Bindings, GenerationOutputV1 Output,
    DateTimeOffset RetainUntil);
