using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Docresa.Api.Infrastructure;
using Docresa.Api.Services;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Persistence;
using Docresa.Infrastructure.Storage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Docresa.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/assets")]
[Produces("application/json")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AssetsController(
    DocresaDbContext database,
    IPrivateFileStore files,
    SvgAssetSanitizer svgSanitizer,
    DocresaOptions options,
    IHostEnvironment environment,
    ILogger<RasterNormalizationService> rasterLogger) : ControllerBase
{
    [HttpPost]
    [Consumes("application/octet-stream", "image/png", "image/jpeg", "image/svg+xml")]
    [RequestSizeLimit(26L * 1024 * 1024)]
    [ProducesResponseType<AssetResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<AssetResponse>> Upload()
    {
        var ownerId = CurrentOwnerId();
        var isSvgHint = string.Equals(Request.ContentType?.Split(';')[0].Trim(), "image/svg+xml", StringComparison.OrdinalIgnoreCase);
        var limitMiB = isSvgHint ? options.Limits.SvgUploadMiB : options.Limits.ImageUploadMiB;
        var maximumBytes = checked((long)limitMiB * 1024 * 1024);
        var reservationBytes = maximumBytes;
        if (Request.ContentLength is > 0 && Request.ContentLength > maximumBytes)
            throw TooLarge();

        var assetId = Guid.NewGuid();
        var quota = new DocumentQuotaService(database, options);
        await quota.ReserveAsync(ownerId, maximumBytes, HttpContext.RequestAborted);
        PrivateFileKey? sourceKey = null;
        PrivateFileKey? normalizedKey = null;
        PrivateFileKey? durableKey = null;
        var reservationCommitted = false;
        try
        {
            try
            {
                sourceKey = await files.StageAsync(Request.Body, PrivateStorageArea.Staging, ownerId, assetId,
                    maximumBytes, HttpContext.RequestAborted);
            }
            catch (InvalidDataException)
            {
                throw TooLarge();
            }
            var inputBytes = await files.GetSizeAsync(sourceKey.Value, HttpContext.RequestAborted);
            if (inputBytes < 1) throw new DocresaApiException(StatusCodes.Status400BadRequest, "empty_asset", "فایل تصویر خالی است.");

            byte[] prefix;
            await using (var input = await files.OpenReadAsync(sourceKey.Value, HttpContext.RequestAborted))
            {
                var buffer = new byte[Math.Min(512, checked((int)inputBytes))];
                var read = await input.ReadAsync(buffer, HttpContext.RequestAborted);
                prefix = buffer.AsSpan(0, read).ToArray();
            }
            var svg = isSvgHint || LooksLikeSvg(prefix);
            var svgMaximumBytes = checked((long)options.Limits.SvgUploadMiB * 1024 * 1024);
            if (svg)
            {
                if (inputBytes > svgMaximumBytes) throw TooLarge();
                SanitizedSvg sanitized;
                await using (var input = await files.OpenReadAsync(sourceKey.Value, HttpContext.RequestAborted))
                {
                    using var memory = new MemoryStream(checked((int)inputBytes));
                    await input.CopyToAsync(memory, HttpContext.RequestAborted);
                    try
                    {
                        sanitized = svgSanitizer.Sanitize(memory.ToArray(), options.Limits.MaxElements, options.Limits.MaxGroupDepth);
                    }
                    catch (SvgTextRequiresOutlineException)
                    {
                        throw new DocresaApiException(StatusCodes.Status422UnprocessableEntity, "svg_text_requires_outline",
                            "متن زنده SVG در این نسخه پشتیبانی نمی‌شود. متن را در فایل مبدأ به مسیر تبدیل کنید و دوباره بارگذاری کنید.");
                    }
                    catch (Exception exception) when (exception is InvalidDataException or System.Xml.XmlException)
                    {
                        throw new DocresaApiException(StatusCodes.Status422UnprocessableEntity, "invalid_svg",
                            "ساختار SVG امن یا پشتیبانی‌شده نیست.", diagnostic: exception.Message);
                    }
                }
                normalizedKey = await files.StageAsync(new MemoryStream(sanitized.Bytes, writable: false), PrivateStorageArea.Staging,
                    ownerId, assetId, svgMaximumBytes, HttpContext.RequestAborted);
                durableKey = await files.PromoteAsync(normalizedKey.Value, PrivateStorageArea.Assets, HttpContext.RequestAborted);
                normalizedKey = null;
                var result = await SaveAssetAsync(ownerId, assetId, durableKey.Value, "image/svg+xml", sanitized.Bytes,
                    sanitized.Width, sanitized.Height, quota, maximumBytes);
                reservationCommitted = true;
                durableKey = null;
                return CreatedAtAction(nameof(Read), new { id = assetId }, result);
            }

            if (!HasRasterSignature(prefix))
                throw new DocresaApiException(StatusCodes.Status422UnprocessableEntity, "invalid_image", "فقط تصویر PNG، JPEG یا SVG پشتیبانی می‌شود.");
            var rasterMaximumBytes = checked((long)options.Limits.ImageUploadMiB * 1024 * 1024);
            if (reservationBytes < rasterMaximumBytes)
            {
                await quota.ReserveAsync(ownerId, rasterMaximumBytes - reservationBytes, HttpContext.RequestAborted);
                reservationBytes = rasterMaximumBytes;
            }
            await using var source = await files.OpenReadAsync(sourceKey.Value, HttpContext.RequestAborted);
            var normalizer = new RasterNormalizationService(files, options, environment, rasterLogger);
            var normalized = await normalizer.NormalizeAsync(source, ownerId, assetId, HttpContext.RequestAborted);
            normalizedKey = normalized.StagedKey;
            durableKey = await files.PromoteAsync(normalizedKey.Value, PrivateStorageArea.Assets, HttpContext.RequestAborted);
            normalizedKey = null;
            var asset = await database.Assets.SingleOrDefaultAsync(row => row.OwnerId == ownerId && row.Id == assetId, HttpContext.RequestAborted);
            if (asset is not null) throw new InvalidOperationException("Generated asset identifier collided.");
            asset = NewAsset(ownerId, assetId, durableKey.Value, "image/png", normalized.Bytes,
                Checksum(await ReadBytesAsync(durableKey.Value)), normalized.Width, normalized.Height);
            await using var transaction = await database.Database.BeginTransactionAsync(HttpContext.RequestAborted);
            database.Assets.Add(asset);
            await quota.CommitReservationInTransactionAsync(ownerId, reservationBytes, normalized.Bytes, HttpContext.RequestAborted);
            await database.SaveChangesAsync(HttpContext.RequestAborted);
            await transaction.CommitAsync(HttpContext.RequestAborted);
            reservationCommitted = true;
            durableKey = null;
            return CreatedAtAction(nameof(Read), new { id = assetId }, ToResponse(asset));
        }
        finally
        {
            try
            {
                if (sourceKey is not null) await files.RemoveAsync(sourceKey.Value, CancellationToken.None);
                if (normalizedKey is not null) await files.RemoveAsync(normalizedKey.Value, CancellationToken.None);
                if (durableKey is not null) await files.RemoveAsync(durableKey.Value, CancellationToken.None);
            }
            finally
            {
                if (!reservationCommitted)
                {
                    database.ChangeTracker.Clear();
                    await quota.ReleaseReservationAsync(ownerId, reservationBytes, CancellationToken.None);
                }
            }
        }
    }

    [HttpGet("{id:guid}")]
    [Produces("image/png", "image/svg+xml")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Read(Guid id)
    {
        var ownerId = CurrentOwnerId();
        var asset = await database.Assets.AsNoTracking().SingleOrDefaultAsync(
            row => row.Id == id && row.OwnerId == ownerId && row.State == "ready", HttpContext.RequestAborted);
        if (asset is null) return NotFound();
        var key = new PrivateFileKey(asset.StorageKey);
        var stream = await files.OpenReadAsync(key, HttpContext.RequestAborted);
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Content-Disposition"] = "inline";
        Response.Headers.CacheControl = "private, no-store";
        if (asset.MediaType == "image/svg+xml") Response.Headers["Content-Security-Policy"] = "default-src 'none'; sandbox";
        return File(stream, asset.MediaType, enableRangeProcessing: false);
    }

    private async Task<AssetResponse> SaveAssetAsync(Guid ownerId, Guid assetId, PrivateFileKey key, string mediaType,
        byte[] bytes, int width, int height, DocumentQuotaService quota, long reservation)
    {
        var asset = NewAsset(ownerId, assetId, key, mediaType, bytes.LongLength, Checksum(bytes), width, height);
        await using var transaction = await database.Database.BeginTransactionAsync(HttpContext.RequestAborted);
        database.Assets.Add(asset);
        await quota.CommitReservationInTransactionAsync(ownerId, reservation, bytes.LongLength, HttpContext.RequestAborted);
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        await transaction.CommitAsync(HttpContext.RequestAborted);
        return ToResponse(asset);
    }

    private static Asset NewAsset(Guid ownerId, Guid id, PrivateFileKey key, string mediaType, long bytes,
        string checksum, int width, int height) => new()
    {
        Id = id, OwnerId = ownerId, StorageKey = key.Value, MediaType = mediaType, ByteSize = bytes,
        Checksum = checksum, Width = width, Height = height, State = "ready", CreatedAt = DateTimeOffset.UtcNow
    };

    private static AssetResponse ToResponse(Asset asset) => new(asset.Id, asset.MediaType, asset.ByteSize,
        asset.Checksum, asset.Width, asset.Height, asset.CreatedAt);

    private async Task<byte[]> ReadBytesAsync(PrivateFileKey key)
    {
        await using var stream = await files.OpenReadAsync(key, HttpContext.RequestAborted);
        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory, HttpContext.RequestAborted);
        return memory.ToArray();
    }

    private Guid CurrentOwnerId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var ownerId)
            ? ownerId
            : throw new DocresaApiException(StatusCodes.Status401Unauthorized, "unauthorized", "برای انجام این درخواست وارد شوید.");
    }

    private static string Checksum(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool HasRasterSignature(byte[] bytes) => bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
        || bytes.Length >= 3 && bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff;
    private static bool LooksLikeSvg(byte[] bytes)
    {
        var text = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return text.StartsWith("<svg", StringComparison.OrdinalIgnoreCase) || text.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase);
    }
    private static DocresaApiException TooLarge() => new(StatusCodes.Status413PayloadTooLarge,
        "asset_too_large", "حجم فایل تصویر از حد مجاز بیشتر است.");
}

public sealed record AssetResponse(Guid Id, string MediaType, long ByteSize, string Checksum, int? Width, int? Height, DateTimeOffset CreatedAt);
