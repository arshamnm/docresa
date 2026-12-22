using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Docresa.Infrastructure.Storage;

public sealed record OraLayer(
    string Name,
    bool IsGroup,
    int X,
    int Y,
    double Opacity,
    bool Visible,
    string CompositeOperation,
    IReadOnlyList<OraLayer> Children,
    byte[]? PngBytes,
    IReadOnlyList<string> Warnings);

public sealed record OraDocument(int Width, int Height, IReadOnlyList<OraLayer> Layers, byte[]? MergedImagePng);

/// <summary>Reads a bounded OpenRaster file and exposes only allowlisted layer PNGs and stack metadata.</summary>
public sealed class OraArchiveReader
{
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];
    private const string OraMimeType = "image/openraster";

    public OraDocument Read(ReadOnlySpan<byte> source, int maximumArchiveBytes = 64 * 1024 * 1024,
        int maximumExpandedBytes = 128 * 1024 * 1024, int maximumEntryCount = 2048,
        int maximumLayers = 1000, int maximumDepth = 32, int maximumDimension = 20_000,
        long maximumDecodedBytes = 512L * 1024 * 1024)
    {
        if (source.IsEmpty || source.Length > maximumArchiveBytes) throw new InvalidDataException("ORA source size is outside supported limits.");
        using var input = new MemoryStream(source.ToArray(), writable: false);
        using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: false);
        if (archive.Entries.Count is < 2 || archive.Entries.Count > maximumEntryCount) throw new InvalidDataException("ORA archive entry count is outside supported limits.");

        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
        long expandedBytes = 0;
        foreach (var entry in archive.Entries)
        {
            ValidateEntryName(entry.FullName);
            if (entry.FullName.EndsWith('/')) continue;
            if (!entries.TryAdd(entry.FullName, entry)) throw new InvalidDataException("ORA archive contains duplicate paths.");
            expandedBytes = checked(expandedBytes + entry.Length);
            if (entry.Length < 0 || expandedBytes > maximumExpandedBytes) throw new InvalidDataException("ORA expanded size exceeds supported limits.");
            if (entry.CompressedLength == 0 && entry.Length > 0 || entry.CompressedLength > 0 && entry.Length / Math.Max(1, entry.CompressedLength) > 200)
                throw new InvalidDataException("ORA archive compression ratio exceeds supported limits.");
        }

        if (!entries.TryGetValue("mimetype", out var mimeEntry) || ReadEntry(mimeEntry, 128, maximumExpandedBytes).AsSpan().SequenceEqual(System.Text.Encoding.ASCII.GetBytes(OraMimeType)) is false)
            throw new InvalidDataException("ORA mimetype entry is missing or invalid.");
        if (!entries.TryGetValue("stack.xml", out var stackEntry)) throw new InvalidDataException("ORA stack.xml is missing.");
        var stackBytes = ReadEntry(stackEntry, 4 * 1024 * 1024, maximumExpandedBytes);
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = 4 * 1024 * 1024,
            MaxCharactersFromEntities = 0,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true
        };
        using var xmlInput = new MemoryStream(stackBytes, writable: false);
        using var xmlReader = XmlReader.Create(xmlInput, settings);
        var xml = XDocument.Load(xmlReader, LoadOptions.None);
        var root = xml.Root;
        if (root?.Name != "image") throw new InvalidDataException("ORA stack root must be image.");
        RequireAttributes(root, "version", "w", "h", "name");
        var width = ReadDimension(root, "w", maximumDimension);
        var height = ReadDimension(root, "h", maximumDimension);
        var stack = root.Element("stack") ?? throw new InvalidDataException("ORA stack element is missing.");
        RequireAttributes(stack, "name", "opacity", "visibility", "composite-op", "x", "y", "isolation", "mask");
        if (root.Elements().Any(element => element.Name != "stack")) throw new InvalidDataException("ORA image contains unsupported elements.");
        var layerCount = 0;
        long decodedBytes = 0;
        var layers = ReadStack(stack, entries, ref layerCount, ref decodedBytes, maximumDecodedBytes, maximumLayers, maximumDepth, width, height, maximumDimension);

        byte[]? merged = null;
        if (entries.TryGetValue("mergedimage.png", out var mergedEntry))
        {
            merged = ReadEntry(mergedEntry, maximumExpandedBytes, maximumExpandedBytes);
            ValidatePng(merged, width, height, maximumDimension);
            decodedBytes = checked(decodedBytes + checked((long)width * height * 4));
            if (decodedBytes > maximumDecodedBytes) throw new InvalidDataException("ORA decoded pixel budget is exceeded.");
        }
        return new OraDocument(width, height, layers, merged);
    }

    private static IReadOnlyList<OraLayer> ReadStack(XElement stack, IReadOnlyDictionary<string, ZipArchiveEntry> entries,
        ref int count, ref long decodedBytes, long maximumDecodedBytes, int maximumLayers, int maximumDepth,
        int canvasWidth, int canvasHeight, int maximumDimension, int depth = 0)
    {
        if (depth > maximumDepth) throw new InvalidDataException("ORA group nesting exceeds supported limits.");
        var result = new List<OraLayer>();
        foreach (var element in stack.Elements())
        {
            if (element.Name != "layer" && element.Name != "stack") throw new InvalidDataException("ORA stack contains an unsupported element.");
            if (++count > maximumLayers) throw new InvalidDataException("ORA layer count exceeds supported limits.");
            if (element.Name == "stack")
            {
                RequireAttributes(element, "name", "opacity", "visibility", "composite-op", "x", "y", "isolation", "mask");
                var children = ReadStack(element, entries, ref count, ref decodedBytes, maximumDecodedBytes,
                    maximumLayers, maximumDepth, canvasWidth, canvasHeight, maximumDimension, depth + 1);
                result.Add(new OraLayer(ReadName(element), true, ReadOffset(element, "x"), ReadOffset(element, "y"),
                    ReadOpacity(element), ReadVisibility(element), ReadComposite(element), children, null, GetWarnings(element)));
                continue;
            }
            if (element.Elements().Any()) throw new InvalidDataException("ORA layer elements cannot contain children.");
            RequireAttributes(element, "name", "src", "x", "y", "opacity", "visibility", "composite-op", "mask");
            var src = (string?)element.Attribute("src") ?? throw new InvalidDataException("ORA layer source is missing.");
            if (!IsAllowedLayerPath(src) || !entries.TryGetValue(src, out var imageEntry)) throw new InvalidDataException("ORA layer source path is not allowed or does not exist.");
            var bytes = ReadEntry(imageEntry, 32 * 1024 * 1024, 128 * 1024 * 1024);
            var x = ReadOffset(element, "x");
            var y = ReadOffset(element, "y");
            var dimensions = ValidatePng(bytes, canvasWidth, canvasHeight, maximumDimension, requireCanvasMatch: false);
            decodedBytes = checked(decodedBytes + checked((long)dimensions.Width * dimensions.Height * 4));
            if (decodedBytes > maximumDecodedBytes) throw new InvalidDataException("ORA decoded pixel budget is exceeded.");
            result.Add(new OraLayer(ReadName(element), false, x, y, ReadOpacity(element), ReadVisibility(element),
                ReadComposite(element), [], bytes, GetWarnings(element)));
        }
        return result;
    }

    private static void ValidateEntryName(string name)
    {
        if (name.Length is < 1 or > 512 || name.StartsWith('/') || name.Contains('\\') || name.Contains('\0') ||
            name.Contains(':') || name.Split('/').Any(part => part is ".." or ".") || name.StartsWith("/") || name.StartsWith("//"))
            throw new InvalidDataException("ORA archive path is invalid.");
    }

    private static bool IsAllowedLayerPath(string path) => path.StartsWith("data/", StringComparison.Ordinal) &&
        path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && path.Length <= 256 &&
        path.Split('/').Length == 2 && !path.Contains('\\') && !path.Contains(':') && !path.Contains('\0');

    private static byte[] ReadEntry(ZipArchiveEntry entry, int maximumBytes, int expandedLimit)
    {
        if (entry.Length > maximumBytes || entry.Length > expandedLimit) throw new InvalidDataException("ORA entry exceeds supported limits.");
        using var input = entry.Open();
        using var output = new MemoryStream((int)Math.Min(entry.Length, maximumBytes));
        var buffer = new byte[81920];
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (output.Length + read > maximumBytes) throw new InvalidDataException("ORA entry expanded beyond its byte limit.");
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }

    private static (uint Width, uint Height) ValidatePng(byte[] bytes, int expectedWidth, int expectedHeight, int maximumDimension, bool requireCanvasMatch = true)
    {
        if (bytes.Length < 24 || !bytes.AsSpan(0, 8).SequenceEqual(PngSignature) || !bytes.AsSpan(12, 4).SequenceEqual("IHDR"u8))
            throw new InvalidDataException("ORA image entry is not a valid PNG header.");
        var width = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16, 4));
        var height = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20, 4));
        if (width is 0 || height is 0 || width > maximumDimension || height > maximumDimension ||
            requireCanvasMatch && (width != expectedWidth || height != expectedHeight))
            throw new InvalidDataException("ORA PNG dimensions are outside supported limits.");
        return (width, height);
    }

    private static int ReadDimension(XElement element, string attribute, int maximum)
    {
        if (!int.TryParse((string?)element.Attribute(attribute), NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value is < 1 || value > maximum)
            throw new InvalidDataException("ORA canvas dimensions are invalid.");
        return value;
    }

    private static int ReadOffset(XElement element, string attribute)
    {
        var value = (string?)element.Attribute(attribute) ?? "0";
        if (!int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var result) || Math.Abs((long)result) > 1_000_000)
            throw new InvalidDataException("ORA layer offset is invalid.");
        return result;
    }

    private static double ReadOpacity(XElement element)
    {
        var value = (string?)element.Attribute("opacity") ?? "1.0";
        if (!double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var result) || !double.IsFinite(result) || result is < 0 or > 1)
            throw new InvalidDataException("ORA layer opacity is invalid.");
        return result;
    }

    private static bool ReadVisibility(XElement element)
    {
        var value = (string?)element.Attribute("visibility") ?? "visible";
        return value switch { "visible" => true, "hidden" => false, _ => throw new InvalidDataException("ORA layer visibility is invalid.") };
    }

    private static string ReadComposite(XElement element)
    {
        var operation = (string?)element.Attribute("composite-op") ?? "svg:src-over";
        if (operation.Length > 64 || operation.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not (':' or '-' or '_')))
            throw new InvalidDataException("ORA composite operation is invalid.");
        return operation;
    }
    private static void RequireAttributes(XElement element, params string[] allowed)
    {
        var allow = new HashSet<string>(allowed, StringComparer.Ordinal);
        if (element.Attributes().Any(attribute => attribute.Name.Namespace != XNamespace.None || !allow.Contains(attribute.Name.LocalName)))
            throw new InvalidDataException("ORA element contains an unsupported attribute.");
    }
    private static string ReadName(XElement element) => ((string?)element.Attribute("name") ?? "Unnamed layer").Trim() is { Length: > 0 and <= 256 } name
        ? name : throw new InvalidDataException("ORA layer name is invalid.");
    private static IReadOnlyList<string> GetWarnings(XElement element)
    {
        var warnings = new List<string>();
        if (ReadComposite(element) != "svg:src-over") warnings.Add("unsupported_blend_mode");
        if (element.Attribute("mask") is not null || element.Attribute("composite-op")?.Value.Contains("mask", StringComparison.OrdinalIgnoreCase) == true)
            warnings.Add("unsupported_mask");
        return warnings;
    }
}
