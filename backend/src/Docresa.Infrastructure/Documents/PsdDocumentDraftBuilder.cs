using System.Text.Json;
using System.Text.Json.Nodes;

namespace Docresa.Infrastructure.Documents;

/// <summary>Maps the bounded PSD CLI manifest into a reviewable v1 draft and import report.</summary>
public static class PsdDocumentDraftBuilder
{
    public static (string DraftJson, string ReportJson) Build(JsonElement manifest, Func<string, Guid> assetForFile)
    {
        ArgumentNullException.ThrowIfNull(assetForFile);
        var warnings = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var blocking = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var width = manifest.GetProperty("width").GetInt32();
        var height = manifest.GetProperty("height").GetInt32();
        var allIds = new List<string>();
        var elements = ConvertLayers(manifest.GetProperty("layers"), assetForFile, width, height, warnings, blocking, allIds);
        if (manifest.TryGetProperty("report", out var parserReport))
            foreach (var item in parserReport.EnumerateArray())
            {
                var code = item.GetProperty("code").GetString() ?? "psd_warning";
                if (!warnings.TryGetValue(code, out var affected)) warnings[code] = affected = [];
                affected.AddRange(allIds);
            }
        var draft = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["page"] = new JsonObject { ["width"] = width, ["height"] = height, ["unit"] = "px", ["background"] = new JsonObject { ["kind"] = "transparent" } },
            ["elements"] = elements,
            ["variables"] = new JsonArray(),
            ["guides"] = new JsonArray()
        };
        var entries = new JsonArray();
        AddEntries(entries, warnings, "warning");
        AddEntries(entries, blocking, "blocking");
        return (draft.ToJsonString(), new JsonObject { ["entries"] = entries }.ToJsonString());
    }

    private static JsonArray ConvertLayers(JsonElement layers, Func<string, Guid> assetForFile, int canvasWidth, int canvasHeight,
        Dictionary<string, List<string>> warnings, Dictionary<string, List<string>> blocking, List<string> allIds)
    {
        var result = new JsonArray();
        foreach (var layer in layers.EnumerateArray())
        {
            var kind = layer.GetProperty("kind").GetString();
            var sourceId = Guid.NewGuid().ToString("D");
            JsonObject element;
            if (kind == "group")
            {
                element = new JsonObject { ["kind"] = "group", ["children"] = ConvertLayers(layer.GetProperty("children"), assetForFile, canvasWidth, canvasHeight, warnings, blocking, allIds) };
            }
            else if (kind == "raster")
            {
                var fileName = layer.GetProperty("fileName").GetString() ?? throw new InvalidDataException("PSD raster output has no file name.");
                var assetId = assetForFile(fileName);
                if (assetId == Guid.Empty) throw new InvalidDataException("PSD raster output was not normalized.");
                element = new JsonObject { ["kind"] = "image", ["assetId"] = assetId.ToString("D"), ["fit"] = "contain" };
                if (layer.TryGetProperty("blendMode", out var blend) && blend.GetString() is { } blendName && blendName != "normal")
                    Add(warnings, "unsupported_blend_mode", sourceId);
            }
            else if (kind == "text")
                element = JsonNode.Parse(layer.GetProperty("element").GetRawText())!.AsObject();
            else
            {
                Add(blocking, "unsupported_layer_without_fallback", string.Empty);
                continue;
            }

            var layerId = kind == "text" ? element["id"]?.GetValue<string>() ?? sourceId : sourceId;
            allIds.Add(layerId);
            element["id"] = layerId;
            element["name"] = layer.GetProperty("name").GetString() ?? "Imported layer";
            element["visible"] = layer.GetProperty("visible").GetBoolean();
            element["locked"] = false;
            element["opacity"] = layer.GetProperty("opacity").GetDouble();
            var elementWidth = kind == "group" ? canvasWidth : kind == "text" ? element["width"]?.GetValue<double>() ?? 1 : layer.GetProperty("width").GetInt32();
            var elementHeight = kind == "group" ? canvasHeight : kind == "text" ? element["height"]?.GetValue<double>() ?? 1 : layer.GetProperty("height").GetInt32();
            element["width"] = elementWidth;
            element["height"] = elementHeight;
            element["transform"] = new JsonArray(1, 0, 0, 1, layer.GetProperty("left").GetDouble(), layer.GetProperty("top").GetDouble());
            result.Add(element);
        }
        return result;
    }

    private static void AddEntries(JsonArray entries, Dictionary<string, List<string>> source, string severity)
    {
        foreach (var (code, ids) in source.OrderBy(item => item.Key, StringComparer.Ordinal))
            entries.Add(new JsonObject { ["id"] = $"{code}-import", ["code"] = code, ["severity"] = severity,
                ["result"] = severity == "blocking" ? "rejected" : "approximated",
                ["message"] = severity == "blocking" ? "A source layer has no supported faithful fallback." : "A source feature was approximated during import.",
                ["sourcePath"] = null, ["affectedElementIds"] = new JsonArray(ids.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().Select(id => (JsonNode?)JsonValue.Create(id)).ToArray()) });
    }

    private static void Add(Dictionary<string, List<string>> target, string code, string id)
    {
        if (!target.TryGetValue(code, out var ids)) target[code] = ids = [];
        ids.Add(id);
    }
}
