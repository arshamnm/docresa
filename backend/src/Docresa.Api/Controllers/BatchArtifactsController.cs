using System.Security.Claims;
using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;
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
    public async Task<IActionResult> List([FromQuery] int limit = 50, [FromQuery] bool paged = false,
        [FromQuery] string? document = null, [FromQuery] string? dataset = null, [FromQuery] string? format = null, [FromQuery] string? cursor = null)
    {
        var ownerId = CurrentOwnerId();
        limit = Math.Clamp(limit, 1, 100);
        var snapshot = DateTimeOffset.UtcNow;
        var offset = 0;
        if (cursor is not null)
        {
            try
            {
                var token = JsonSerializer.Deserialize<BatchCursor>(Convert.FromBase64String(cursor));
                if (token is null || token.Offset < 0 || token.Offset > 10000000) return BadRequest();
                snapshot = token.Snapshot; offset = token.Offset;
            }
            catch (Exception exception) when (exception is FormatException or JsonException) { return BadRequest(); }
        }
        var query = database.Batches.AsNoTracking().Where(row => row.OwnerId == ownerId && row.CreatedAt <= snapshot);
        static string Pattern(string text) => "%" + text.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
        if (!string.IsNullOrWhiteSpace(document)) { var pattern = Pattern(document); query = query.Where(row => EF.Functions.ILike(row.DocumentTitleSnapshot, pattern, "\\")); }
        if (!string.IsNullOrWhiteSpace(dataset)) { var pattern = Pattern(dataset); query = query.Where(row => EF.Functions.ILike(row.DatasetNameSnapshot, pattern, "\\")); }
        if (!string.IsNullOrWhiteSpace(format))
        {
            var normalized = format.ToLowerInvariant();
            if (normalized is not ("pdf" or "png" or "jpeg")) return BadRequest();
            var json = JsonSerializer.Serialize(new { Format = normalized });
            query = query.Where(row => EF.Functions.JsonContains(row.OutputOptionsJson, json));
        }
        var rows = await query.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id).Skip(offset).Take(limit + (paged ? 1 : 0))
            .Select(row => new { Status = new BatchStatusResponse(row.Id, row.Status, row.RequestedCount, 0, 0, row.SucceededCount,
                row.FailedCount, row.CanceledCount, row.Version, row.DocumentRevisionId, row.DatasetRevisionId,
                row.CancelRequestedAt != null, row.RetainUntil), row.DocumentTitleSnapshot, row.DatasetNameSnapshot, row.CreatedAt, row.OutputOptionsJson }).ToListAsync(HttpContext.RequestAborted);
        var hasMore = paged && rows.Count > limit;
        if (hasMore) rows.RemoveAt(rows.Count - 1);
        var batchIds = rows.Select(row => row.Status.Id).ToArray();
        var expiry = await database.Artifacts.AsNoTracking().Where(row => row.OwnerId == ownerId && batchIds.Contains(row.BatchId)
                ).ToDictionaryAsync(row => row.BatchId, row => row.ExpiresAt, HttpContext.RequestAborted);
        var counts = await database.BatchItems.AsNoTracking().Where(row => row.OwnerId == ownerId && batchIds.Contains(row.BatchId))
            .GroupBy(row => new { row.BatchId, row.Status }).Select(group => new { group.Key.BatchId, group.Key.Status, Count = group.Count() })
            .ToListAsync(HttpContext.RequestAborted);
        var result = rows.Select(row => row.Status with {
            ArtifactExpiresAt = expiry.TryGetValue(row.Status.Id, out var date) ? date : null,
            PendingCount = counts.Where(count => count.BatchId == row.Status.Id && count.Status == "pending").Sum(count => count.Count),
            RunningCount = counts.Where(count => count.BatchId == row.Status.Id && count.Status == "running").Sum(count => count.Count),
            DocumentTitle = row.DocumentTitleSnapshot, DatasetName = row.DatasetNameSnapshot, SubmittedAt = row.CreatedAt,
            Format = OutputFormat(row.OutputOptionsJson)
        }).ToArray();
        if (!paged) return Ok(result);
        var nextCursor = hasMore ? Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(new BatchCursor(snapshot, offset + limit))) : null;
        return Ok(new { Items = result, NextCursor = nextCursor });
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
            batch.CancelRequestedAt is not null, batch.RetainUntil, artifactExpiresAt, batch.DocumentTitleSnapshot,
            batch.DatasetNameSnapshot, batch.CreatedAt, OutputFormat(batch.OutputOptionsJson));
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
            outputJson.GetProperty("FilenameColumnId").ValueKind == JsonValueKind.Null ? null : outputJson.GetProperty("FilenameColumnId").GetGuid(),
            outputJson.TryGetProperty("FilenameTemplate", out var template) && template.ValueKind == JsonValueKind.Array
                ? template.Deserialize<FilenameTemplatePartV1[]>() : null);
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
        var title = await database.Batches.AsNoTracking().Where(row => row.OwnerId == ownerId && row.Id == id)
            .Select(row => row.DocumentTitleSnapshot).SingleAsync(HttpContext.RequestAborted);
        var safe = Regex.Replace(title.Normalize(NormalizationForm.FormKC), @"[^\p{L}\p{M}\p{N}_-]+", "-").Trim('-', '_');
        if (safe.Length > 60) safe = safe[..60];
        if (string.IsNullOrWhiteSpace(safe)) safe = "document";
        return File(stream, "application/zip", $"{safe}-{id:N}"[..(safe.Length + 13)] + ".zip", enableRangeProcessing: false);
    }

    private static string? OutputFormat(string json)
    {
        try { using var document = JsonDocument.Parse(json); return document.RootElement.TryGetProperty("Format", out var format) ? format.GetString() : null; }
        catch (JsonException) { return null; }
    }

    private Guid CurrentOwnerId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var ownerId) ? ownerId
            : throw new DocresaApiException(StatusCodes.Status401Unauthorized, "unauthorized", "برای انجام این درخواست وارد شوید.");
    }
}

public sealed record BatchCursor(DateTimeOffset Snapshot, int Offset);

public sealed record BatchStatusResponse(Guid Id, string Status, int RequestedCount, int PendingCount, int RunningCount,
    int SucceededCount, int FailedCount, int CanceledCount, long Version, Guid DocumentRevisionId,
    Guid DatasetRevisionId, bool CancellationRequested, DateTimeOffset RetainUntil, DateTimeOffset? ArtifactExpiresAt = null,
    string? DocumentTitle = null, string? DatasetName = null, DateTimeOffset? SubmittedAt = null, string? Format = null);
public sealed record BatchItemResponse(int RowIndex, string OutputName, string Status, int AttemptCount, string? ErrorCode);
public sealed record BatchRerunSetupResponse(Guid BatchId, Guid DocumentId, Guid DocumentRevisionId, Guid DatasetId,
    Guid DatasetRevisionId, int[] SelectedRows, GenerationBindingV1[] Bindings, GenerationOutputV1 Output,
    DateTimeOffset RetainUntil);
