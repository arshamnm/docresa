using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Docresa.Api.Infrastructure;
using Docresa.Api.Services;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Documents;
using Docresa.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Docresa.Infrastructure.Storage;

namespace Docresa.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/generation")]
[Produces("application/json")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class GenerationController(
    DocresaDbContext database,
    DocumentV1Validator documentValidator,
    DocresaOptions options,
    IPrivateFileStore files) : ControllerBase
{
    private const string RendererReleaseId = "renderer-v1";
    private const string FontReleaseId = "docresa-fonts-1";

    [HttpPost("validate")]
    [ProducesResponseType<GenerationValidationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<GenerationValidationResponse>> Validate(GenerationRequestV1 request)
    {
        EnsureRequestShape(request);
        var ownerId = CurrentOwnerId();
        var documentRevision = await database.DocumentRevisions.AsNoTracking().SingleOrDefaultAsync(
            row => row.OwnerId == ownerId && row.Id == request.DocumentRevisionId, HttpContext.RequestAborted);
        if (documentRevision is null) return NotFound();
        var document = await database.Documents.AsNoTracking().SingleOrDefaultAsync(
            row => row.OwnerId == ownerId && row.Id == documentRevision.DocumentId && row.DeletedAt == null,
            HttpContext.RequestAborted);
        if (document is null) return NotFound();

        var datasetRevision = await database.DatasetRevisions.AsNoTracking().SingleOrDefaultAsync(
            row => row.OwnerId == ownerId && row.Id == request.DatasetRevisionId, HttpContext.RequestAborted);
        if (datasetRevision is null) return NotFound();
        var dataset = await database.Datasets.AsNoTracking().SingleOrDefaultAsync(
            row => row.OwnerId == ownerId && row.Id == datasetRevision.DatasetId && row.DeletedAt == null,
            HttpContext.RequestAborted);
        if (dataset is null) return NotFound();

        if (!TryReadDesign(documentRevision.DesignJson, out var design, out var designRoot)
            || !TryReadTable(datasetRevision.DataJson, out var table))
            throw new DocresaApiException(StatusCodes.Status400BadRequest, "invalid_saved_revision", "نسخهٔ ذخیره‌شده معتبر نیست.");

        using (design)
        {
        var diagnostics = new List<GenerationDiagnostic>();
        var aggregate = new Dictionary<string, int>(StringComparer.Ordinal);
        var invalidRows = new HashSet<int>();
        void Add(string code, int? rowIndex = null, Guid? variableId = null, Guid? columnId = null)
        {
            aggregate[code] = aggregate.GetValueOrDefault(code) + 1;
            if (rowIndex is { } invalidIndex && !IsWarning(code)) invalidRows.Add(invalidIndex);
            if (diagnostics.Count < 200) diagnostics.Add(new(code, rowIndex, variableId, columnId));
        }

        var columns = table.Columns.ToDictionary(column => column.Id);
        var rows = ResolveRows(request.RowSelection, table.Rows.Count, Add);
        if (rows.Count == 0) Add("empty_selection");
        var referencedIds = ReferencedVariableIds(designRoot);
        var variables = designRoot.GetProperty("variables").EnumerateArray()
            .Select(value => new VariableInfo(value.GetProperty("id").GetGuid(), value.GetProperty("key").GetString()!,
                value.GetProperty("label").GetString()!, value.GetProperty("required").GetBoolean(),
                value.GetProperty("defaultValue").ValueKind == JsonValueKind.Null ? null : value.GetProperty("defaultValue").GetString()))
            .Where(variable => referencedIds.Contains(variable.Id)).ToArray();

        var bindingByVariable = new Dictionary<Guid, GenerationBindingV1>();
        foreach (var binding in request.Bindings)
        {
            if (binding.Source is not ("column" or "default")
                || binding.Source == "column" && binding.ColumnId is null
                || binding.Source == "default" && binding.ColumnId is not null)
                Add("invalid_binding", variableId: binding.VariableId, columnId: binding.ColumnId);
            if (!referencedIds.Contains(binding.VariableId) || !bindingByVariable.TryAdd(binding.VariableId, binding))
                Add("invalid_binding", variableId: binding.VariableId, columnId: binding.ColumnId);
            if (binding.Source == "column" && (binding.ColumnId is null || !columns.ContainsKey(binding.ColumnId.Value)))
                Add("unknown_column", variableId: binding.VariableId, columnId: binding.ColumnId);
        }

        foreach (var variable in variables)
            if (!bindingByVariable.ContainsKey(variable.Id) && !(variable.DefaultValue is not null && !variable.Required))
                Add("unmapped_variable", variableId: variable.Id);

        var usedColumns = bindingByVariable.Values.Where(binding => binding.Source == "column" && binding.ColumnId is not null)
            .Select(binding => binding.ColumnId!.Value).ToHashSet();
        foreach (var column in table.Columns.Where(column => !usedColumns.Contains(column.Id))) Add("unused_column", columnId: column.Id);

        foreach (var rowIndex in rows)
        {
            if (rowIndex < 0 || rowIndex >= table.Rows.Count) { Add("invalid_row_index", rowIndex); continue; }
            var row = table.Rows[rowIndex];
            if (row.All(string.IsNullOrWhiteSpace)) Add("empty_row", rowIndex);
            foreach (var variable in variables)
            {
                bindingByVariable.TryGetValue(variable.Id, out var binding);
                var value = binding?.Source == "column" && binding.ColumnId is { } columnId && columns.ContainsKey(columnId)
                    ? row[ColumnIndex(table, columnId)]
                    : binding?.Source == "default" || binding is null ? variable.DefaultValue : null;
                if (string.IsNullOrWhiteSpace(value) && variable.Required)
                    Add("missing_required_value", rowIndex, variable.Id, binding?.ColumnId);
                else if (value is not null && value.Length > options.Limits.MaxTextCharacters)
                    Add("value_too_long", rowIndex, variable.Id, binding?.ColumnId);
                if (binding?.Source == "default" && !string.IsNullOrWhiteSpace(value))
                    Add("default_substitution", rowIndex, variable.Id);
            }
        }

        ValidateOutput(request.Output, designRoot, columns, Add);
        if (request.Output.FilenameTemplate is { } parts && (request.Output.FilenameColumnId is not null
            || parts.Length is < 1 or > 32 || parts.Any(part => part is null
                || (part.Text is null) == (part.VariableId is null)
                || part.Text is { Length: > 120 } || part.VariableId is { } variableId && !referencedIds.Contains(variableId))
            || parts.Sum(part => part?.Text?.Length ?? 0) > 120))
            Add("invalid_output_options");
        var readyAssets = await database.Assets.AsNoTracking().Where(asset => asset.OwnerId == ownerId && asset.State == "ready")
            .Select(asset => asset.Id).ToHashSetAsync(HttpContext.RequestAborted);
        var semantic = documentValidator.Validate(documentRevision.DesignJson,
            new HashSet<string>(["vazirmatn", "noto-sans"], StringComparer.Ordinal), readyAssets, options.Limits.MaxGroupDepth);
        if (!semantic.IsValid)
            foreach (var code in semantic.Errors) Add(code == "asset_not_ready" ? "missing_asset" : "invalid_document");
        // Clip is a layout policy. Actual overflow is measured in the rendered preview.

        var warningCodes = aggregate.Where(pair => IsWarning(pair.Key)).Select(pair => pair.Key).Order(StringComparer.Ordinal).ToArray();
        var errorCount = aggregate.Where(pair => !IsWarning(pair.Key)).Sum(pair => pair.Value);
        var validRows = rows.Count(rowIndex => rowIndex >= 0 && rowIndex < table.Rows.Count && !invalidRows.Contains(rowIndex));
        return Ok(new GenerationValidationResponse(errorCount == 0, rows.Count, validRows,
            errorCount, warningCodes, diagnostics.ToArray(), diagnostics.Count < aggregate.Values.Sum(),
            aggregate.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => new DiagnosticCount(pair.Key, pair.Value)).ToArray(),
            "previewed_rows_only"));
        }
    }

    [HttpPost("/api/v1/batches")]
    [ProducesResponseType<BatchSubmissionResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<BatchSubmissionResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<BatchSubmissionResponse>> CreateBatch(
        GenerationRequestV1 request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey)
    {
        EnsureRequestShape(request);
        var ownerId = CurrentOwnerId();
        if (!Guid.TryParse(idempotencyKey, out var idempotencyId))
            throw new DocresaApiException(StatusCodes.Status400BadRequest, "idempotency_key_required", "کلید یکتای ارسال معتبر نیست.");
        var fingerprint = PayloadFingerprint(request);
        var existing = await FindSubmissionAsync(ownerId, idempotencyId, HttpContext.RequestAborted);
        if (existing is not null) return await ExistingSubmissionAsync(existing, fingerprint, HttpContext.RequestAborted);

        try
        {
            await using var transaction = await database.Database.BeginTransactionAsync(HttpContext.RequestAborted);
            var account = await database.Users.FromSqlInterpolated(
                    $"SELECT * FROM \"AspNetUsers\" WHERE \"Id\" = {ownerId} FOR UPDATE")
                .SingleOrDefaultAsync(HttpContext.RequestAborted);
            if (account is null || account.AccountState != "active") return NotFound();

            existing = await FindSubmissionAsync(ownerId, idempotencyId, HttpContext.RequestAborted);
            if (existing is not null)
            {
                await transaction.CommitAsync(HttpContext.RequestAborted);
                return await ExistingSubmissionAsync(existing, fingerprint, HttpContext.RequestAborted);
            }

            if (!options.Processing.BatchAdmissionEnabled)
                throw new DocresaApiException(StatusCodes.Status503ServiceUnavailable, "batch_admission_disabled", "پذیرش تولید گروهی موقتاً غیرفعال است.");

            var validationAction = await Validate(request);
            var validation = validationAction.Value;
            if (validation is null && validationAction.Result is ObjectResult objectResult)
                validation = objectResult.Value as GenerationValidationResponse;
            if (validation is null) return validationAction.Result!;
            if (!validation.CanGenerate)
                throw new DocresaApiException(StatusCodes.Status422UnprocessableEntity, "generation_validation_failed", "خطاهای داده یا نگاشت را اصلاح کنید.",
                    diagnostic: JsonSerializer.Serialize(validation));
            var acknowledged = (request.AcknowledgedWarningCodes ?? []).ToHashSet(StringComparer.Ordinal);
            var requiredWarnings = validation.WarningCodes.ToHashSet(StringComparer.Ordinal);
            if (!acknowledged.SetEquals(requiredWarnings))
                throw new DocresaApiException(StatusCodes.Status422UnprocessableEntity, "warning_acknowledgement_required", "هشدارهای تولید را بررسی و تأیید کنید.",
                    diagnostic: JsonSerializer.Serialize(new { requiredWarningCodes = validation.WarningCodes }));

            var workerReady = await database.WorkerHeartbeats.AsNoTracking().AnyAsync(worker =>
                worker.HealthCode == "healthy" && worker.GenerationHealthCode == "healthy"
                && worker.ConfigVersion == options.ConfigVersion
                && worker.LastHeartbeatAt >= DateTimeOffset.UtcNow.AddSeconds(-Math.Max(30, options.Worker.HeartbeatSeconds * 3)),
                HttpContext.RequestAborted);
            if (!workerReady)
                throw new DocresaApiException(StatusCodes.Status503ServiceUnavailable, "generation_worker_unavailable", "کارگر سازگار تولید در دسترس نیست.");

            await database.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(74123811, 1)", HttpContext.RequestAborted);
            var activeCount = await database.Batches.CountAsync(batch => batch.OwnerId == ownerId
                && (batch.Status == "queued" || batch.Status == "running"),
                HttpContext.RequestAborted);
            if (activeCount >= options.Limits.MaxActiveBatchesPerUser)
                throw new DocresaApiException(StatusCodes.Status429TooManyRequests, "active_batch_limit", "یک تولید گروهی در حال اجرا است.");
            var recentSubmissions = await database.BatchSubmissions.CountAsync(
                row => row.OwnerId == ownerId && row.CreatedAt >= DateTimeOffset.UtcNow.AddHours(-1), HttpContext.RequestAborted);
            if (recentSubmissions >= options.Limits.MaxBatchesPerUserPerHour)
                throw new DocresaApiException(StatusCodes.Status429TooManyRequests, "batch_rate_limit", "تعداد درخواست‌های تولید در این ساعت به حد مجاز رسیده است.");
            var queuedCount = await database.Batches.CountAsync(batch => batch.Status == "queued", HttpContext.RequestAborted);
            if (queuedCount >= options.Limits.MaxQueuedBatchesGlobal)
                throw new DocresaApiException(StatusCodes.Status429TooManyRequests, "batch_queue_full", "صف تولید موقتاً پر است.");

            var scratchRequired = checked((long)(options.Limits.MaxBatchScratchMiB + options.Limits.MinFreeStorageMiB) * 1024 * 1024);
            if (files.GetAvailableBytes(PrivateStorageArea.BatchScratch) < scratchRequired)
                throw new DocresaApiException(StatusCodes.Status507InsufficientStorage, "batch_scratch_unavailable", "فضای موقت کافی برای تولید وجود ندارد.");

            var reservedBytes = checked((long)options.Limits.MaxArtifactMiB * 1024 * 1024);
            if (reservedBytes <= 0)
                throw new DocresaApiException(StatusCodes.Status503ServiceUnavailable, "batch_reservation_unavailable", "تنظیم ظرفیت فایل تولیدی معتبر نیست.");
            await new DocumentQuotaService(database, options).ReserveInTransactionAsync(ownerId, reservedBytes, HttpContext.RequestAborted);

            var selectedRows = await ResolveSelectedRowsAsync(ownerId, request, HttpContext.RequestAborted);
            var outputNames = await ResolveOutputNamesAsync(ownerId, request, selectedRows, HttpContext.RequestAborted);
            var documentRevision = await database.DocumentRevisions.AsNoTracking().SingleAsync(
                row => row.OwnerId == ownerId && row.Id == request.DocumentRevisionId, HttpContext.RequestAborted);
            var datasetRevision = await database.DatasetRevisions.AsNoTracking().SingleAsync(
                row => row.OwnerId == ownerId && row.Id == request.DatasetRevisionId, HttpContext.RequestAborted);
            var documentTitle = await database.Documents.AsNoTracking().Where(
                    row => row.OwnerId == ownerId && row.Id == documentRevision.DocumentId)
                .Select(row => row.Title).SingleAsync(HttpContext.RequestAborted);
            var datasetName = await database.Datasets.AsNoTracking().Where(
                    row => row.OwnerId == ownerId && row.Id == datasetRevision.DatasetId)
                .Select(row => row.Name).SingleAsync(HttpContext.RequestAborted);
            var now = DateTimeOffset.UtcNow;
            var batch = new Batch
            {
                Id = Guid.NewGuid(), OwnerId = ownerId, DocumentRevisionId = request.DocumentRevisionId,
                DatasetRevisionId = request.DatasetRevisionId, DocumentTitleSnapshot = documentTitle, DatasetNameSnapshot = datasetName,
                SelectedRowsJson = JsonSerializer.Serialize(selectedRows),
                BindingsJson = JsonSerializer.Serialize(request.Bindings.OrderBy(binding => binding.VariableId)),
                OutputOptionsJson = JsonSerializer.Serialize(new
                {
                    request.Output.Format,
                    Dpi = request.Output.Dpi ?? options.Output.DefaultDpi,
                    JpegBackground = request.Output.JpegBackground ?? options.Output.JpegBackground,
                    request.Output.FilenameColumnId,
                    request.Output.FilenameTemplate,
                    options.Output.JpegQuality
                }),
                FontReleaseId = FontReleaseId, RendererReleaseId = RendererReleaseId,
                Status = "queued", RequestedCount = selectedRows.Length, ReservedBytes = reservedBytes,
                Version = 1, CreatedAt = now, UpdatedAt = now,
                RetainUntil = now.AddDays(options.Retention.BatchMetadataDays)
            };
            var items = selectedRows.Select((index, position) => new BatchItem
            {
                Id = Guid.NewGuid(), OwnerId = ownerId, BatchId = batch.Id, RowIndex = index,
                OutputName = outputNames[position], Status = "pending", CreatedAt = now, UpdatedAt = now
            }).ToArray();
            var submission = new BatchSubmission
            {
                Id = Guid.NewGuid(), OwnerId = ownerId, IdempotencyKey = idempotencyId, BatchId = batch.Id,
                PayloadFingerprint = fingerprint, CreatedAt = now
            };
            database.Batches.Add(batch);
            database.BatchItems.AddRange(items);
            database.BatchSubmissions.Add(submission);
            await database.SaveChangesAsync(HttpContext.RequestAborted);
            await transaction.CommitAsync(HttpContext.RequestAborted);
            var result = new BatchSubmissionResponse(batch.Id, batch.Status, batch.RequestedCount, batch.Version,
                batch.DocumentRevisionId, batch.DatasetRevisionId, batch.CreatedAt, batch.RetainUntil);
            Response.Headers.Location = $"/api/v1/batches/{batch.Id:D}";
            return Accepted(result);
        }
        catch (DbUpdateException)
        {
            var winner = await FindSubmissionAsync(ownerId, idempotencyId, HttpContext.RequestAborted);
            if (winner is not null) return await ExistingSubmissionAsync(winner, fingerprint, HttpContext.RequestAborted);
            throw;
        }
    }

    private async Task<BatchSubmission?> FindSubmissionAsync(Guid ownerId, Guid idempotencyId, CancellationToken cancellationToken) =>
        await database.BatchSubmissions.AsNoTracking().SingleOrDefaultAsync(
            row => row.OwnerId == ownerId && row.IdempotencyKey == idempotencyId, cancellationToken);

    private async Task<ActionResult<BatchSubmissionResponse>> ExistingSubmissionAsync(
        BatchSubmission submission, string fingerprint, CancellationToken cancellationToken)
    {
        if (!string.Equals(submission.PayloadFingerprint, fingerprint, StringComparison.Ordinal))
            throw new DocresaApiException(StatusCodes.Status409Conflict, "idempotency_key_reused", "این کلید قبلاً برای درخواست دیگری استفاده شده است.");
        var batch = await database.Batches.AsNoTracking().SingleAsync(
            row => row.OwnerId == submission.OwnerId && row.Id == submission.BatchId, cancellationToken);
        return Ok(new BatchSubmissionResponse(batch.Id, batch.Status, batch.RequestedCount, batch.Version,
            batch.DocumentRevisionId, batch.DatasetRevisionId, batch.CreatedAt, batch.RetainUntil));
    }

    private async Task<int[]> ResolveSelectedRowsAsync(Guid ownerId, GenerationRequestV1 request, CancellationToken cancellationToken)
    {
        var revision = await database.DatasetRevisions.AsNoTracking().SingleAsync(
            row => row.OwnerId == ownerId && row.Id == request.DatasetRevisionId, cancellationToken);
        using var json = JsonDocument.Parse(revision.DataJson);
        var table = DatasetTableV1Policy.NormalizeAndValidate(json.RootElement, 100, 500, 2000).Table!;
        return request.RowSelection.Kind == "all"
            ? Enumerable.Range(0, table.Rows.Count).ToArray()
            : request.RowSelection.Indices!.Distinct().Order().ToArray();
    }

    private async Task<string[]> ResolveOutputNamesAsync(Guid ownerId, GenerationRequestV1 request, int[] selectedRows,
        CancellationToken cancellationToken)
    {
        var json = await database.DatasetRevisions.AsNoTracking().Where(row => row.OwnerId == ownerId
                && row.Id == request.DatasetRevisionId).Select(row => row.DataJson).SingleAsync(cancellationToken);
        using var document = JsonDocument.Parse(json);
        var table = DatasetTableV1Policy.NormalizeAndValidate(document.RootElement, options.Limits.MaxColumns,
            options.Limits.MaxRows, options.Limits.MaxCellCharacters).Table!;
        var columnIndex = request.Output.FilenameColumnId is { } columnId
            ? table.Columns.Select((column, index) => (column.Id, index)).Single(pair => pair.Id == columnId).index
            : -1;
        Dictionary<Guid, string?> defaults = [];
        if (request.Output.FilenameTemplate is not null)
        {
            var designJson = await database.DocumentRevisions.AsNoTracking().Where(row => row.OwnerId == ownerId
                && row.Id == request.DocumentRevisionId).Select(row => row.DesignJson).SingleAsync(cancellationToken);
            using var design = JsonDocument.Parse(designJson);
            defaults = design.RootElement.GetProperty("variables").EnumerateArray().ToDictionary(
                variable => variable.GetProperty("id").GetGuid(), variable => variable.GetProperty("defaultValue").GetString());
        }
        var bindings = request.Bindings.ToDictionary(binding => binding.VariableId);
        var columnIndices = table.Columns.Select((column, index) => (column.Id, index)).ToDictionary(pair => pair.Id, pair => pair.index);
        var extension = request.Output.Format switch { "pdf" => ".pdf", "png" => ".png", _ => ".jpg" };
        return selectedRows.Select(rowIndex =>
        {
            var source = request.Output.FilenameTemplate is { } parts
                ? string.Concat(parts.Select(part => part.VariableId is { } id
                    ? bindings.TryGetValue(id, out var binding) && binding.Source == "column" && binding.ColumnId is { } boundColumn
                        ? table.Rows[rowIndex][columnIndices[boundColumn]] : defaults.GetValueOrDefault(id)
                    : part.Text))
                : columnIndex >= 0 ? table.Rows[rowIndex][columnIndex] : string.Empty;
            if (request.Output.FilenameTemplate is not null)
                source = System.Text.RegularExpressions.Regex.Replace(source.Normalize(NormalizationForm.FormC).Trim(), @"\s+", "_");
            var stem = new string(source.Normalize(NormalizationForm.FormKC).Trim()
                .Where(character => char.IsLetterOrDigit(character) || character is '-' or '_').Take(80).ToArray()).Trim('-','_');
            if (string.IsNullOrWhiteSpace(stem)) stem = "row";
            return $"{stem}_{rowIndex + 1:0000}{extension}";
        }).ToArray();
    }

    private static string PayloadFingerprint(GenerationRequestV1 request)
    {
        var canonical = new
        {
            request.DocumentRevisionId,
            request.DatasetRevisionId,
            RowSelection = request.RowSelection.Kind == "all"
                ? new { request.RowSelection.Kind, Indices = (int[]?)null }
                : new { request.RowSelection.Kind, Indices = request.RowSelection.Indices?.Distinct().Order().ToArray() },
            Bindings = (request.Bindings ?? []).OrderBy(binding => binding.VariableId)
                .Select(binding => new { binding.VariableId, binding.Source, binding.ColumnId }).ToArray(),
            request.Output,
            AcknowledgedWarningCodes = (request.AcknowledgedWarningCodes ?? []).Distinct().Order(StringComparer.Ordinal).ToArray()
        };
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(canonical))));
    }

    private static void EnsureRequestShape(GenerationRequestV1 request)
    {
        if (request is null || request.RowSelection is null || request.Bindings is null || request.Output is null
            || request.AcknowledgedWarningCodes is null)
            throw new DocresaApiException(StatusCodes.Status400BadRequest, "invalid_generation_request", "ساختار درخواست تولید معتبر نیست.");
    }

    private static List<int> ResolveRows(RowSelectionV1 selection, int rowCount, Action<string, int?, Guid?, Guid?> add)
    {
        if (selection.Kind == "all")
        {
            if (selection.Indices is not null) add("invalid_row_selection", null, null, null);
            return Enumerable.Range(0, rowCount).ToList();
        }
        if (selection.Kind != "indices" || selection.Indices is null || selection.Indices.Length == 0)
        { add("empty_selection", null, null, null); return []; }
        if (selection.Indices.Length > 500 || selection.Indices.Distinct().Count() != selection.Indices.Length)
            add("invalid_row_selection", null, null, null);
        return selection.Indices.Distinct().Order().Take(500).ToList();
    }

    private static bool TryReadDesign(string json, out JsonDocument document, out JsonElement root)
    {
        try { document = JsonDocument.Parse(json); root = document.RootElement; return root.ValueKind == JsonValueKind.Object; }
        catch (JsonException) { document = null!; root = default; return false; }
    }

    private static bool TryReadTable(string json, out DatasetTableV1 table)
    {
        try
        {
            using var parsed = JsonDocument.Parse(json);
            var validation = DatasetTableV1Policy.NormalizeAndValidate(parsed.RootElement, 100, 500, 2000);
            table = validation.Table!;
            return table is not null;
        }
        catch (JsonException) { table = null!; return false; }
    }

    private static HashSet<Guid> ReferencedVariableIds(JsonElement root)
    {
        var ids = new HashSet<Guid>();
        Visit(root.GetProperty("elements"), ids);
        return ids;
    }

    private static void Visit(JsonElement element, HashSet<Guid> ids)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("kind", out var kind) && kind.GetString() == "variable"
                && element.TryGetProperty("variableId", out var variableId) && variableId.TryGetGuid(out var id)) ids.Add(id);
            foreach (var property in element.EnumerateObject()) Visit(property.Value, ids);
        }
        else if (element.ValueKind == JsonValueKind.Array) foreach (var child in element.EnumerateArray()) Visit(child, ids);
    }

    private static int ColumnIndex(DatasetTableV1 table, Guid id)
    {
        for (var i = 0; i < table.Columns.Count; i++) if (table.Columns[i].Id == id) return i;
        return -1;
    }

    private void ValidateOutput(GenerationOutputV1 output, JsonElement root, IReadOnlyDictionary<Guid, DatasetColumnV1> columns,
        Action<string, int?, Guid?, Guid?> add)
    {
        if (output.Format is not ("pdf" or "png" or "jpeg")) add("invalid_output_format", null, null, null);
        if (output.Format == "pdf" ? output.Dpi is not null : output.Dpi is null || !options.Output.AllowedDpi.Contains(output.Dpi.Value))
            add("invalid_output_dimensions", null, null, null);
        if (output.Format == "jpeg" ? output.JpegBackground is null || !System.Text.RegularExpressions.Regex.IsMatch(output.JpegBackground, "^#[0-9a-fA-F]{6}$") : output.JpegBackground is not null)
            add("invalid_output_options", null, null, null);
        if (output.FilenameColumnId is { } id)
        {
            if (!columns.ContainsKey(id)) add("unknown_column", null, null, id);
        }
        var page = root.GetProperty("page");
        var width = page.GetProperty("width").GetDouble();
        var height = page.GetProperty("height").GetDouble();
        var unit = page.GetProperty("unit").GetString();
        var dpi = output.Dpi ?? options.Output.DefaultDpi;
        var scale = unit == "mm" ? dpi / 25.4 : unit == "in" ? dpi : dpi / 96d;
        if (!double.IsFinite(width * height * scale * scale) || width <= 0 || height <= 0
            || output.Format != "pdf" && width * height * scale * scale / 1_000_000d > options.Limits.MaxOutputMegapixels)
            add("invalid_output_dimensions", null, null, null);
    }

    private static bool ContainsClipText(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("kind", out var kind) && kind.GetString() == "text"
                && root.TryGetProperty("overflow", out var overflow) && overflow.GetString() == "clip") return true;
            foreach (var property in root.EnumerateObject()) if (ContainsClipText(property.Value)) return true;
        }
        else if (root.ValueKind == JsonValueKind.Array) foreach (var item in root.EnumerateArray()) if (ContainsClipText(item)) return true;
        return false;
    }

    private Guid CurrentOwnerId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var ownerId) ? ownerId
            : throw new DocresaApiException(StatusCodes.Status401Unauthorized, "unauthorized", "برای انجام این درخواست وارد شوید.");
    }

    private static bool IsWarning(string code) => code is "unused_column" or "default_substitution" or "text_clipping_possible";
    private sealed record VariableInfo(Guid Id, string Key, string Label, bool Required, string? DefaultValue);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GenerationRequestV1(
    Guid DocumentRevisionId,
    Guid DatasetRevisionId,
    RowSelectionV1 RowSelection,
    GenerationBindingV1[] Bindings,
    GenerationOutputV1 Output,
    string[] AcknowledgedWarningCodes);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RowSelectionV1(string Kind, int[]? Indices = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GenerationBindingV1(Guid VariableId, string Source, Guid? ColumnId = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GenerationOutputV1(string Format, int? Dpi, string? JpegBackground, Guid? FilenameColumnId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FilenameTemplatePartV1[]? FilenameTemplate = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FilenameTemplatePartV1(string? Text, Guid? VariableId);
public sealed record GenerationDiagnostic(string Code, int? RowIndex, Guid? VariableId, Guid? ColumnId);
public sealed record DiagnosticCount(string Code, int Count);
public sealed record GenerationValidationResponse(bool CanGenerate, int SelectedRows, int ValidRows, int ErrorCount,
    string[] WarningCodes, GenerationDiagnostic[] Diagnostics, bool DiagnosticsTruncated, DiagnosticCount[] AggregateCounts,
    string LayoutValidation);
public sealed record BatchSubmissionResponse(Guid Id, string Status, int RequestedCount, long Version,
    Guid DocumentRevisionId, Guid DatasetRevisionId, DateTimeOffset CreatedAt, DateTimeOffset RetainUntil);
