using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Docresa.Api.Infrastructure;
using Docresa.Api.Services;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Docresa.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/datasets")]
[Produces("application/json")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class DatasetsController(DocresaDbContext database, DocresaOptions options) : ControllerBase
{
    private const string EmptyData = "{\"schemaVersion\":1,\"columns\":[],\"rows\":[]}";

    [HttpGet]
    [ProducesResponseType<DatasetListResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DatasetListResponse>> List([FromQuery] int limit = 20, [FromQuery] string? cursor = null,
        [FromQuery] string? search = null)
    {
        if (limit is < 1 or > 100) throw new DocresaApiException(400, "invalid_limit", "تعداد درخواست‌شده معتبر نیست.");
        if (search?.Length > 100) throw new DocresaApiException(400, "invalid_search", "عبارت جست‌وجو بیش از حد بلند است.");
        var ownerId = CurrentOwnerId();
        var query = database.Datasets.AsNoTracking().Where(row => row.OwnerId == ownerId && row.DeletedAt == null);
        if (!string.IsNullOrWhiteSpace(search)) query = query.Where(row => row.Name.Contains(search.Trim()));
        if (!string.IsNullOrWhiteSpace(cursor))
        {
            var (updatedAt, id) = DecodeCursor(cursor);
            query = query.Where(row => row.UpdatedAt < updatedAt || (row.UpdatedAt == updatedAt && row.Id.CompareTo(id) < 0));
        }
        var rows = await query.OrderByDescending(row => row.UpdatedAt).ThenByDescending(row => row.Id)
            .Take(limit + 1).ToListAsync(HttpContext.RequestAborted);
        var hasMore = rows.Count > limit;
        if (hasMore) rows.RemoveAt(rows.Count - 1);
        return Ok(new DatasetListResponse(rows.Select(ToSummary).ToArray(), hasMore ? EncodeCursor(rows[^1]) : null));
    }

    [HttpPost]
    [ProducesResponseType<DatasetResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<DatasetResponse>> Create(CreateDatasetRequest request)
    {
        var ownerId = CurrentOwnerId();
        var name = NormalizeName(request.Name);
        if (request.SourceDocumentId is { } sourceId && !await database.Documents.AsNoTracking()
            .AnyAsync(row => row.OwnerId == ownerId && row.Id == sourceId && row.DeletedAt == null, HttpContext.RequestAborted))
            return NotFound();
        if (await database.Datasets.CountAsync(row => row.OwnerId == ownerId && row.DeletedAt == null, HttpContext.RequestAborted)
            >= options.Limits.MaxDatasetsPerUser)
            throw new DocresaApiException(StatusCodes.Status409Conflict, "dataset_limit_reached", "تعداد مجموعه‌داده‌ها به سقف مجاز رسیده است.");

        var now = DateTimeOffset.UtcNow;
        var revisionId = Guid.NewGuid();
        var dataset = new Dataset
        {
            Id = Guid.NewGuid(), OwnerId = ownerId, Name = name, SourceDocumentId = request.SourceDocumentId,
            CurrentRevisionId = revisionId, Version = 1, CreatedAt = now, UpdatedAt = now
        };
        var revision = NewRevision(dataset, revisionId, 1, 1, EmptyData, 0, 0, null, now);
        await using var transaction = await database.Database.BeginTransactionAsync(HttpContext.RequestAborted);
        await database.Database.ExecuteSqlRawAsync("SET CONSTRAINTS \"FK_Dataset_CurrentRevision\" DEFERRED", HttpContext.RequestAborted);
        database.Datasets.Add(dataset);
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        database.DatasetRevisions.Add(revision);
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        await new DocumentQuotaService(database, options).AddBytesAsync(ownerId, revision.SerializedBytes, HttpContext.RequestAborted);
        await transaction.CommitAsync(HttpContext.RequestAborted);
        var response = ToResponse(dataset, revision);
        SetEtag(response.ETag);
        return CreatedAtAction(nameof(Get), new { id = dataset.Id }, response);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<DatasetResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<DatasetResponse>> Get(Guid id)
    {
        var dataset = await database.Datasets.AsNoTracking().SingleOrDefaultAsync(
            row => row.OwnerId == CurrentOwnerId() && row.Id == id && row.DeletedAt == null, HttpContext.RequestAborted);
        if (dataset is null) return NotFound();
        var revision = await database.DatasetRevisions.AsNoTracking().SingleAsync(
            row => row.OwnerId == dataset.OwnerId && row.DatasetId == id && row.Id == dataset.CurrentRevisionId, HttpContext.RequestAborted);
        var response = ToResponse(dataset, revision);
        SetEtag(response.ETag);
        return Ok(response);
    }

    [HttpGet("{id:guid}/revisions/{revisionId:guid}")]
    [ProducesResponseType<DatasetRevisionResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DatasetRevisionResponse>> GetRevision(Guid id, Guid revisionId)
    {
        var revision = await database.DatasetRevisions.AsNoTracking().SingleOrDefaultAsync(
            row => row.OwnerId == CurrentOwnerId() && row.DatasetId == id && row.Id == revisionId, HttpContext.RequestAborted);
        return revision is null ? NotFound() : Ok(ToRevisionResponse(revision));
    }

    [HttpPost("{id:guid}/revisions")]
    [ProducesResponseType<DatasetSaveResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status428PreconditionRequired, "application/problem+json")]
    public async Task<ActionResult<DatasetSaveResponse>> SaveRevision(Guid id, SaveDatasetRevisionRequest request)
    {
        var ownerId = CurrentOwnerId();
        if (request.ClientSaveId == Guid.Empty)
            throw new DocresaApiException(StatusCodes.Status400BadRequest, "invalid_save_id", "شناسهٔ ذخیره معتبر نیست.");
        var json = request.Data.GetRawText();
        var checksum = Checksum(json);
        var bytes = Encoding.UTF8.GetByteCount(json);
        if (bytes > (long)options.Limits.DatasetJsonMiB * 1024 * 1024)
            throw new DocresaApiException(StatusCodes.Status413PayloadTooLarge, "dataset_too_large", "حجم مجموعه‌داده از حد مجاز بیشتر است.");
        var (columnCount, rowCount) = ValidateData(request.Data);

        await using var transaction = await database.Database.BeginTransactionAsync(HttpContext.RequestAborted);
        var dataset = await database.Datasets.FromSqlInterpolated(
                $"SELECT * FROM \"Dataset\" WHERE \"OwnerId\" = {ownerId} AND \"Id\" = {id} FOR UPDATE")
            .SingleOrDefaultAsync(HttpContext.RequestAborted);
        if (dataset is null || dataset.DeletedAt is not null) return NotFound();
        var previousSave = await database.DatasetRevisions.SingleOrDefaultAsync(
            row => row.OwnerId == ownerId && row.DatasetId == id && row.ClientSaveId == request.ClientSaveId, HttpContext.RequestAborted);
        if (previousSave is not null)
        {
            if (!string.Equals(previousSave.ContentChecksum, checksum, StringComparison.Ordinal))
                throw new DocresaApiException(StatusCodes.Status409Conflict, "save_id_reused", "شناسهٔ ذخیره برای محتوای دیگری استفاده شده است.");
            var priorResponse = ToSaveResponse(id, previousSave);
            SetEtag(priorResponse.ETag);
            await transaction.CommitAsync(HttpContext.RequestAborted);
            return Ok(priorResponse);
        }
        RequireIfMatch(dataset);
        var revisionNumber = await database.DatasetRevisions.Where(row => row.OwnerId == ownerId && row.DatasetId == id)
            .MaxAsync(row => (int?)row.RevisionNumber, HttpContext.RequestAborted) ?? 0;
        var now = DateTimeOffset.UtcNow;
        var revisionId = Guid.NewGuid();
        var revision = NewRevision(dataset, revisionId, revisionNumber + 1, dataset.Version + 1,
            json, columnCount, rowCount, request.ClientSaveId, now);
        dataset.CurrentRevisionId = revisionId;
        dataset.Version++;
        dataset.UpdatedAt = now;
        database.DatasetRevisions.Add(revision);
        await database.Database.ExecuteSqlRawAsync("SET CONSTRAINTS \"FK_Dataset_CurrentRevision\" DEFERRED", HttpContext.RequestAborted);
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        await new DocumentQuotaService(database, options).AddBytesAsync(ownerId, revision.SerializedBytes, HttpContext.RequestAborted);
        await transaction.CommitAsync(HttpContext.RequestAborted);
        var response = ToSaveResponse(id, revision);
        SetEtag(response.ETag);
        return Ok(response);
    }

    [HttpPatch("{id:guid}")]
    [ProducesResponseType<DatasetSummary>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DatasetSummary>> Rename(Guid id, RenameDatasetRequest request)
    {
        var dataset = await LockDatasetAsync(CurrentOwnerId(), id);
        if (dataset is null || dataset.DeletedAt is not null) return NotFound();
        RequireIfMatch(dataset);
        dataset.Name = NormalizeName(request.Name);
        dataset.Version++;
        dataset.UpdatedAt = DateTimeOffset.UtcNow;
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        var response = ToSummary(dataset);
        SetEtag(response.ETag);
        return Ok(response);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id)
    {
        var dataset = await LockDatasetAsync(CurrentOwnerId(), id);
        if (dataset is null || dataset.DeletedAt is not null) return NotFound();
        RequireIfMatch(dataset);
        dataset.DeletedAt = DateTimeOffset.UtcNow;
        dataset.UpdatedAt = dataset.DeletedAt.Value;
        dataset.Version++;
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        return NoContent();
    }

    private async Task<Dataset?> LockDatasetAsync(Guid ownerId, Guid id) => await database.Datasets.FromSqlInterpolated(
        $"SELECT * FROM \"Dataset\" WHERE \"OwnerId\" = {ownerId} AND \"Id\" = {id} FOR UPDATE")
        .SingleOrDefaultAsync(HttpContext.RequestAborted);

    private void RequireIfMatch(Dataset dataset)
    {
        var supplied = Request.Headers.IfMatch.ToString();
        if (string.IsNullOrWhiteSpace(supplied))
            throw new DocresaApiException(StatusCodes.Status428PreconditionRequired, "precondition_required", "نسخهٔ مورد انتظار را ارسال کنید.");
        var current = CreateEtag(dataset.Id, dataset.Version);
        if (!string.Equals(supplied, current, StringComparison.Ordinal))
            throw new DocresaApiException(StatusCodes.Status412PreconditionFailed, "revision_conflict", "مجموعه‌داده تغییر کرده است.",
                currentVersion: dataset.Version, currentRevisionId: dataset.CurrentRevisionId, currentEtag: current);
    }

    private string NormalizeName(string? name)
    {
        var normalized = name?.Trim() ?? string.Empty;
        if (normalized.Length is < 1 or > 200)
            throw new DocresaApiException(StatusCodes.Status400BadRequest, "invalid_dataset_name", "نام مجموعه‌داده باید بین ۱ تا ۲۰۰ نویسه باشد.");
        return normalized;
    }

    private static (int Columns, int Rows) ValidateData(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("schemaVersion", out var version)
            || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var schemaVersion) || schemaVersion != 1
            || !data.TryGetProperty("columns", out var columns) || columns.ValueKind != JsonValueKind.Array
            || !data.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array)
            throw new DocresaApiException(StatusCodes.Status422UnprocessableEntity, "invalid_dataset", "ساختار مجموعه‌داده معتبر نیست.");
        foreach (var column in columns.EnumerateArray())
        {
            if (column.ValueKind != JsonValueKind.Object || !column.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String
                || !Guid.TryParse(id.GetString(), out _) || !column.TryGetProperty("header", out var header) || header.ValueKind != JsonValueKind.String)
                throw new DocresaApiException(StatusCodes.Status422UnprocessableEntity, "invalid_dataset", "ستون مجموعه‌داده معتبر نیست.");
        }
        foreach (var row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() != columns.GetArrayLength()
                || row.EnumerateArray().Any(cell => cell.ValueKind != JsonValueKind.String))
                throw new DocresaApiException(StatusCodes.Status422UnprocessableEntity, "invalid_dataset", "ردیف مجموعه‌داده معتبر نیست.");
        }
        return (columns.GetArrayLength(), rows.GetArrayLength());
    }

    private static DatasetRevision NewRevision(Dataset dataset, Guid id, int number, long version, string json,
        int columns, int rows, Guid? clientSaveId, DateTimeOffset now) => new()
    {
        Id = id, OwnerId = dataset.OwnerId, DatasetId = dataset.Id, RevisionNumber = number, DatasetVersion = version,
        DataJson = json, ColumnCount = columns, RowCount = rows, SerializedBytes = Encoding.UTF8.GetByteCount(json),
        ContentChecksum = Checksum(json), ClientSaveId = clientSaveId, CreatedAt = now
    };

    private Guid CurrentOwnerId() => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
        ? id : throw new DocresaApiException(StatusCodes.Status401Unauthorized, "unauthorized", "برای انجام این درخواست وارد شوید.");
    private static string Checksum(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string CreateEtag(Guid id, long version) => $"\"dataset-{id:D}-v{version}\"";
    private void SetEtag(string value) => Response.Headers.ETag = value;
    private static DatasetSummary ToSummary(Dataset row) => new(row.Id, row.Name, row.SourceDocumentId, row.CurrentRevisionId,
        row.Version, row.CreatedAt, row.UpdatedAt, CreateEtag(row.Id, row.Version));
    private static DatasetResponse ToResponse(Dataset dataset, DatasetRevision revision) => new(dataset.Id, dataset.Name,
        dataset.SourceDocumentId, dataset.CurrentRevisionId, dataset.Version, dataset.CreatedAt, dataset.UpdatedAt,
        CreateEtag(dataset.Id, dataset.Version), ParseData(revision.DataJson));
    private static DatasetRevisionResponse ToRevisionResponse(DatasetRevision row) => new(row.Id, row.DatasetId, row.RevisionNumber,
        row.DatasetVersion, ParseData(row.DataJson), row.ColumnCount, row.RowCount, row.SerializedBytes, row.ContentChecksum,
        row.ClientSaveId, row.CreatedAt);
    private static DatasetSaveResponse ToSaveResponse(Guid datasetId, DatasetRevision row) => new(datasetId, row.Id,
        row.RevisionNumber, CreateEtag(datasetId, row.DatasetVersion), row.CreatedAt);
    private static JsonElement ParseData(string value) { using var json = JsonDocument.Parse(value); return json.RootElement.Clone(); }
    private static string EncodeCursor(Dataset row) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes($"{row.UpdatedAt.UtcTicks}|{row.Id:D}"));
    private static (DateTimeOffset UpdatedAt, Guid Id) DecodeCursor(string cursor)
    {
        try
        {
            var parts = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(cursor)).Split('|', 2);
            if (parts.Length == 2 && long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks)
                && Guid.TryParse(parts[1], out var id)) return (new DateTimeOffset(ticks, TimeSpan.Zero), id);
        }
        catch (FormatException) { }
        catch (ArgumentOutOfRangeException) { }
        throw new DocresaApiException(StatusCodes.Status400BadRequest, "invalid_cursor", "نشانگر صفحه معتبر نیست.");
    }
}

public sealed record CreateDatasetRequest([param: System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(200, MinimumLength = 1)] string Name,
    Guid? SourceDocumentId = null);
public sealed record RenameDatasetRequest([param: System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(200, MinimumLength = 1)] string Name);
public sealed record SaveDatasetRevisionRequest([param: System.ComponentModel.DataAnnotations.Required] Guid ClientSaveId, JsonElement Data);
public sealed record DatasetSummary(Guid Id, string Name, Guid? SourceDocumentId, Guid CurrentRevisionId, long Version,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, string ETag);
public sealed record DatasetListResponse(IReadOnlyList<DatasetSummary> Items, string? NextCursor);
public sealed record DatasetResponse(Guid Id, string Name, Guid? SourceDocumentId, Guid CurrentRevisionId, long Version,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, string ETag, JsonElement Data);
public sealed record DatasetRevisionResponse(Guid Id, Guid DatasetId, int RevisionNumber, long DatasetVersion, JsonElement Data,
    int ColumnCount, int RowCount, long SerializedBytes, string ContentChecksum, Guid? ClientSaveId, DateTimeOffset CreatedAt);
public sealed record DatasetSaveResponse(Guid DatasetId, Guid RevisionId, int RevisionNumber, string ETag, DateTimeOffset SavedAt);
