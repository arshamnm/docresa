using System.Text.Json;
using Json.Schema;

namespace Docresa.Infrastructure.Documents;

public sealed record DocumentValidationResult(bool IsValid, string? Code, IReadOnlyList<string> Errors);

public sealed class DocumentV1Validator
{
    private readonly JsonSchema _schema;

    public DocumentV1Validator(string schemaText)
    {
        _schema = JsonSchema.FromText(schemaText, new BuildOptions { SchemaRegistry = new SchemaRegistry() });
    }

    public DocumentValidationResult Validate(
        string json,
        IReadOnlySet<string> supportedFontIds,
        IReadOnlySet<Guid> readyAssetIds,
        int maximumGroupDepth = 8)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return new(false, "invalid_json", ["Document is not valid JSON."]);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("schemaVersion", out var version)
                && version.ValueKind == JsonValueKind.Number
                && version.TryGetInt32(out var versionNumber)
                && versionNumber != 1)
            {
                return new(false, "unsupported_schema_version", ["Only document schema version 1 is supported."]);
            }

            var evaluation = _schema.Evaluate(root, new EvaluationOptions { OutputFormat = OutputFormat.List });
            if (!evaluation.IsValid)
            {
                return new(false, "schema_invalid", ["Document does not satisfy the v1 JSON Schema."]);
            }

            var errors = new HashSet<string>(StringComparer.Ordinal);
            var ids = new HashSet<Guid>();
            var variableIds = new HashSet<Guid>();
            var variableKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var variable in root.GetProperty("variables").EnumerateArray())
            {
                var id = variable.GetProperty("id").GetGuid();
                if (!ids.Add(id)) errors.Add("duplicate_id");
                variableIds.Add(id);
                if (!variableKeys.Add(variable.GetProperty("key").GetString()!)) errors.Add("duplicate_variable_key");
            }

            var background = root.GetProperty("page").GetProperty("background");
            if (background.GetProperty("kind").GetString() == "image")
                CheckAsset(background.GetProperty("assetId").GetGuid(), readyAssetIds, errors);

            VisitElements(root.GetProperty("elements"), 0, maximumGroupDepth, ids, variableIds, supportedFontIds, readyAssetIds, errors);
            return errors.Count == 0
                ? new(true, null, [])
                : new(false, "semantic_invalid", errors.Order(StringComparer.Ordinal).ToArray());
        }
    }

    private static void VisitElements(
        JsonElement elements,
        int depth,
        int maximumGroupDepth,
        HashSet<Guid> ids,
        HashSet<Guid> variables,
        IReadOnlySet<string> fonts,
        IReadOnlySet<Guid> assets,
        HashSet<string> errors)
    {
        foreach (var element in elements.EnumerateArray())
        {
            var id = element.GetProperty("id").GetGuid();
            if (!ids.Add(id)) errors.Add("duplicate_id");
            var matrix = element.GetProperty("transform").EnumerateArray().Select(value => value.GetDouble()).ToArray();
            if (Math.Abs(matrix[0] * matrix[3] - matrix[1] * matrix[2]) < 1e-12) errors.Add("singular_transform");
            var kind = element.GetProperty("kind").GetString();
            if (kind == "line" && element.GetProperty("width").GetDouble() == 0 && element.GetProperty("height").GetDouble() == 0)
                errors.Add("zero_length_line");
            if (kind == "text")
            {
                if (!fonts.Contains(element.GetProperty("fontId").GetString()!)) errors.Add("unsupported_font");
                foreach (var segment in element.GetProperty("segments").EnumerateArray())
                {
                    if (segment.GetProperty("kind").GetString() == "variable" && !variables.Contains(segment.GetProperty("variableId").GetGuid()))
                        errors.Add("unknown_variable");
                }
            }
            if (kind is "image" or "svg") CheckAsset(element.GetProperty("assetId").GetGuid(), assets, errors);
            if (kind == "group")
            {
                if (depth >= maximumGroupDepth) errors.Add("group_depth_exceeded");
                else VisitElements(element.GetProperty("children"), depth + 1, maximumGroupDepth, ids, variables, fonts, assets, errors);
            }
        }
    }

    private static void CheckAsset(Guid assetId, IReadOnlySet<Guid> assets, HashSet<string> errors)
    {
        if (!assets.Contains(assetId)) errors.Add("asset_not_ready");
    }
}
