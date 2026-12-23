using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Docresa.Api.Infrastructure;
using Docresa.Api.Services;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Documents;
using Docresa.Infrastructure.Persistence;
using Docresa.Infrastructure.Storage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Docresa.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/design-imports")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class DesignImportsController(DocresaDbContext database, DocumentV1Validator validator, DocresaOptions options,
    IPrivateFileStore files) : ControllerBase
{
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(24);

    [HttpPost]
    public async Task<ActionResult<DesignImportResponse>> Create(CreateDesignImportRequest request)
    {
        if (request.SourceAssetId == Guid.Empty || request.Format is not ("psd" or "ora" or "svg" or "png" or "jpeg"))
            throw new DocresaApiException(400, "invalid_import", "نوع یا فایل واردسازی معتبر نیست.");
        var owner = CurrentOwnerId();
        var asset = await database.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == request.SourceAssetId && x.OwnerId == owner && x.State == "ready", HttpContext.RequestAborted);
        if (asset is null) return NotFound();
        var now = DateTimeOffset.UtcNow;
        var row = new DesignImport { Id = Guid.NewGuid(), OwnerId = owner, SourceAssetId = asset.Id, DetectedFormat = request.Format,
            State = "queued", ReportJson = "{}", Version = 1, CreatedAt = now, UpdatedAt = now, ExpiresAt = now + SessionLifetime };
        database.DesignImports.Add(row);
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        SetEtag(row);
        return CreatedAtAction(nameof(Get), new { id = row.Id }, ToResponse(row));
    }

    [HttpPost("upload")]
    [Consumes("application/octet-stream")]
    [RequestSizeLimit(52L * 1024 * 1024)]
    [ProducesResponseType<DesignImportResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<DesignImportResponse>> Upload([FromQuery] string format)
    {
        if (format is not ("psd" or "ora" or "svg" or "png" or "jpeg"))
            throw new DocresaApiException(StatusCodes.Status400BadRequest, "invalid_import", "نوع فایل واردسازی معتبر نیست.");
        var owner = CurrentOwnerId();
        var maximumBytes = checked((long)options.Limits.DesignUploadMiB * 1024 * 1024);
        if (Request.ContentLength is > 0 && Request.ContentLength > maximumBytes) throw ImportTooLarge();
        var reservationBytes = Request.ContentLength is > 0 ? Request.ContentLength.Value : maximumBytes;
        var assetId = Guid.NewGuid();
        var importId = Guid.NewGuid();
        var quota = new DocumentQuotaService(database, options);
        await quota.ReserveAsync(owner, reservationBytes, HttpContext.RequestAborted);
        PrivateFileKey? sourceKey = null;
        var reservationCommitted = false;
        try
        {
            try
            {
                sourceKey = await files.StageAsync(Request.Body, PrivateStorageArea.Staging, owner, assetId,
                    maximumBytes, HttpContext.RequestAborted);
            }
            catch (InvalidDataException)
            {
                throw ImportTooLarge();
            }
            var size = await files.GetSizeAsync(sourceKey.Value, HttpContext.RequestAborted);
            if (size == 0) throw new DocresaApiException(StatusCodes.Status400BadRequest, "empty_import", "فایل واردسازی خالی است.");
            byte[] prefix;
            await using (var input = await files.OpenReadAsync(sourceKey.Value, HttpContext.RequestAborted))
            {
                var buffer = new byte[checked((int)Math.Min(size, 512))];
                var read = await input.ReadAsync(buffer, HttpContext.RequestAborted);
                prefix = buffer.AsSpan(0, read).ToArray();
            }
            if (!HasImportSignature(format, prefix))
                throw new DocresaApiException(StatusCodes.Status422UnprocessableEntity, "import_signature_mismatch", "ساختار فایل با نوع انتخاب‌شده سازگار نیست.");
            var now = DateTimeOffset.UtcNow;
            var asset = new Asset
            {
                Id = assetId,
                OwnerId = owner,
                StorageKey = sourceKey.Value.Value,
                MediaType = SourceMediaType(format),
                ByteSize = size,
                Checksum = await ChecksumAsync(sourceKey.Value, HttpContext.RequestAborted),
                State = "staging",
                CreatedAt = now
            };
            var row = new DesignImport
            {
                Id = importId, OwnerId = owner, SourceAssetId = assetId, DetectedFormat = format,
                State = "queued", ReportJson = "{}", Version = 1, CreatedAt = now, UpdatedAt = now,
                ExpiresAt = now + SessionLifetime
            };
            await using var transaction = await database.Database.BeginTransactionAsync(HttpContext.RequestAborted);
            database.Assets.Add(asset);
            database.DesignImports.Add(row);
            await quota.CommitReservationInTransactionAsync(owner, reservationBytes, size, HttpContext.RequestAborted);
            await database.SaveChangesAsync(HttpContext.RequestAborted);
            await transaction.CommitAsync(HttpContext.RequestAborted);
            reservationCommitted = true;
            sourceKey = null;
            SetEtag(row);
            return AcceptedAtAction(nameof(Get), new { id = row.Id }, ToResponse(row));
        }
        finally
        {
            if (sourceKey is not null) await files.RemoveAsync(sourceKey.Value, CancellationToken.None);
            if (!reservationCommitted)
            {
                database.ChangeTracker.Clear();
                await quota.ReleaseReservationAsync(owner, reservationBytes, CancellationToken.None);
            }
        }
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<DesignImportResponse>> Get(Guid id)
    {
        var row = await Owned(id);
        if (row is null || row.ExpiresAt <= DateTimeOffset.UtcNow && row.State is not ("committed" or "canceled")) return NotFound();
        SetEtag(row);
        return Ok(ToResponse(row));
    }

    [HttpGet("{id:guid}/preview")]
    [Produces("application/json")]
    public async Task<IActionResult> Preview(Guid id)
    {
        var row = await Owned(id);
        if (row is null || row.State != "needs_review" || string.IsNullOrWhiteSpace(row.NormalizedDraftJson)) return NotFound();
        Response.Headers.ETag = $"\"import-{row.Id:D}-v{row.Version}\"";
        return Content(row.NormalizedDraftJson, "application/json", Encoding.UTF8);
    }

    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<DesignImportResponse>> Cancel(Guid id, VersionRequest request)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(HttpContext.RequestAborted);
        var row = await LockOwned(id);
        if (row is null) return NotFound();
        RequireVersion(row, request.ExpectedVersion);
        if (row.State == "committed") throw Conflict("import_already_committed");
        if (row.State is not ("canceled" or "failed"))
        {
            row.State = "canceled"; row.LeaseToken = null; row.LeaseOwner = null; row.LeaseExpiresAt = null;
            row.Version++; row.UpdatedAt = DateTimeOffset.UtcNow;
            await database.SaveChangesAsync(HttpContext.RequestAborted);
        }
        await transaction.CommitAsync(HttpContext.RequestAborted);
        SetEtag(row);
        return Ok(ToResponse(row));
    }

    [HttpPost("{id:guid}/commit")]
    [ProducesResponseType<DesignImportCommitResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status410Gone, "application/problem+json")]
    public async Task<ActionResult<DesignImportCommitResponse>> Commit(Guid id, CommitDesignImportRequest request)
    {
        if (request.ClientCommitId == Guid.Empty) throw new DocresaApiException(400, "invalid_commit_id", "شناسهٔ ثبت معتبر نیست.");
        var owner = CurrentOwnerId();
        await using var tx = await database.Database.BeginTransactionAsync(HttpContext.RequestAborted);
        var row = await database.DesignImports.FromSqlInterpolated($"""SELECT * FROM "DesignImport" WHERE "OwnerId" = {owner} AND "Id" = {id} FOR UPDATE""").SingleOrDefaultAsync(HttpContext.RequestAborted);
        if (row is null) return NotFound();
        if (row.ExpiresAt <= DateTimeOffset.UtcNow)
            throw new DocresaApiException(StatusCodes.Status410Gone, "import_expired", "مهلت واردسازی به پایان رسیده است.");
        if (row.State == "committed" && row.ResultingDocumentId is { } previous)
        {
            await tx.CommitAsync(HttpContext.RequestAborted);
            return Ok(new DesignImportCommitResponse(previous, row.Version));
        }
        RequireVersion(row, request.ExpectedVersion);
        if (row.State != "needs_review" || string.IsNullOrWhiteSpace(row.NormalizedDraftJson)) throw Conflict("import_not_ready");
        var assessment = DesignImportReportPolicy.Assess(row.ReportJson, request.AcknowledgedWarningIds, request.AcknowledgeFlattened);
        if (!assessment.CanCommit) throw Conflict(assessment.BlockingCode!);
        var title = request.Title?.Trim() ?? string.Empty;
        if (title.Length is < 1 or > 200) throw new DocresaApiException(400, "invalid_title", "عنوان باید بین ۱ تا ۲۰۰ نویسه باشد.");
        var json = row.NormalizedDraftJson;
        var bytes = Encoding.UTF8.GetByteCount(json);
        if (bytes > (long)options.Limits.DocumentJsonMiB * 1024 * 1024) throw new DocresaApiException(413, "document_too_large", "حجم سند از حد مجاز بیشتر است.");
        var assetIds = GetAssetIds(json);
        var available = await database.Assets.AsNoTracking().Where(a => a.OwnerId == owner && a.State == "ready").Select(a => a.Id).ToHashSetAsync(HttpContext.RequestAborted);
        var valid = validator.Validate(json, new HashSet<string>(["vazirmatn", "noto-sans"], StringComparer.Ordinal), available, options.Limits.MaxGroupDepth);
        if (!valid.IsValid) throw new DocresaApiException(422, valid.Code ?? "invalid_document", "ساختار سند واردشده معتبر نیست.");
        var now = DateTimeOffset.UtcNow;
        var documentId = Guid.NewGuid(); var revisionId = Guid.NewGuid();
        var document = new Document { Id = documentId, OwnerId = owner, Title = title, CurrentRevisionId = revisionId, Version = 1, CreatedAt = now, UpdatedAt = now };
        var revision = new DocumentRevision { Id = revisionId, OwnerId = owner, DocumentId = documentId, RevisionNumber = 1, DocumentVersion = 1,
            SchemaVersion = "1", DesignJson = json, SerializedBytes = bytes, ContentChecksum = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json))), ClientSaveId = request.ClientCommitId, CreatedAt = now };
        database.Documents.Add(document);
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        database.DocumentRevisions.Add(revision);
        foreach (var assetId in assetIds) database.DocumentRevisionAssets.Add(new DocumentRevisionAsset { OwnerId = owner, DocumentId = documentId, RevisionId = revisionId, AssetId = assetId });
        row.State = "committed"; row.ResultingDocumentId = documentId; row.Version++; row.UpdatedAt = now;
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        await new DocumentQuotaService(database, options).AddBytesAsync(owner, bytes, HttpContext.RequestAborted);
        await tx.CommitAsync(HttpContext.RequestAborted);
        SetEtag(row);
        return Ok(new DesignImportCommitResponse(documentId, row.Version));
    }

    private async Task<DesignImport?> Owned(Guid id) => await database.DesignImports.SingleOrDefaultAsync(x => x.Id == id && x.OwnerId == CurrentOwnerId(), HttpContext.RequestAborted);
    private async Task<DesignImport?> LockOwned(Guid id) => await database.DesignImports.FromSqlInterpolated($"""SELECT * FROM "DesignImport" WHERE "OwnerId" = {CurrentOwnerId()} AND "Id" = {id} FOR UPDATE""").SingleOrDefaultAsync(HttpContext.RequestAborted);
    private Guid CurrentOwnerId() => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var owner) ? owner : throw new DocresaApiException(401, "unauthorized", "برای انجام این درخواست وارد شوید.");
    private void RequireVersion(DesignImport row, long version) { if (version != row.Version) throw new DocresaApiException(412, "import_version_conflict", "نسخهٔ واردسازی تغییر کرده است.", currentVersion: row.Version); }
    private void SetEtag(DesignImport row) => Response.Headers.ETag = $"\"import-{row.Id:D}-v{row.Version}\"";
    private static DocresaApiException Conflict(string code) => new(409, code, "وضعیت واردسازی اجازهٔ این عملیات را نمی‌دهد.");
    private static HashSet<Guid> GetAssetIds(string json) { using var doc = JsonDocument.Parse(json); var ids = new HashSet<Guid>(); Visit(doc.RootElement, ids); return ids; }
    private static void Visit(JsonElement value, ISet<Guid> ids) { if (value.ValueKind == JsonValueKind.Object) foreach (var p in value.EnumerateObject()) { if (p.NameEquals("assetId") && p.Value.ValueKind == JsonValueKind.String) ids.Add(p.Value.GetGuid()); else Visit(p.Value, ids); } else if (value.ValueKind == JsonValueKind.Array) foreach (var item in value.EnumerateArray()) Visit(item, ids); }
    private static DesignImportResponse ToResponse(DesignImport row) => new(row.Id, row.DetectedFormat, row.State, row.Version, row.ExpiresAt, row.ReportJson, row.ErrorCode, row.ResultingDocumentId);
    private async Task<string> ChecksumAsync(PrivateFileKey key, CancellationToken cancellationToken)
    {
        await using var stream = await files.OpenReadAsync(key, cancellationToken);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
    }
    private static bool HasImportSignature(string format, byte[] prefix) => format switch
    {
        "psd" => prefix.Length >= 6 && prefix.AsSpan(0, 4).SequenceEqual("8BPS"u8) && prefix[4] == 0 && prefix[5] == 1,
        "ora" => prefix.Length >= 4 && prefix.AsSpan(0, 2).SequenceEqual("PK"u8),
        "png" => prefix.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
        "jpeg" => prefix.Length >= 3 && prefix[0] == 0xff && prefix[1] == 0xd8 && prefix[2] == 0xff,
        "svg" => LooksLikeSvg(prefix),
        _ => false
    };
    private static bool LooksLikeSvg(byte[] bytes)
    {
        var value = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return value.StartsWith("<svg", StringComparison.OrdinalIgnoreCase) || value.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase);
    }
    private static string SourceMediaType(string format) => format switch
    {
        "psd" => "application/vnd.adobe.photoshop", "ora" => "image/openraster", "svg" => "image/svg+xml",
        "png" => "image/png", "jpeg" => "image/jpeg", _ => "application/octet-stream"
    };
    private static DocresaApiException ImportTooLarge() => new(StatusCodes.Status413PayloadTooLarge,
        "import_too_large", "حجم فایل واردسازی از حد مجاز بیشتر است.");
}

public sealed record CreateDesignImportRequest(Guid SourceAssetId, string Format);
public sealed record VersionRequest(long ExpectedVersion);
public sealed record CommitDesignImportRequest(long ExpectedVersion, Guid ClientCommitId, string Title,
    IReadOnlyList<string>? AcknowledgedWarningIds = null, bool AcknowledgeFlattened = false);
public sealed record DesignImportResponse(Guid Id, string Format, string State, long Version, DateTimeOffset ExpiresAt, string ReportJson, string? ErrorCode, Guid? DocumentId);
public sealed record DesignImportCommitResponse(Guid DocumentId, long ImportVersion);
