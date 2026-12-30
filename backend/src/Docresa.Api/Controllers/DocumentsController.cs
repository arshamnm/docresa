using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Docresa.Api.Infrastructure;
using Docresa.Api.Services;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Documents;
using Docresa.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.WebUtilities;

namespace Docresa.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/documents")]
[Produces("application/json")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class DocumentsController(
    DocresaDbContext database,
    DocumentV1Validator validator,
    DocresaOptions options) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<DocumentListResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DocumentListResponse>> List([FromQuery] int limit = 20, [FromQuery] string? cursor = null, [FromQuery] string? search = null)
    {
        if (limit is < 1 or > 100)
            throw new DocresaApiException(StatusCodes.Status400BadRequest, "invalid_limit", "تعداد درخواست‌شده معتبر نیست.");
        if (search?.Length > 100)
            throw new DocresaApiException(StatusCodes.Status400BadRequest, "invalid_search", "عبارت جست‌وجو بیش از حد بلند است.");

        var ownerId = CurrentOwnerId();
        var query = database.Documents.AsNoTracking().Where(document => document.OwnerId == ownerId && document.DeletedAt == null);
        if (!string.IsNullOrWhiteSpace(search)) query = query.Where(document => document.Title.Contains(search.Trim()));
        if (!string.IsNullOrWhiteSpace(cursor))
        {
            var (updatedAt, id) = DecodeCursor(cursor);
            query = query.Where(document => document.UpdatedAt < updatedAt || (document.UpdatedAt == updatedAt && document.Id.CompareTo(id) < 0));
        }
        var rows = await query.OrderByDescending(document => document.UpdatedAt).ThenByDescending(document => document.Id)
            .Take(limit + 1).ToListAsync(HttpContext.RequestAborted);
        var hasMore = rows.Count > limit;
        if (hasMore) rows.RemoveAt(rows.Count - 1);
        var items = rows.Select(ToSummary).ToArray();
        var next = hasMore && rows.Count > 0 ? EncodeCursor(rows[^1]) : null;
        return Ok(new DocumentListResponse(items, next));
    }

    [HttpPost]
    [ProducesResponseType<DocumentResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    public async Task<ActionResult<DocumentResponse>> Create(CreateDocumentRequest request)
    {
        var ownerId = CurrentOwnerId();
        var title = NormalizeTitle(request.Title);
        if (request.WidthMm is < 10 or > 2000 || request.HeightMm is < 10 or > 2000)
            throw new DocresaApiException(StatusCodes.Status422UnprocessableEntity, "invalid_page_dimensions", "ابعاد صفحه باید بین ۱۰ تا ۲۰۰۰ میلی‌متر باشد.");
        var designJson = CreateBlankDesign(request.WidthMm, request.HeightMm, request.BackgroundColor);
        return await CreateFromDesignAsync(ownerId, title, designJson);
    }

    [HttpGet("/api/v1/document-templates")]
    [ProducesResponseType<DocumentTemplatePage>(StatusCodes.Status200OK)]
    public ActionResult<DocumentTemplatePage> Templates([FromQuery] string? search = null, [FromQuery] int offset = 0, [FromQuery] int limit = 12)
    {
        if (offset < 0 || limit is < 1 or > 50 || search?.Length > 100)
            throw new DocresaApiException(StatusCodes.Status400BadRequest, "invalid_template_query", "جست‌وجوی قالب معتبر نیست.");
        return Ok(DocumentTemplateCatalog.Search(search, offset, limit));
    }

    [HttpPost("from-template")]
    [ProducesResponseType<DocumentResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<DocumentResponse>> CreateFromTemplate(CreateFromTemplateRequest request)
    {
        var ownerId = CurrentOwnerId();
        var template = DocumentTemplateCatalog.Find(request.TemplateId);
        if (template is null) return NotFound();
        var json = template.Design.GetRawText();
        await ValidateDesignAsync(json, ownerId);
        return await CreateFromDesignAsync(ownerId, NormalizeTitle(template.Title), json);
    }

    private async Task<ActionResult<DocumentResponse>> CreateFromDesignAsync(Guid ownerId, string title, string designJson)
    {
        var now = DateTimeOffset.UtcNow;
        var document = new Document
        {
            Id = Guid.NewGuid(), OwnerId = ownerId, Title = title, CurrentRevisionId = Guid.NewGuid(),
            Version = 1, CreatedAt = now, UpdatedAt = now
        };
        var revision = NewRevision(document, document.CurrentRevisionId, revisionNumber: 1, documentVersion: 1, designJson, null, now);

        await using var transaction = await database.Database.BeginTransactionAsync(HttpContext.RequestAborted);
        database.Documents.Add(document);
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        database.DocumentRevisions.Add(revision);
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        await new DocumentQuotaService(database, options).AddBytesAsync(ownerId, revision.SerializedBytes, HttpContext.RequestAborted);
        await transaction.CommitAsync(HttpContext.RequestAborted);
        var response = ToDocumentResponse(document, revision);
        SetEtag(response.ETag);
        return CreatedAtAction(nameof(Get), new { id = document.Id }, response);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<DocumentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<DocumentResponse>> Get(Guid id)
    {
        var ownerId = CurrentOwnerId();
        var document = await database.Documents.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == id && row.OwnerId == ownerId && row.DeletedAt == null, HttpContext.RequestAborted);
        if (document is null) return NotFound();
        var revision = await database.DocumentRevisions.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == document.CurrentRevisionId && row.DocumentId == id && row.OwnerId == ownerId, HttpContext.RequestAborted);
        if (revision is null) throw new InvalidOperationException("A document current revision is missing despite the database constraint.");
        var response = ToDocumentResponse(document, revision);
        SetEtag(response.ETag);
        return Ok(response);
    }

    [HttpGet("{id:guid}/revisions/{revisionId:guid}")]
    [ProducesResponseType<DocumentRevisionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<DocumentRevisionResponse>> GetRevision(Guid id, Guid revisionId)
    {
        var revision = await database.DocumentRevisions.AsNoTracking().SingleOrDefaultAsync(
            row => row.OwnerId == CurrentOwnerId() && row.DocumentId == id && row.Id == revisionId,
            HttpContext.RequestAborted);
        return revision is null ? NotFound() : Ok(ToRevisionResponse(revision));
    }

    [HttpPost("{id:guid}/revisions")]
    [ProducesResponseType<DocumentSaveResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status428PreconditionRequired, "application/problem+json")]
    public async Task<ActionResult<DocumentSaveResponse>> SaveRevision(Guid id, SaveDocumentRevisionRequest request)
    {
        var ownerId = CurrentOwnerId();
        if (request.ClientSaveId == Guid.Empty)
            throw new DocresaApiException(StatusCodes.Status400BadRequest, "invalid_save_id", "شناسهٔ ذخیره معتبر نیست.");
        var json = request.Design.GetRawText();
        var checksum = Checksum(json);
        await using var transaction = await database.Database.BeginTransactionAsync(HttpContext.RequestAborted);
        var document = await database.Documents.FromSqlInterpolated(
                $"SELECT * FROM \"Document\" WHERE \"OwnerId\" = {ownerId} AND \"Id\" = {id} FOR UPDATE")
            .SingleOrDefaultAsync(HttpContext.RequestAborted);
        if (document is null) return NotFound();

        var previousSave = await database.DocumentRevisions.SingleOrDefaultAsync(
            revision => revision.OwnerId == ownerId && revision.DocumentId == id && revision.ClientSaveId == request.ClientSaveId,
            HttpContext.RequestAborted);
        if (previousSave is not null)
        {
            if (!string.Equals(previousSave.ContentChecksum, checksum, StringComparison.Ordinal))
                throw new DocresaApiException(StatusCodes.Status409Conflict, "save_id_reused", "شناسهٔ ذخیره برای محتوای دیگری استفاده شده است.");
            var previous = ToSaveResponse(id, previousSave);
            SetEtag(previous.ETag);
            await transaction.CommitAsync(HttpContext.RequestAborted);
            return Ok(previous);
        }
        if (document.DeletedAt is not null) return NotFound();
        RequireIfMatch(document);
        await ValidateDesignAsync(json, ownerId);

        var revisionNumber = await database.DocumentRevisions.Where(row => row.OwnerId == ownerId && row.DocumentId == id)
            .MaxAsync(row => (int?)row.RevisionNumber, HttpContext.RequestAborted) ?? 0;
        var revisionId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var revision = NewRevision(document, revisionId, revisionNumber + 1, document.Version + 1, json, request.ClientSaveId, now);
        var assetIds = GetAssetIds(json);
        document.CurrentRevisionId = revisionId;
        document.Version++;
        document.UpdatedAt = now;
        database.DocumentRevisions.Add(revision);
        foreach (var assetId in assetIds)
            database.DocumentRevisionAssets.Add(new DocumentRevisionAsset { OwnerId = ownerId, DocumentId = id, RevisionId = revisionId, AssetId = assetId });
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        await new DocumentQuotaService(database, options).AddBytesAsync(ownerId, revision.SerializedBytes, HttpContext.RequestAborted);
        await transaction.CommitAsync(HttpContext.RequestAborted);
        var response = ToSaveResponse(id, revision);
        SetEtag(response.ETag);
        return Ok(response);
    }

    [HttpPatch("{id:guid}")]
    [ProducesResponseType<DocumentSummary>(StatusCodes.Status200OK)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status428PreconditionRequired, "application/problem+json")]
    public async Task<ActionResult<DocumentSummary>> Rename(Guid id, RenameDocumentRequest request)
    {
        var document = await LockDocumentAsync(CurrentOwnerId(), id);
        if (document is null || document.DeletedAt is not null) return NotFound();
        RequireIfMatch(document);
        document.Title = NormalizeTitle(request.Title);
        document.Version++;
        document.UpdatedAt = DateTimeOffset.UtcNow;
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        var response = ToSummary(document);
        SetEtag(response.ETag);
        return Ok(response);
    }

    [HttpPost("{id:guid}/duplicate")]
    [ProducesResponseType<DocumentResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    public async Task<ActionResult<DocumentResponse>> Duplicate(Guid id, DuplicateDocumentRequest request)
    {
        var ownerId = CurrentOwnerId();
        var source = await database.DocumentRevisions.AsNoTracking().SingleOrDefaultAsync(
            revision => revision.OwnerId == ownerId && revision.DocumentId == id && revision.Id == request.SourceRevisionId,
            HttpContext.RequestAborted);
        if (source is null) return NotFound();
        await ValidateDesignAsync(source.DesignJson, ownerId);
        var now = DateTimeOffset.UtcNow;
        var document = new Document
        {
            Id = Guid.NewGuid(), OwnerId = ownerId, Title = NormalizeTitle(request.Title), CurrentRevisionId = Guid.NewGuid(),
            Version = 1, CreatedAt = now, UpdatedAt = now
        };
        var revision = NewRevision(document, document.CurrentRevisionId, 1, 1, source.DesignJson, null, now);
        var assetIds = GetAssetIds(source.DesignJson);
        await using var transaction = await database.Database.BeginTransactionAsync(HttpContext.RequestAborted);
        database.Documents.Add(document);
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        database.DocumentRevisions.Add(revision);
        foreach (var assetId in assetIds)
            database.DocumentRevisionAssets.Add(new DocumentRevisionAsset { OwnerId = ownerId, DocumentId = document.Id, RevisionId = revision.Id, AssetId = assetId });
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        await new DocumentQuotaService(database, options).AddBytesAsync(ownerId, revision.SerializedBytes, HttpContext.RequestAborted);
        await transaction.CommitAsync(HttpContext.RequestAborted);
        var response = ToDocumentResponse(document, revision);
        SetEtag(response.ETag);
        return CreatedAtAction(nameof(Get), new { id = document.Id }, response);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status428PreconditionRequired, "application/problem+json")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var document = await LockDocumentAsync(CurrentOwnerId(), id);
        if (document is null || document.DeletedAt is not null) return NotFound();
        RequireIfMatch(document);
        var now = DateTimeOffset.UtcNow;
        document.DeletedAt = now;
        document.UpdatedAt = now;
        document.Version++;
        await using var transaction = await database.Database.BeginTransactionAsync(HttpContext.RequestAborted);
        await database.Datasets.Where(row => row.OwnerId == document.OwnerId && row.SourceDocumentId == document.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.SourceDocumentId, (Guid?)null), HttpContext.RequestAborted);
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        await transaction.CommitAsync(HttpContext.RequestAborted);
        return NoContent();
    }

    private async Task<Document?> LockDocumentAsync(Guid ownerId, Guid id) =>
        await database.Documents.FromSqlInterpolated(
            $"SELECT * FROM \"Document\" WHERE \"OwnerId\" = {ownerId} AND \"Id\" = {id} FOR UPDATE")
        .SingleOrDefaultAsync(HttpContext.RequestAborted);

    private void RequireIfMatch(Document document)
    {
        var supplied = Request.Headers.IfMatch.ToString();
        if (string.IsNullOrWhiteSpace(supplied))
            throw new DocresaApiException(StatusCodes.Status428PreconditionRequired, "precondition_required", "نسخهٔ مورد انتظار را ارسال کنید.");
        var current = CreateEtag(document.Id, document.Version);
        if (!string.Equals(supplied, current, StringComparison.Ordinal))
            throw new DocresaApiException(StatusCodes.Status412PreconditionFailed, "revision_conflict", "نسخهٔ سند تغییر کرده است.",
                currentVersion: document.Version, currentRevisionId: document.CurrentRevisionId, currentEtag: current);
    }

    private async Task ValidateDesignAsync(string json, Guid ownerId)
    {
        var size = Encoding.UTF8.GetByteCount(json);
        if (size > (long)options.Limits.DocumentJsonMiB * 1024 * 1024)
            throw new DocresaApiException(StatusCodes.Status413PayloadTooLarge, "document_too_large", "حجم سند از حد مجاز بیشتر است.");
        var readyAssets = await database.Assets.AsNoTracking()
            .Where(asset => asset.OwnerId == ownerId && asset.State == "ready")
            .Select(asset => asset.Id).ToHashSetAsync(HttpContext.RequestAborted);
        var result = validator.Validate(json, new HashSet<string>(["vazirmatn", "noto-sans"], StringComparer.Ordinal), readyAssets, options.Limits.MaxGroupDepth);
        if (!result.IsValid)
            throw new DocresaApiException(StatusCodes.Status422UnprocessableEntity, result.Code ?? "invalid_document", "ساختار سند معتبر نیست.");
    }

    private static HashSet<Guid> GetAssetIds(string json)
    {
        using var parsed = JsonDocument.Parse(json);
        var ids = new HashSet<Guid>();
        Visit(parsed.RootElement, ids);
        return ids;
    }

    private static void Visit(JsonElement value, ISet<Guid> ids)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in value.EnumerateObject())
            {
                if (property.NameEquals("assetId") && property.Value.ValueKind == JsonValueKind.String)
                    ids.Add(property.Value.GetGuid());
                else Visit(property.Value, ids);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray()) Visit(item, ids);
        }
    }

    private Guid CurrentOwnerId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var ownerId)
            ? ownerId
            : throw new DocresaApiException(StatusCodes.Status401Unauthorized, "unauthorized", "برای انجام این درخواست وارد شوید.");
    }

    private string NormalizeTitle(string? title)
    {
        var normalized = title?.Trim() ?? string.Empty;
        if (normalized.Length is < 1 or > 200)
            throw new DocresaApiException(StatusCodes.Status400BadRequest, "invalid_title", "عنوان باید بین ۱ تا ۲۰۰ نویسه باشد.");
        return normalized;
    }

    private static DocumentRevision NewRevision(Document document, Guid revisionId, int revisionNumber, long documentVersion, string json, Guid? clientSaveId, DateTimeOffset now) => new()
    {
        Id = revisionId,
        OwnerId = document.OwnerId,
        DocumentId = document.Id,
        RevisionNumber = revisionNumber,
        DocumentVersion = documentVersion,
        SchemaVersion = "1",
        DesignJson = json,
        SerializedBytes = Encoding.UTF8.GetByteCount(json),
        ContentChecksum = Checksum(json),
        ClientSaveId = clientSaveId,
        CreatedAt = now
    };

    private static string CreateBlankDesign(double widthMm, double heightMm, string backgroundColor) => JsonSerializer.Serialize(new
    {
        schemaVersion = 1,
        page = new { width = widthMm, height = heightMm, unit = "mm", background = new { kind = "color", color = backgroundColor.ToLowerInvariant() } },
        elements = Array.Empty<object>(),
        variables = Array.Empty<object>(),
        guides = Array.Empty<object>()
    });

    private static string Checksum(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string CreateEtag(Guid id, long version) => $"\"doc-{id:D}-v{version}\"";
    private void SetEtag(string etag) => Response.Headers.ETag = etag;
    private static DocumentSummary ToSummary(Document document) => new(document.Id, document.Title, document.CurrentRevisionId, document.Version, document.CreatedAt, document.UpdatedAt, CreateEtag(document.Id, document.Version));
    private static DocumentResponse ToDocumentResponse(Document document, DocumentRevision revision) => new(
        document.Id, document.Title, document.CurrentRevisionId, document.Version, document.CreatedAt, document.UpdatedAt,
        CreateEtag(document.Id, document.Version), ParseDesign(revision.DesignJson));
    private static DocumentRevisionResponse ToRevisionResponse(DocumentRevision revision) => new(
        revision.Id, revision.DocumentId, revision.RevisionNumber, revision.DocumentVersion, revision.SchemaVersion,
        ParseDesign(revision.DesignJson), revision.SerializedBytes, revision.ContentChecksum,
        revision.ClientSaveId, revision.CreatedAt);
    private static JsonElement ParseDesign(string json)
    {
        using var parsed = JsonDocument.Parse(json);
        return parsed.RootElement.Clone();
    }
    private static DocumentSaveResponse ToSaveResponse(Guid documentId, DocumentRevision revision) => new(
        documentId, revision.Id, revision.RevisionNumber, CreateEtag(documentId, revision.DocumentVersion), revision.CreatedAt);
    private static string EncodeCursor(Document document) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes($"{document.UpdatedAt.UtcTicks}|{document.Id:D}"));

    private static (DateTimeOffset UpdatedAt, Guid Id) DecodeCursor(string cursor)
    {
        try
        {
            var parts = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(cursor)).Split('|', 2);
            if (parts.Length == 2 && long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var utcTicks)
                && Guid.TryParse(parts[1], out var id))
                return (new DateTimeOffset(utcTicks, TimeSpan.Zero), id);
        }
        catch (FormatException) { }
        catch (ArgumentOutOfRangeException) { }
        throw new DocresaApiException(StatusCodes.Status400BadRequest, "invalid_cursor", "نشانگر صفحه معتبر نیست.");
    }
}

public sealed record CreateDocumentRequest([param: System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(200, MinimumLength = 1)] string Title,
    [param: System.ComponentModel.DataAnnotations.Range(10, 2000)] double WidthMm,
    [param: System.ComponentModel.DataAnnotations.Range(10, 2000)] double HeightMm,
    [param: System.ComponentModel.DataAnnotations.RegularExpression("^#[0-9A-Fa-f]{6}$")] string BackgroundColor = "#FFFFFF");
public sealed record CreateFromTemplateRequest([param: System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(80, MinimumLength = 1)] string TemplateId);
public sealed record SaveDocumentRevisionRequest([param: System.ComponentModel.DataAnnotations.Required] Guid ClientSaveId, JsonElement Design);
public sealed record RenameDocumentRequest([param: System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(200, MinimumLength = 1)] string Title);
public sealed record DuplicateDocumentRequest([param: System.ComponentModel.DataAnnotations.Required] Guid SourceRevisionId,
    [param: System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(200, MinimumLength = 1)] string Title);
public sealed record DocumentListResponse(DocumentSummary[] Items, string? NextCursor);
public sealed record DocumentSummary(Guid Id, string Title, Guid CurrentRevisionId, long Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, string ETag);
public sealed record DocumentResponse(Guid Id, string Title, Guid CurrentRevisionId, long Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, string ETag, JsonElement Design);
public sealed record DocumentRevisionResponse(Guid Id, Guid DocumentId, int RevisionNumber, long DocumentVersion, string SchemaVersion, JsonElement Design, long SerializedBytes, string ContentChecksum, Guid? ClientSaveId, DateTimeOffset CreatedAt);
public sealed record DocumentSaveResponse(Guid DocumentId, Guid RevisionId, int RevisionNumber, string ETag, DateTimeOffset SavedAt);
