using System.Text.Json.Nodes;

namespace Docresa.Infrastructure.Documents;

/// <summary>Creates a single editable image layer from a normalized PNG/JPEG import.</summary>
public static class RasterDocumentDraftBuilder
{
    public static (string DraftJson, string ReportJson) Build(int width, int height, Guid assetId, string name = "Imported image")
    {
        if (width is < 1 or > 16_384 || height is < 1 or > 16_384 || assetId == Guid.Empty)
            throw new ArgumentOutOfRangeException(nameof(width), "Normalized raster dimensions and asset ID must be valid.");
        var elementId = Guid.NewGuid().ToString("D");
        var draft = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["page"] = new JsonObject
            {
                ["width"] = width, ["height"] = height, ["unit"] = "px",
                ["background"] = new JsonObject { ["kind"] = "transparent" }
            },
            ["elements"] = new JsonArray(new JsonObject
            {
                ["kind"] = "image", ["id"] = elementId, ["name"] = name,
                ["visible"] = true, ["locked"] = false, ["opacity"] = 1,
                ["width"] = width, ["height"] = height,
                ["transform"] = new JsonArray(1, 0, 0, 1, 0, 0),
                ["assetId"] = assetId.ToString("D"), ["fit"] = "contain"
            }),
            ["variables"] = new JsonArray(),
            ["guides"] = new JsonArray()
        };
        return (draft.ToJsonString(), "{\"entries\":[]}");
    }
}
