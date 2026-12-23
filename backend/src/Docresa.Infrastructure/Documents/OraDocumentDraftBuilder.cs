using System.Text.Json;
using System.Text.Json.Nodes;
using Docresa.Infrastructure.Storage;

namespace Docresa.Infrastructure.Documents;

/// <summary>Converts bounded OpenRaster stack metadata to a v1 draft using already-normalized asset IDs.</summary>
public static class OraDocumentDraftBuilder
{
    public static (string DraftJson, string ReportJson) Build(OraDocument source, Func<byte[], Guid> registerPng)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(registerPng);
        var warnings = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var elements = ConvertLayers(source.Layers, source.Width, source.Height, registerPng, warnings);
        var draft = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["page"] = new JsonObject
            {
                ["width"] = source.Width, ["height"] = source.Height, ["unit"] = "px",
                ["background"] = new JsonObject { ["kind"] = "transparent" }
            },
            ["elements"] = elements,
            ["variables"] = new JsonArray(),
            ["guides"] = new JsonArray()
        };
        var entries = new JsonArray();
        foreach (var warning in warnings.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            var ids = warning.Value.Distinct(StringComparer.Ordinal).ToArray();
            entries.Add(new JsonObject
            {
                ["id"] = warning.Key,
                ["code"] = warning.Key,
                ["severity"] = "warning",
                ["result"] = "approximated",
                ["message"] = warning.Key == "unsupported_blend_mode"
                    ? "A layer blend operation was imported using normal alpha compositing."
                    : "An OpenRaster layer feature was approximated during import.",
                ["sourcePath"] = null,
                ["affectedElementIds"] = new JsonArray(ids.Select(id => (JsonNode?)JsonValue.Create(id)).ToArray())
            });
        }
        return (draft.ToJsonString(), new JsonObject { ["entries"] = entries }.ToJsonString());
    }

    private static JsonArray ConvertLayers(IReadOnlyList<OraLayer> layers, int canvasWidth, int canvasHeight, Func<byte[], Guid> registerPng,
        Dictionary<string, List<string>> warnings)
    {
        var result = new JsonArray();
        foreach (var layer in layers)
        {
            var id = Guid.NewGuid().ToString("D");
            foreach (var warning in layer.Warnings)
            {
                if (!warnings.TryGetValue(warning, out var affected)) warnings[warning] = affected = [];
                affected.Add(id);
            }
            var width = layer.IsGroup ? canvasWidth : ReadDimension(layer.PngBytes!, 16);
            var height = layer.IsGroup ? canvasHeight : ReadDimension(layer.PngBytes!, 20);
            JsonObject element;
            if (layer.IsGroup)
            {
                element = new JsonObject
                {
                    ["kind"] = "group", ["children"] = ConvertLayers(layer.Children, canvasWidth, canvasHeight, registerPng, warnings)
                };
            }
            else
            {
                var assetId = registerPng(layer.PngBytes!);
                if (assetId == Guid.Empty) throw new InvalidDataException("ORA layer normalization did not return an asset ID.");
                element = new JsonObject { ["kind"] = "image", ["assetId"] = assetId.ToString("D"), ["fit"] = "contain" };
                if (!string.Equals(layer.CompositeOperation, "svg:src-over", StringComparison.Ordinal))
                {
                    if (!warnings.TryGetValue("unsupported_blend_mode", out var affected)) warnings["unsupported_blend_mode"] = affected = [];
                    affected.Add(id);
                }
            }
            element["id"] = id;
            element["name"] = layer.Name;
            element["visible"] = layer.Visible;
            element["locked"] = false;
            element["opacity"] = layer.Opacity;
            element["width"] = width;
            element["height"] = height;
            element["transform"] = new JsonArray(1, 0, 0, 1, layer.X, layer.Y);
            result.Add(element);
        }
        return result;
    }

    private static int ReadDimension(byte[] png, int offset)
    {
        if (png.Length < offset + 4) throw new InvalidDataException("ORA layer PNG dimensions are missing.");
        var value = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset, 4));
        if (value is 0 or > int.MaxValue) throw new InvalidDataException("ORA layer PNG dimensions are invalid.");
        return (int)value;
    }
}
