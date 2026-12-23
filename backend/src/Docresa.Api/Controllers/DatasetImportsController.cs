using System.Globalization;
using System.IO.Compression;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using CsvHelper;
using Docresa.Api.Infrastructure;
using Docresa.Api.Services;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Persistence;
using Docresa.Infrastructure.Storage;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Docresa.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/dataset-imports")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class DatasetImportsController(DocresaDbContext database, DocresaOptions options, IPrivateFileStore files) : ControllerBase
{
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(24);
    private static readonly SemaphoreSlim ParserGate = new(2, 2);
    private static readonly TimeSpan ParserDeadline = TimeSpan.FromSeconds(10);
    private const int MaxImportBytes = 10 * 1024 * 1024;
    private const int MaxParsedBytes = 8 * 1024 * 1024;
    private const int MaxRows = 500;
    private const int MaxColumns = 100;

    [HttpPost]
    [Consumes("application/octet-stream")]
    [RequestSizeLimit(10L * 1024 * 1024)]
    public async Task<ActionResult<DatasetImportResponse>> Upload([FromQuery] string fileName)
    {
        var extension = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        if (extension is not (".csv" or ".xlsx"))
            throw new DocresaApiException(415, "unsupported_dataset_file", "فقط فایل CSV یا XLSX پشتیبانی می‌شود.");
        var ownerId = CurrentOwnerId();
        var safeName = (Path.GetFileName(fileName ?? string.Empty) ?? string.Empty).Trim();
        if (safeName.Length is < 1 or > 255 || safeName.Any(char.IsControl))
            throw new DocresaApiException(400, "invalid_file_name", "نام فایل معتبر نیست.");
        if (Request.ContentLength is > MaxImportBytes) throw TooLarge();
        var reserved = Request.ContentLength is > 0 ? Request.ContentLength.Value : MaxImportBytes;
        var sourceAssetId = Guid.NewGuid();
        var importId = Guid.NewGuid();
        var quota = new DocumentQuotaService(database, options);
        await quota.ReserveAsync(ownerId, reserved, HttpContext.RequestAborted);
        PrivateFileKey? sourceKey = null;
        var committed = false;
        try
        {
            try { sourceKey = await files.StageAsync(Request.Body, PrivateStorageArea.Staging, ownerId, sourceAssetId, MaxImportBytes, HttpContext.RequestAborted); }
            catch (InvalidDataException) { throw TooLarge(); }
            var bytes = await ReadSourceAsync(sourceKey.Value, HttpContext.RequestAborted);
            if (bytes.Length == 0) throw new DocresaApiException(400, "empty_import", "فایل واردسازی خالی است.");
            DatasetInspection inspection;
            try { inspection = await RunParserAsync(token => Inspect(bytes, extension, token), HttpContext.RequestAborted); }
            catch (DocresaApiException) { throw; }
            catch (DecoderFallbackException) { throw new DocresaApiException(422, "invalid_utf8", "فایل CSV باید با UTF-8 ذخیره شده باشد."); }
            catch (Exception exception) when (exception is FormatException or InvalidDataException or CsvFormatException or OpenXmlPackageException)
            { throw new DocresaApiException(422, "invalid_dataset_file", "ساختار فایل واردسازی معتبر نیست."); }
            var now = DateTimeOffset.UtcNow;
            var checksum = Convert.ToHexStringLower(SHA256.HashData(bytes));
            var asset = new Asset
            {
                Id = sourceAssetId, OwnerId = ownerId, StorageKey = sourceKey.Value.Value,
                MediaType = extension == ".csv" ? "text/csv" : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                ByteSize = bytes.Length, Checksum = checksum, State = "staging", CreatedAt = now
            };
            var row = new DatasetImport
            {
                Id = importId, OwnerId = ownerId, SourceAssetId = sourceAssetId, FileName = safeName,
                MediaType = asset.MediaType, SourceBytes = bytes.Length, WorksheetDescriptorsJson = JsonSerializer.Serialize(inspection.Worksheets),
                SelectedDelimiter = inspection.Delimiter, ReportJson = JsonSerializer.Serialize(new DatasetImportReport(inspection.Diagnostics)),
                State = "inspected", Version = 1, CreatedAt = now, UpdatedAt = now, ExpiresAt = now + SessionLifetime
            };
            await using var tx = await database.Database.BeginTransactionAsync(HttpContext.RequestAborted);
            database.Assets.Add(asset);
            database.DatasetImports.Add(row);
            await quota.CommitReservationInTransactionAsync(ownerId, reserved, bytes.Length, HttpContext.RequestAborted);
            await database.SaveChangesAsync(HttpContext.RequestAborted);
            await tx.CommitAsync(HttpContext.RequestAborted);
            committed = true;
            sourceKey = null;
            SetEtag(row);
            return CreatedAtAction(nameof(Get), new { id = row.Id }, ToResponse(row));
        }
        finally
        {
            if (sourceKey is { } key) await files.RemoveAsync(key, CancellationToken.None);
            if (!committed)
            {
                database.ChangeTracker.Clear();
                await quota.ReleaseReservationAsync(ownerId, reserved, CancellationToken.None);
            }
        }
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<DatasetImportResponse>> Get(Guid id)
    {
        var row = await Owned(id);
        if (row is null || row.ExpiresAt <= DateTimeOffset.UtcNow && row.State is not ("committed" or "canceled")) return NotFound();
        SetEtag(row);
        return Ok(ToResponse(row));
    }

    [HttpPost("{id:guid}/parse")]
    public async Task<ActionResult<DatasetImportResponse>> Parse(Guid id, ParseDatasetImportRequest request)
    {
        await using var tx = await database.Database.BeginTransactionAsync(HttpContext.RequestAborted);
        var row = await LockOwned(id);
        if (row is null) return NotFound();
        if (row.ExpiresAt <= DateTimeOffset.UtcNow) throw new DocresaApiException(410, "import_expired", "مهلت واردسازی به پایان رسیده است.");
        RequireVersion(row, request.ExpectedVersion);
        if (row.State is not ("inspected" or "parsed")) throw Conflict("import_not_ready");
        var source = await database.Assets.AsNoTracking().SingleOrDefaultAsync(
            asset => asset.OwnerId == row.OwnerId && asset.Id == row.SourceAssetId && asset.State == "staging", HttpContext.RequestAborted);
        if (source is null) return NotFound();
        var bytes = await ReadSourceAsync(new PrivateFileKey(source.StorageKey), HttpContext.RequestAborted);
        ParsedDataset parsed;
        if (row.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            var delimiter = request.Delimiter ?? row.SelectedDelimiter;
            if (delimiter is not ("," or ";" or "\t")) throw new DocresaApiException(422, "delimiter_required", "جداکنندهٔ CSV را انتخاب کنید.");
            try { parsed = await RunParserAsync(token => ParseCsv(bytes, delimiter, token), HttpContext.RequestAborted); }
            catch (DocresaApiException) { throw; }
            catch (Exception exception) when (exception is FormatException or CsvFormatException)
            { throw new DocresaApiException(422, "invalid_csv", "ساختار نقل‌قول‌ها در فایل CSV معتبر نیست."); }
            row.SelectedDelimiter = delimiter;
        }
        else
        {
            var worksheet = request.WorksheetName;
            if (string.IsNullOrWhiteSpace(worksheet)) throw new DocresaApiException(422, "worksheet_required", "کاربرگ را انتخاب کنید.");
            try { parsed = await RunParserAsync(token => ParseXlsx(bytes, worksheet, token), HttpContext.RequestAborted); }
            catch (DocresaApiException) { throw; }
            catch (Exception exception) when (exception is InvalidDataException or FormatException or OpenXmlPackageException)
            { throw new DocresaApiException(422, "invalid_xlsx", "ساختار فایل XLSX معتبر نیست."); }
            row.SelectedWorksheetName = worksheet;
        }
        var json = DatasetTableV1Policy.Serialize(parsed.Table);
        if (Encoding.UTF8.GetByteCount(json) > MaxParsedBytes)
            throw new DocresaApiException(413, "parsed_dataset_too_large", "حجم دادهٔ استخراج‌شده از حد مجاز بیشتر است.");
        row.ParsedDataJson = json;
        row.ReportJson = JsonSerializer.Serialize(new DatasetImportReport(parsed.Diagnostics));
        row.State = "parsed";
        row.Version++;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        await tx.CommitAsync(HttpContext.RequestAborted);
        SetEtag(row);
        return Ok(ToResponse(row));
    }

    [HttpGet("{id:guid}/preview")]
    public async Task<IActionResult> Preview(Guid id)
    {
        var row = await Owned(id);
        if (row is null || row.State != "parsed" || row.ParsedDataJson is null) return NotFound();
        SetEtag(row);
        return Content(row.ParsedDataJson, "application/json", Encoding.UTF8);
    }

    [HttpPost("{id:guid}/commit")]
    public async Task<ActionResult<DatasetImportCommitResponse>> Commit(Guid id, CommitDatasetImportRequest request)
    {
        var ownerId = CurrentOwnerId();
        await using var tx = await database.Database.BeginTransactionAsync(HttpContext.RequestAborted);
        var import = await database.DatasetImports.FromSqlInterpolated(
            $"SELECT * FROM \"DatasetImport\" WHERE \"OwnerId\" = {ownerId} AND \"Id\" = {id} FOR UPDATE")
            .SingleOrDefaultAsync(HttpContext.RequestAborted);
        if (import is null) return NotFound();
        if (import.State == "committed" && import.ResultingDatasetId is { } priorDataset && import.ResultingRevisionId is { } priorRevision)
        {
            await tx.CommitAsync(HttpContext.RequestAborted);
            return Ok(new DatasetImportCommitResponse(priorDataset, priorRevision, import.Version));
        }
        if (import.ExpiresAt <= DateTimeOffset.UtcNow) throw new DocresaApiException(410, "import_expired", "مهلت واردسازی به پایان رسیده است.");
        RequireVersion(import, request.ExpectedVersion);
        if (import.State != "parsed" || import.ParsedDataJson is null) throw Conflict("import_not_parsed");
        JsonElement data;
        if (request.Data is null || request.Data.Value.ValueKind == JsonValueKind.Undefined)
        {
            using var parsedDocument = JsonDocument.Parse(import.ParsedDataJson);
            data = parsedDocument.RootElement.Clone();
        }
        else data = request.Data.Value;
        var checkedData = DatasetTableV1Policy.NormalizeAndValidate(data, options.Limits.MaxColumns, options.Limits.MaxRows, options.Limits.MaxCellCharacters);
        if (checkedData.Table is null) throw new DocresaApiException(422, "invalid_dataset", "ستون‌ها یا ردیف‌های جدول نیاز به اصلاح دارند.",
            fieldErrors: new Dictionary<string, string[]> { ["data"] = checkedData.Errors.ToArray() });
        if (request.DatasetId is not null && !request.ReplaceExisting)
            throw new DocresaApiException(409, "replacement_confirmation_required", "برای جایگزینی نسخهٔ مجموعه‌داده باید آن را صریحاً تأیید کنید.");
        var table = checkedData.Table;
        var dataJson = DatasetTableV1Policy.Serialize(table);
        var bytes = Encoding.UTF8.GetByteCount(dataJson);
        if (bytes > (long)options.Limits.DatasetJsonMiB * 1024 * 1024) throw TooLarge();
        Dataset dataset;
        DatasetRevision revision;
        var now = DateTimeOffset.UtcNow;
        if (request.DatasetId is { } datasetId)
        {
            dataset = await database.Datasets.FromSqlInterpolated(
                $"SELECT * FROM \"Dataset\" WHERE \"OwnerId\" = {ownerId} AND \"Id\" = {datasetId} FOR UPDATE")
                .SingleOrDefaultAsync(HttpContext.RequestAborted) ?? throw new DocresaApiException(404, "dataset_not_found", "مجموعه‌داده پیدا نشد.");
            if (dataset.DeletedAt is not null) return NotFound();
            RequireDatasetEtag(dataset, request.IfMatch ?? Request.Headers.IfMatch.ToString());
            var next = await database.DatasetRevisions.Where(row => row.OwnerId == ownerId && row.DatasetId == dataset.Id)
                .MaxAsync(row => (int?)row.RevisionNumber, HttpContext.RequestAborted) ?? 0;
            revision = NewRevision(dataset.Id, ownerId, Guid.NewGuid(), next + 1, dataset.Version + 1, dataJson, table, request.ClientSaveId, now);
            dataset.CurrentRevisionId = revision.Id; dataset.Version++; dataset.UpdatedAt = now;
            database.DatasetRevisions.Add(revision);
            await database.Database.ExecuteSqlRawAsync("SET CONSTRAINTS \"FK_Dataset_CurrentRevision\" DEFERRED", HttpContext.RequestAborted);
            await database.SaveChangesAsync(HttpContext.RequestAborted);
        }
        else
        {
            var name = request.Name?.Trim() ?? string.Empty;
            if (name.Length is < 1 or > 200) throw new DocresaApiException(400, "invalid_dataset_name", "نام مجموعه‌داده باید بین ۱ تا ۲۰۰ نویسه باشد.");
            if (await database.Datasets.CountAsync(row => row.OwnerId == ownerId && row.DeletedAt == null, HttpContext.RequestAborted) >= options.Limits.MaxDatasetsPerUser)
                throw new DocresaApiException(409, "dataset_limit_reached", "تعداد مجموعه‌داده‌ها به سقف مجاز رسیده است.");
            dataset = new Dataset { Id = Guid.NewGuid(), OwnerId = ownerId, Name = name, CurrentRevisionId = Guid.NewGuid(), Version = 1, CreatedAt = now, UpdatedAt = now };
            revision = NewRevision(dataset.Id, ownerId, dataset.CurrentRevisionId, 1, 1, dataJson, table, request.ClientSaveId, now);
            await database.Database.ExecuteSqlRawAsync("SET CONSTRAINTS \"FK_Dataset_CurrentRevision\" DEFERRED", HttpContext.RequestAborted);
            database.Datasets.Add(dataset);
            await database.SaveChangesAsync(HttpContext.RequestAborted);
            database.DatasetRevisions.Add(revision);
            await database.SaveChangesAsync(HttpContext.RequestAborted);
        }
        await new DocumentQuotaService(database, options).AddBytesAsync(ownerId, bytes, HttpContext.RequestAborted);
        import.State = "committed"; import.ResultingDatasetId = dataset.Id; import.ResultingRevisionId = revision.Id;
        import.Version++; import.UpdatedAt = now;
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        await tx.CommitAsync(HttpContext.RequestAborted);
        SetEtag(import);
        return Ok(new DatasetImportCommitResponse(dataset.Id, revision.Id, import.Version));
    }

    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<DatasetImportResponse>> Cancel(Guid id, DatasetImportVersionRequest request)
    {
        await using var tx = await database.Database.BeginTransactionAsync(HttpContext.RequestAborted);
        var row = await LockOwned(id);
        if (row is null) return NotFound();
        RequireVersion(row, request.ExpectedVersion);
        if (row.State == "committed") throw Conflict("import_already_committed");
        row.State = "canceled"; row.Version++; row.UpdatedAt = DateTimeOffset.UtcNow;
        await database.SaveChangesAsync(HttpContext.RequestAborted);
        await tx.CommitAsync(HttpContext.RequestAborted);
        SetEtag(row);
        return Ok(ToResponse(row));
    }

    private async Task<DatasetImport?> Owned(Guid id) => await database.DatasetImports.AsNoTracking()
        .SingleOrDefaultAsync(row => row.OwnerId == CurrentOwnerId() && row.Id == id, HttpContext.RequestAborted);
    private async Task<DatasetImport?> LockOwned(Guid id) => await database.DatasetImports.FromSqlInterpolated(
        $"SELECT * FROM \"DatasetImport\" WHERE \"OwnerId\" = {CurrentOwnerId()} AND \"Id\" = {id} FOR UPDATE")
        .SingleOrDefaultAsync(HttpContext.RequestAborted);
    private Guid CurrentOwnerId() => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
        ? id : throw new DocresaApiException(401, "unauthorized", "برای انجام این درخواست وارد شوید.");
    private void RequireVersion(DatasetImport row, long version) { if (version != row.Version) throw new DocresaApiException(412, "import_version_conflict", "نسخهٔ واردسازی تغییر کرده است.", currentVersion: row.Version); }
    private void SetEtag(DatasetImport row) => Response.Headers.ETag = $"\"dataset-import-{row.Id:D}-v{row.Version}\"";
    private static DocresaApiException Conflict(string code) => new(409, code, "وضعیت واردسازی اجازهٔ این عملیات را نمی‌دهد.");
    private static DocresaApiException TooLarge(string code = "dataset_too_large") => new(413, code, "حجم فایل یا جدول از حد مجاز بیشتر است.");
    private static DatasetImportResponse ToResponse(DatasetImport row) => new(row.Id, row.FileName, row.State, row.Version, row.ExpiresAt,
        JsonDocument.Parse(row.WorksheetDescriptorsJson).RootElement.Clone(), JsonDocument.Parse(row.ReportJson).RootElement.Clone(), row.ResultingDatasetId, row.ResultingRevisionId);
    private async Task<byte[]> ReadSourceAsync(PrivateFileKey key, CancellationToken cancellationToken)
    {
        await using var stream = await files.OpenReadAsync(key, cancellationToken);
        if (stream.Length > MaxImportBytes) throw TooLarge();
        using var memory = new MemoryStream((int)stream.Length);
        await stream.CopyToAsync(memory, cancellationToken);
        return memory.ToArray();
    }
    private static DatasetRevision NewRevision(Guid datasetId, Guid ownerId, Guid id, int number, long version, string data,
        DatasetTableV1 table, Guid? clientSaveId, DateTimeOffset now) => new()
    {
        Id = id, OwnerId = ownerId, DatasetId = datasetId, RevisionNumber = number, DatasetVersion = version,
        DataJson = data, ColumnCount = table.Columns.Count, RowCount = table.Rows.Count, SerializedBytes = Encoding.UTF8.GetByteCount(data),
        ContentChecksum = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(data))), ClientSaveId = clientSaveId, CreatedAt = now
    };
    private void RequireDatasetEtag(Dataset dataset, string value)
    {
        var current = $"\"dataset-{dataset.Id:D}-v{dataset.Version}\"";
        if (!string.Equals(current, value, StringComparison.Ordinal))
            throw new DocresaApiException(412, "revision_conflict", "مجموعه‌داده تغییر کرده است.", currentVersion: dataset.Version, currentRevisionId: dataset.CurrentRevisionId, currentEtag: current);
    }

    private async Task<T> RunParserAsync<T>(Func<CancellationToken, T> parse, CancellationToken requestToken)
    {
        var started = Stopwatch.GetTimestamp();
        if (!await ParserGate.WaitAsync(ParserDeadline, requestToken))
            throw new DocresaApiException(503, "dataset_parser_busy", "واردسازی‌های دیگری در حال پردازش هستند.", retryAfterSeconds: 5);
        try
        {
            var remaining = ParserDeadline - Stopwatch.GetElapsedTime(started);
            using var deadline = new CancellationTokenSource(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(requestToken, deadline.Token);
            try
            {
                var result = parse(linked.Token);
                linked.Token.ThrowIfCancellationRequested();
                return result;
            }
            catch (OperationCanceledException) when (!requestToken.IsCancellationRequested)
            {
                throw new DocresaApiException(503, "dataset_parse_timeout", "پردازش فایل بیش از زمان مجاز طول کشید.", retryAfterSeconds: 5);
            }
        }
        finally { ParserGate.Release(); }
    }

    private static DatasetInspection Inspect(byte[] bytes, string extension, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (extension == ".csv")
        {
            _ = new UTF8Encoding(false, true).GetString(bytes);
            var candidates = new List<(string Delimiter, int Count)>();
            foreach (var delimiter in new[] { ",", "\t", ";" })
            {
                try
                {
                    var records = ReadCsv(bytes, delimiter, 25, cancellationToken);
                    var widths = records.Where(record => record.Length > 1).Select(record => record.Length).Distinct().ToArray();
                    if (widths.Length == 1) candidates.Add((delimiter, widths[0]));
                }
                catch (Exception exception) when (exception is CsvFormatException or FormatException) { }
            }
            var selected = candidates.Count == 1 && candidates[0].Count > 1 ? candidates[0].Delimiter : null;
            return new([], selected, selected is null ? [new DatasetImportDiagnostic("delimiter_ambiguous", "warning", null)] : []);
        }
        ValidateXlsxArchive(bytes, cancellationToken);
        using var source = new MemoryStream(bytes, writable: false);
        using var book = SpreadsheetDocument.Open(source, false);
        var sheets = book.WorkbookPart?.Workbook?.Sheets?.Elements<Sheet>().ToArray() ?? [];
        var descriptors = sheets.Select(sheet => new DatasetWorksheetDescriptor(sheet.Name?.Value ?? string.Empty,
            sheet.State?.InnerText is { } state && !string.Equals(state, "visible", StringComparison.OrdinalIgnoreCase))).ToArray();
        if (descriptors.Length == 0) throw new DocresaApiException(422, "no_worksheets", "فایل کاربرگ قابل‌خواندن ندارد.");
        return new(descriptors, null, descriptors.Length > 1 || descriptors.Any(sheet => sheet.Hidden)
            ? [new DatasetImportDiagnostic("worksheet_selection_required", "warning", null)] : []);
    }

    private static ParsedDataset ParseCsv(byte[] bytes, string delimiter, CancellationToken cancellationToken)
    {
        string source;
        try { source = new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException) { throw new DocresaApiException(422, "invalid_utf8", "فایل CSV باید با UTF-8 ذخیره شده باشد."); }
        if (source.Length > 0 && source[0] == '\uFEFF') source = source[1..];
        var records = ReadCsv(Encoding.UTF8.GetBytes(source), delimiter, MaxRows + 2, cancellationToken);
        if (records.Count == 0) throw new DocresaApiException(422, "empty_csv", "فایل CSV رکوردی ندارد.");
        if (records.Count > MaxRows + 1) throw TooLarge();
        var headers = records[0].ToList();
        if (headers.Count > 0) headers[0] = headers[0].TrimStart('\uFEFF');
        var width = headers.Count;
        while (width > 0 && records.All(record => record.Length < width || record[width - 1].Length == 0)) width--;
        headers = headers.Take(width).ToList();
        if (headers.Count > MaxColumns) throw TooLarge();
        var diagnostics = new List<DatasetImportDiagnostic>();
        var ids = Enumerable.Range(0, headers.Count).Select(_ => Guid.NewGuid()).ToArray();
        var columns = headers.Select((header, index) => new DatasetColumnV1(ids[index], header.Normalize(NormalizationForm.FormC))).ToArray();
        var normalizedKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var header in headers)
        {
            var key = DatasetTableV1Policy.NormalizeHeaderKey(header);
            if (key.Length == 0) diagnostics.Add(new("empty_header", "error", 1));
            else if (!normalizedKeys.Add(key)) diagnostics.Add(new("duplicate_header", "error", 1));
        }
        var rows = new List<IReadOnlyList<string>>();
        for (var index = 1; index < records.Count; index++)
        {
            var record = records[index];
            if (record.Length > width && record.Skip(width).Any(value => value.Length > 0))
            { diagnostics.Add(new("row_has_extra_cells", "error", index + 1)); continue; }
            var cells = record.Take(width).ToList();
            if (cells.Count < width) diagnostics.Add(new("short_row_filled", "warning", index + 1));
            while (cells.Count < width) cells.Add(string.Empty);
            if (cells.Any(cell => cell.Length > 1000)) diagnostics.Add(new("cell_too_long", "error", index + 1));
            rows.Add(cells.Select(cell => cell.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n')).ToArray());
        }
        while (rows.Count > 0 && rows[^1].All(string.IsNullOrEmpty)) rows.RemoveAt(rows.Count - 1);
        var report = JsonSerializer.Serialize(new DatasetImportReport(diagnostics));
        var table = new DatasetTableV1(1, columns, rows);
        if (Encoding.UTF8.GetByteCount(DatasetTableV1Policy.Serialize(table)) > MaxParsedBytes) throw TooLarge();
        _ = report;
        return new(table, diagnostics);
    }

    private static List<string[]> ReadCsv(byte[] bytes, string delimiter, int limit, CancellationToken cancellationToken)
    {
        using var csv = CsvReader.Create(bytes, new CsvReaderOptions
        {
            Separator = delimiter[0], HasHeader = false, MalformedData = CsvMalformedDataHandling.Throw,
            SkipEmptyLines = false, AllowLineBreaksInQuotes = true, TrimWhitespace = false, TrackLineNumbers = true,
            IncludeValuesInExceptions = false, MaxRecordSize = MaxImportBytes
        });
        var records = new List<string[]>();
        while (csv.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var record = new string[csv.FieldCount];
            for (var index = 0; index < record.Length; index++) record[index] = csv.GetString(index);
            records.Add(record);
            if (records.Count > limit) break;
        }
        return records;
    }

    private static ParsedDataset ParseXlsx(byte[] bytes, string worksheetName, CancellationToken cancellationToken)
    {
        ValidateXlsxArchive(bytes, cancellationToken);
        using var source = new MemoryStream(bytes, writable: false);
        using var book = SpreadsheetDocument.Open(source, false);
        var workbook = book.WorkbookPart ?? throw new DocresaApiException(422, "invalid_xlsx", "فایل XLSX معتبر نیست.");
        var sheet = workbook.Workbook?.Sheets?.Elements<Sheet>().SingleOrDefault(row => row.Name?.Value == worksheetName)
            ?? throw new DocresaApiException(404, "worksheet_not_found", "کاربرگ انتخاب‌شده پیدا نشد.");
        var worksheetPart = sheet.Id?.Value is { } sheetId && workbook.GetPartById(sheetId) is WorksheetPart selectedPart
            ? selectedPart : throw new DocresaApiException(422, "invalid_xlsx", "ارجاع کاربرگ در فایل XLSX معتبر نیست.");
        var sharedStrings = workbook.SharedStringTablePart?.SharedStringTable?.Elements<SharedStringItem>()
            .Select(item => item.InnerText).ToArray() ?? [];
        var cellFormats = workbook.WorkbookStylesPart?.Stylesheet?.CellFormats?.Elements<CellFormat>().ToArray() ?? [];
        var numberFormats = workbook.WorkbookStylesPart?.Stylesheet?.NumberingFormats?.Elements<NumberingFormat>()
            .ToDictionary(format => (uint)format.NumberFormatId!.Value, format => format.FormatCode?.Value ?? string.Empty) ?? [];
        var rows = new List<(uint FileRow, SortedDictionary<int, string> Cells)>();
        var diagnostics = new List<DatasetImportDiagnostic>();
        var scans = 0;
        using (var reader = OpenXmlReader.Create(worksheetPart))
        {
            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (reader.ElementType == typeof(MergeCell))
                    throw new DocresaApiException(422, "merged_cells_not_supported", "سلول‌های ادغام‌شده پشتیبانی نمی‌شوند؛ داده‌ها را در سلول‌های جداگانه قرار دهید.");
                if (reader.ElementType != typeof(Row)) continue;
                var row = reader.LoadCurrentElement() as Row
                    ?? throw new DocresaApiException(422, "invalid_xlsx", "سطر کاربرگ معتبر نیست.");
                var fileRow = row.RowIndex?.Value ?? (uint)(rows.Count + 1);
                if (fileRow > MaxRows + 1 || rows.Count >= MaxRows + 1) throw TooLarge("xlsx_row_limit");
                var cells = new SortedDictionary<int, string>();
                foreach (var cell in row.Elements<Cell>())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (++scans > (MaxRows + 1) * MaxColumns) throw TooLarge("xlsx_cell_limit");
                    var column = ColumnIndex(cell.CellReference?.Value);
                    if (column is < 0 or >= MaxColumns) throw TooLarge("xlsx_column_limit");
                    if (!string.IsNullOrEmpty(cell.CellFormula?.Text))
                        throw new DocresaApiException(422, "formula_not_supported", "فرمول‌های صفحه‌گسترده پشتیبانی نمی‌شوند؛ مقدارها را جای‌گذاری کنید.");
                    var value = cell.DataType?.InnerText switch
                    {
                        "s" => SharedValue(cell.CellValue?.Text, sharedStrings),
                        "inlineStr" => cell.InlineString?.InnerText ?? string.Empty,
                        "str" => cell.CellValue?.Text ?? string.Empty,
                        "d" => RawUnsupportedCell(cell, fileRow, diagnostics),
                        "b" => cell.CellValue?.Text == "1" ? "TRUE" : "FALSE",
                        "e" => throw new DocresaApiException(422, "cell_error", "سلول دارای خطای صفحه‌گسترده است."),
                        _ => FormatNumericCell(cell, fileRow, cellFormats, numberFormats, diagnostics)
                    };
                    cells[column] = value;
                }
                rows.Add((fileRow, cells));
            }
        }
        var headerPosition = rows.FindIndex(row => row.Cells.Values.Any(value => value.Length > 0));
        if (headerPosition < 0) throw new DocresaApiException(422, "empty_worksheet", "کاربرگ داده‌ای ندارد.");
        var headerRow = rows[headerPosition];
        var width = headerRow.Cells.Count == 0 ? 0 : headerRow.Cells.Keys.Max() + 1;
        if (width is < 1 or > MaxColumns) throw TooLarge("xlsx_column_limit");
        var headerValues = Enumerable.Range(0, width).Select(index => headerRow.Cells.GetValueOrDefault(index, string.Empty)).ToList();
        while (headerValues.Count > 0 && headerValues[^1].Length == 0) headerValues.RemoveAt(headerValues.Count - 1);
        width = headerValues.Count;
        if (width == 0) throw new DocresaApiException(422, "empty_header", "سرستون‌های خالی را اصلاح کنید.");
        var headers = headerValues.ToArray();
        if (headerRow.FileRow > 1) diagnostics.Add(new("header_row_offset", "warning", (int)headerRow.FileRow));
        if (sheet.State is not null && sheet.State.Value != SheetStateValues.Visible) diagnostics.Add(new("hidden_worksheet", "warning", null));
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var header in headers)
        {
            var key = DatasetTableV1Policy.NormalizeHeaderKey(header);
            if (key.Length == 0) diagnostics.Add(new("empty_header", "error", (int)headerRow.FileRow));
            else if (!keys.Add(key)) diagnostics.Add(new("duplicate_header", "error", (int)headerRow.FileRow));
        }
        var columns = headers.Select(header => new DatasetColumnV1(Guid.NewGuid(), header.Normalize(NormalizationForm.FormC))).ToArray();
        var resultRows = new List<IReadOnlyList<string>>();
        for (var index = headerPosition + 1; index < rows.Count; index++)
        {
            var entry = rows[index];
            if (entry.Cells.Any(pair => pair.Key >= width && pair.Value.Length > 0))
            { diagnostics.Add(new("row_has_extra_cells", "error", (int)entry.FileRow)); continue; }
            var values = Enumerable.Range(0, width).Select(column => entry.Cells.GetValueOrDefault(column, string.Empty)
                .Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n')).ToArray();
            if (values.Any(value => value.Length > 1000)) diagnostics.Add(new("cell_too_long", "error", (int)entry.FileRow));
            resultRows.Add(values);
        }
        while (resultRows.Count > 0 && resultRows[^1].All(string.IsNullOrEmpty)) resultRows.RemoveAt(resultRows.Count - 1);
        return new(new DatasetTableV1(1, columns, resultRows), diagnostics);
    }

    private static string FormatNumericCell(Cell cell, uint fileRow, CellFormat[] formats,
        IReadOnlyDictionary<uint, string> customFormats, List<DatasetImportDiagnostic> diagnostics)
    {
        var raw = cell.CellValue?.Text ?? string.Empty;
        if (!decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            return raw;
        var formatId = cell.StyleIndex is { } styleIndex && styleIndex < (uint)formats.Length
            ? (uint)(formats[styleIndex].NumberFormatId?.Value ?? 0) : 0;
        var format = formatId switch
        {
            0 => "General", 1 => "0", 2 => "0.00", 3 => "#,##0", 4 => "#,##0.00",
            _ => customFormats.GetValueOrDefault(formatId, string.Empty)
        };
        if (format.Length is > 1 and <= 30 && format.All(character => character == '0') && decimal.Truncate(value) == value)
        {
            var digits = decimal.Abs(value).ToString("0", CultureInfo.InvariantCulture).PadLeft(format.Length, '0');
            return value < 0 ? $"-{digits}" : digits;
        }
        if (format == "General" || Regex.IsMatch(format, @"^(?:#,##0|0)(?:\.[0#]{1,15})?$", RegexOptions.CultureInvariant))
            return value.ToString("0.#############################", CultureInfo.InvariantCulture);
        diagnostics.Add(new("numeric_format_raw_value", "warning", (int)fileRow));
        return raw;
    }

    private static string RawUnsupportedCell(Cell cell, uint fileRow, List<DatasetImportDiagnostic> diagnostics)
    {
        diagnostics.Add(new("numeric_format_raw_value", "warning", (int)fileRow));
        return cell.CellValue?.Text ?? string.Empty;
    }

    private static void ValidateXlsxArchive(byte[] bytes, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        if (archive.Entries.Count > 1000) throw TooLarge("xlsx_archive_too_large");
        long expanded = 0;
        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = entry.FullName;
            if (name.Contains('\\') || name.StartsWith('/') || name.Split('/').Any(part => part == "..")
                || name.Contains("externalLinks", StringComparison.OrdinalIgnoreCase) || name.Contains("vbaProject", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("xl/embeddings/", StringComparison.OrdinalIgnoreCase))
                throw new DocresaApiException(422, "unsafe_xlsx", "فایل XLSX شامل بخش پشتیبانی‌نشده است.");
            expanded = checked(expanded + entry.Length);
            if (expanded > 100L * 1024 * 1024 || entry.Length > 1024 * 1024 && entry.CompressedLength > 0 && entry.Length / entry.CompressedLength > 100)
                throw TooLarge("xlsx_archive_too_large");
            if (name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
            {
                if (entry.Length > 1024 * 1024) throw TooLarge("xlsx_archive_too_large");
                using var relationship = entry.Open();
                using var reader = new StreamReader(relationship, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                var xml = reader.ReadToEnd();
                if (xml.Contains("TargetMode=\"External\"", StringComparison.OrdinalIgnoreCase))
                    throw new DocresaApiException(422, "external_relationship_not_supported", "پیوندهای خارجی در فایل XLSX پشتیبانی نمی‌شوند.");
            }
        }
    }

    private static string SharedValue(string? raw, string[] values) => int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
        && index >= 0 && index < values.Length ? values[index] : string.Empty;
    private static int ColumnIndex(string? reference)
    {
        if (string.IsNullOrEmpty(reference)) return -1;
        var result = 0;
        foreach (var character in reference)
        {
            if (!char.IsAsciiLetter(character)) break;
            result = checked(result * 26 + char.ToUpperInvariant(character) - 'A' + 1);
        }
        return result - 1;
    }
    private sealed record DatasetInspection(IReadOnlyList<DatasetWorksheetDescriptor> Worksheets, string? Delimiter, IReadOnlyList<DatasetImportDiagnostic> Diagnostics);
    private sealed record ParsedDataset(DatasetTableV1 Table, IReadOnlyList<DatasetImportDiagnostic> Diagnostics);
}

public sealed record ParseDatasetImportRequest(long ExpectedVersion, string? WorksheetName = null, string? Delimiter = null);
public sealed record DatasetImportVersionRequest(long ExpectedVersion);
public sealed record CommitDatasetImportRequest(long ExpectedVersion, string? Name = null, Guid? DatasetId = null,
    bool ReplaceExisting = false, string? IfMatch = null, Guid? ClientSaveId = null, JsonElement? Data = null);
public sealed record DatasetImportCommitResponse(Guid DatasetId, Guid RevisionId, long ImportVersion);
public sealed record DatasetWorksheetDescriptor([property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("hidden")] bool Hidden);
public sealed record DatasetImportDiagnostic([property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("severity")] string Severity, [property: JsonPropertyName("fileRow")] int? FileRow);
public sealed record DatasetImportReport([property: JsonPropertyName("entries")] IReadOnlyList<DatasetImportDiagnostic> Entries);
public sealed record DatasetImportResponse(Guid Id, string FileName, string State, long Version, DateTimeOffset ExpiresAt,
    JsonElement Worksheets, JsonElement Report, Guid? DatasetId, Guid? RevisionId);
