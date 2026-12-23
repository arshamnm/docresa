using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Docresa.Api.Services;

public sealed record DatasetColumnV1([property: JsonPropertyName("id")] Guid Id, [property: JsonPropertyName("header")] string Header);
public sealed record DatasetTableV1([property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("columns")] IReadOnlyList<DatasetColumnV1> Columns,
    [property: JsonPropertyName("rows")] IReadOnlyList<IReadOnlyList<string>> Rows);
public sealed record DatasetTableCheck(DatasetTableV1? Table, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings);

public static class DatasetTableV1Policy
{
    public static DatasetTableCheck NormalizeAndValidate(JsonElement input, int maxColumns, int maxRows, int maxCellCharacters)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        if (input.ValueKind != JsonValueKind.Object || !input.TryGetProperty("schemaVersion", out var version)
            || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var schemaVersion) || schemaVersion != 1
            || !input.TryGetProperty("columns", out var columns) || columns.ValueKind != JsonValueKind.Array
            || !input.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array)
            return new(null, ["invalid_dataset"], []);
        if (columns.GetArrayLength() > maxColumns || rows.GetArrayLength() > maxRows)
            return new(null, ["dataset_limit_exceeded"], []);
        if (columns.GetArrayLength() == 0)
            return new(null, ["empty_columns"], []);
        var normalizedColumns = new List<DatasetColumnV1>(columns.GetArrayLength());
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var column in columns.EnumerateArray())
        {
            if (column.ValueKind != JsonValueKind.Object || !column.TryGetProperty("id", out var id)
                || id.ValueKind != JsonValueKind.String || !Guid.TryParse(id.GetString(), out var columnId)
                || columnId == Guid.Empty || !column.TryGetProperty("header", out var header) || header.ValueKind != JsonValueKind.String)
            { errors.Add("invalid_column"); continue; }
            var display = header.GetString()!.Normalize(NormalizationForm.FormC);
            var key = display.Trim().ToUpperInvariant();
            if (display.Length > 200) errors.Add("header_too_long");
            if (key.Length == 0) errors.Add("empty_header");
            else if (!seen.Add(key)) errors.Add("duplicate_header");
            normalizedColumns.Add(new(columnId, display));
        }
        var normalizedRows = new List<IReadOnlyList<string>>(rows.GetArrayLength());
        foreach (var row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() != columns.GetArrayLength())
            { errors.Add("row_width_mismatch"); continue; }
            var cells = new List<string>(columns.GetArrayLength());
            foreach (var cell in row.EnumerateArray())
            {
                if (cell.ValueKind != JsonValueKind.String) { errors.Add("cell_must_be_string"); continue; }
                var value = cell.GetString()!.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
                if (value.Length > maxCellCharacters) errors.Add("value_too_long");
                cells.Add(value);
            }
            normalizedRows.Add(cells);
        }
        if (errors.Count > 0) return new(null, errors.Distinct().ToArray(), warnings);
        return new(new DatasetTableV1(1, normalizedColumns, normalizedRows), errors, warnings);
    }

    public static string Serialize(DatasetTableV1 table) => JsonSerializer.Serialize(table);
    public static string NormalizeHeaderKey(string value) => value.Normalize(NormalizationForm.FormC).Trim().ToUpperInvariant();
}
