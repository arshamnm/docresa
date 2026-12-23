using System.Security.Claims;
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

namespace Docresa.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/generation")]
[Produces("application/json")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class GenerationController(
    DocresaDbContext database,
    DocumentV1Validator documentValidator,
    DocresaOptions options) : ControllerBase
{
    [HttpPost("validate")]
    [ProducesResponseType<GenerationValidationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<GenerationValidationResponse>> Validate(GenerationRequestV1 request)
    {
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
        var readyAssets = await database.Assets.AsNoTracking().Where(asset => asset.OwnerId == ownerId && asset.State == "ready")
            .Select(asset => asset.Id).ToHashSetAsync(HttpContext.RequestAborted);
        var semantic = documentValidator.Validate(documentRevision.DesignJson,
            new HashSet<string>(["vazirmatn", "noto-sans"], StringComparer.Ordinal), readyAssets, options.Limits.MaxGroupDepth);
        if (!semantic.IsValid)
            foreach (var code in semantic.Errors) Add(code == "asset_not_ready" ? "missing_asset" : "invalid_document");
        if (ContainsClipText(designRoot)) Add("text_clipping_possible");

        var warningCodes = aggregate.Where(pair => IsWarning(pair.Key)).Select(pair => pair.Key).Order(StringComparer.Ordinal).ToArray();
        var errorCount = aggregate.Where(pair => !IsWarning(pair.Key)).Sum(pair => pair.Value);
        var validRows = rows.Count(rowIndex => rowIndex >= 0 && rowIndex < table.Rows.Count && !invalidRows.Contains(rowIndex));
        return Ok(new GenerationValidationResponse(errorCount == 0, rows.Count, validRows,
            errorCount, warningCodes, diagnostics.ToArray(), diagnostics.Count < aggregate.Values.Sum(),
            aggregate.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => new DiagnosticCount(pair.Key, pair.Value)).ToArray(),
            "previewed_rows_only"));
        }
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
public sealed record GenerationOutputV1(string Format, int? Dpi, string? JpegBackground, Guid? FilenameColumnId);
public sealed record GenerationDiagnostic(string Code, int? RowIndex, Guid? VariableId, Guid? ColumnId);
public sealed record DiagnosticCount(string Code, int Count);
public sealed record GenerationValidationResponse(bool CanGenerate, int SelectedRows, int ValidRows, int ErrorCount,
    string[] WarningCodes, GenerationDiagnostic[] Diagnostics, bool DiagnosticsTruncated, DiagnosticCount[] AggregateCounts,
    string LayoutValidation);
