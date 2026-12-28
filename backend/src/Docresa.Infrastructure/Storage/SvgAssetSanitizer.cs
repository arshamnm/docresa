using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Docresa.Infrastructure.Storage;

public sealed record SanitizedSvg(byte[] Bytes, int Width, int Height);

public sealed class SvgTextRequiresOutlineException : Exception
{
    public SvgTextRequiresOutlineException() : base("SVG live text is unsupported unless converted by the native design importer.") { }
}

/// <summary>Rebuilds a deliberately small SVG shape language and rejects everything outside it.</summary>
public sealed partial class SvgAssetSanitizer
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private static readonly HashSet<string> ShapeAttributes = new(StringComparer.Ordinal)
    {
        "id", "x", "y", "x1", "y1", "x2", "y2", "cx", "cy", "r", "rx", "ry", "width", "height",
        "points", "d", "fill", "fill-rule", "stroke", "stroke-width", "stroke-linecap", "stroke-linejoin",
        "stroke-miterlimit", "opacity", "fill-opacity", "stroke-opacity", "transform"
    };
    private static readonly HashSet<string> PresentationAttributes = new(StringComparer.Ordinal)
    {
        "fill", "fill-rule", "stroke", "stroke-width", "stroke-linecap", "stroke-linejoin", "stroke-miterlimit",
        "opacity", "fill-opacity", "stroke-opacity"
    };

    public SanitizedSvg Sanitize(ReadOnlySpan<byte> source, int maximumElements, int maximumDepth)
    {
        if (source.IsEmpty) throw new InvalidDataException("SVG is empty.");
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = Math.Min(4_000_000L, Math.Max(1024, source.Length * 2L)),
            MaxCharactersFromEntities = 0,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true
        };
        using var input = new MemoryStream(source.ToArray(), writable: false);
        using var reader = XmlReader.Create(input, settings);
        var document = XDocument.Load(reader, LoadOptions.None);
        var root = document.Root;
        if (root is null || root.Name != Svg + "svg") throw new InvalidDataException("SVG root element is invalid.");
        root = NormalizeStyle(root);
        var rootAttributes = new HashSet<string>(PresentationAttributes, StringComparer.Ordinal)
        {
            "viewBox", "width", "height", "preserveAspectRatio", "version", "id"
        };
        RejectUnknownAttributes(root, rootAttributes);
        var viewBox = root.Attribute("viewBox")?.Value;
        var bounds = viewBox is not null ? ParseNumbers(viewBox, exactly: 4) :
            [0, 0, ParseDimension(root.Attribute("width")?.Value), ParseDimension(root.Attribute("height")?.Value)];
        var width = bounds[2];
        var height = bounds[3];
        if (bounds[0] < -1_000_000 || bounds[1] < -1_000_000 || width is <= 0 or > 100_000 || height is <= 0 or > 100_000)
            throw new InvalidDataException("SVG dimensions are outside supported limits.");

        var cleanRoot = new XElement(Svg + "svg", new XAttribute("viewBox", JoinNumbers(bounds)));
        var presentation = new XElement(Svg + "g", root.Attributes().Where(attribute => PresentationAttributes.Contains(attribute.Name.LocalName)));
        cleanRoot.Add(CopyAttributes(presentation));
        var count = 0;
        foreach (var node in root.Nodes())
        {
            if (node is XText text && !string.IsNullOrWhiteSpace(text.Value)) throw new InvalidDataException("SVG text content is not supported.");
            if (node is XElement element) cleanRoot.Add(SanitizeElement(element, 1, maximumDepth, maximumElements, ref count));
            else if (node is not XText) throw new InvalidDataException("SVG node is not supported.");
        }
        if (count == 0) throw new InvalidDataException("SVG has no supported shapes.");
        var clean = new XDocument(cleanRoot);
        using var output = new MemoryStream();
        using (var writer = XmlWriter.Create(output, new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            OmitXmlDeclaration = true,
            Indent = false,
            NewLineHandling = NewLineHandling.None
        })) clean.Save(writer);
        return new SanitizedSvg(output.ToArray(), checked((int)Math.Ceiling(width)), checked((int)Math.Ceiling(height)));
    }

    private static XElement SanitizeElement(XElement source, int depth, int maximumDepth, int maximumElements, ref int count)
    {
        if (depth > maximumDepth || ++count > maximumElements) throw new InvalidDataException("SVG shape limits were exceeded.");
        if (source.Name.Namespace != Svg) throw new InvalidDataException("SVG namespaces are not supported.");
        var name = source.Name.LocalName;
        if (name is "text" or "tspan") throw new SvgTextRequiresOutlineException();
        source = NormalizeStyle(source);
        if (name == "g")
        {
            var groupAttributes = new HashSet<string>(PresentationAttributes, StringComparer.Ordinal) { "id", "transform" };
            RejectUnknownAttributes(source, groupAttributes);
            var group = new XElement(Svg + "g", CopyAttributes(source));
            foreach (var node in source.Nodes())
            {
                if (node is XElement child) group.Add(SanitizeElement(child, depth + 1, maximumDepth, maximumElements, ref count));
                else if (node is XText text && !string.IsNullOrWhiteSpace(text.Value)) throw new InvalidDataException("SVG text content is not supported.");
                else if (node is not XText) throw new InvalidDataException("SVG node is not supported.");
            }
            return group;
        }
        if (name is not ("path" or "rect" or "circle" or "ellipse" or "line" or "polyline" or "polygon"))
            throw new InvalidDataException("SVG element is not in the supported shape subset.");
        RejectUnknownAttributes(source, ShapeAttributes);
        if (source.HasElements || source.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)))
            throw new InvalidDataException("SVG shapes cannot contain child content.");
        var attributes = CopyAttributes(source).ToList();
        ValidateShape(name, attributes);
        return new XElement(Svg + name, attributes);
    }

    private static XElement NormalizeStyle(XElement source)
    {
        var style = source.Attribute("style");
        if (style is null) return source;
        var normalized = new XElement(source);
        normalized.Attribute("style")!.Remove();
        foreach (var declaration in style.Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = declaration.Split(':', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || !PresentationAttributes.Contains(parts[0]) || parts[1].Length == 0)
                throw new InvalidDataException("SVG style property is unsupported.");
            normalized.SetAttributeValue(parts[0], parts[1]);
        }
        return normalized;
    }

    private static double ParseDimension(string? value)
    {
        if (value is null) throw new InvalidDataException("SVG viewBox or dimensions are required.");
        value = value.Trim();
        if (value.EndsWith("px", StringComparison.OrdinalIgnoreCase)) value = value[..^2];
        return ParseNumbers(value, exactly: 1)[0];
    }

    private static IEnumerable<XAttribute> CopyAttributes(XElement source)
    {
        foreach (var attribute in source.Attributes())
        {
            if (attribute.IsNamespaceDeclaration) continue;
            if (attribute.Name.Namespace != XNamespace.None) throw new InvalidDataException("SVG attributes must not use namespaces.");
            var value = attribute.Value.Trim();
            if (attribute.Name.LocalName == "id")
            {
                if (value.Length is < 1 or > 128 || !IdRegex().IsMatch(value)) throw new InvalidDataException("SVG identifier is invalid.");
            }
            else if (attribute.Name.LocalName == "transform") ValidateTransform(value);
            else if (attribute.Name.LocalName is "opacity" or "fill-opacity" or "stroke-opacity")
            {
                var opacity = ParseNumbers(value, exactly: 1)[0];
                if (opacity is < 0 or > 1) throw new InvalidDataException("SVG opacity is outside its supported range.");
                value = opacity.ToString("0.######", CultureInfo.InvariantCulture);
            }
            else if (attribute.Name.LocalName is "fill" or "stroke")
            {
                if (!IsColor(value)) throw new InvalidDataException("SVG color is unsupported.");
                value = value.ToLowerInvariant();
            }
            else if (attribute.Name.LocalName is "stroke-linecap" && value is not ("butt" or "round" or "square"))
                throw new InvalidDataException("SVG line cap is unsupported.");
            else if (attribute.Name.LocalName is "stroke-linejoin" && value is not ("miter" or "round" or "bevel"))
                throw new InvalidDataException("SVG line join is unsupported.");
            else if (attribute.Name.LocalName == "fill-rule" && value is not ("nonzero" or "evenodd"))
                throw new InvalidDataException("SVG fill rule is unsupported.");
            else if (attribute.Name.LocalName == "d")
            {
                if (value.Length is < 1 or > 1_000_000 || !PathDataRegex().IsMatch(value)) throw new InvalidDataException("SVG path data contains unsupported commands.");
                if (PathNumberRegex().Matches(value).Cast<Match>().Any(match => !double.TryParse(match.Value, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number) || Math.Abs(number) > 1_000_000))
                    throw new InvalidDataException("SVG path coordinate is outside supported limits.");
            }
            else if (attribute.Name.LocalName == "points")
            {
                var points = ParseNumbers(value, minimum: 4);
                if (points.Length % 2 != 0 || points.Length > 20_000 || points.Any(number => Math.Abs(number) > 1_000_000))
                    throw new InvalidDataException("SVG point list is invalid.");
                value = JoinNumbers(points);
            }
            else if (NumericAttributes.Contains(attribute.Name.LocalName))
            {
                if (value.EndsWith("px", StringComparison.OrdinalIgnoreCase)) value = value[..^2];
                var number = ParseNumbers(value, exactly: 1)[0];
                if (Math.Abs(number) > 1_000_000) throw new InvalidDataException("SVG coordinate is outside supported limits.");
                value = number.ToString("0.######", CultureInfo.InvariantCulture);
            }
            yield return new XAttribute(attribute.Name.LocalName, value);
        }
    }

    private static readonly HashSet<string> NumericAttributes = new(StringComparer.Ordinal)
    {
        "x", "y", "x1", "y1", "x2", "y2", "cx", "cy", "r", "rx", "ry", "width", "height", "stroke-width", "stroke-miterlimit"
    };

    private static void ValidateShape(string name, IReadOnlyCollection<XAttribute> attributes)
    {
        bool Has(string key) => attributes.Any(attribute => attribute.Name.LocalName == key);
        if (name == "path" && !Has("d")) throw new InvalidDataException("SVG path data is required.");
        if (name is "polyline" or "polygon")
        {
            if (!Has("points")) throw new InvalidDataException("SVG points are required.");
        }
        if (name == "rect" && (!Has("width") || !Has("height"))) throw new InvalidDataException("SVG rectangle dimensions are required.");
        if (name == "circle" && (!Has("r") || !Has("cx") || !Has("cy"))) throw new InvalidDataException("SVG circle dimensions are required.");
        if (name == "ellipse" && (!Has("rx") || !Has("ry") || !Has("cx") || !Has("cy"))) throw new InvalidDataException("SVG ellipse dimensions are required.");
        if (name == "line" && (!Has("x1") || !Has("x2") || !Has("y1") || !Has("y2"))) throw new InvalidDataException("SVG line coordinates are required.");
        foreach (var key in new[] { "width", "height", "r", "rx", "ry", "stroke-width", "stroke-miterlimit" })
            if (attributes.FirstOrDefault(attribute => attribute.Name.LocalName == key) is { } value && double.Parse(value.Value, CultureInfo.InvariantCulture) < 0)
                throw new InvalidDataException("SVG dimensions and stroke widths must be nonnegative.");
    }

    private static void RejectUnknownAttributes(XElement source, IReadOnlySet<string> allowed)
    {
        foreach (var attribute in source.Attributes())
            if (!attribute.IsNamespaceDeclaration && (attribute.Name.Namespace != XNamespace.None || !allowed.Contains(attribute.Name.LocalName)))
                throw new InvalidDataException("SVG attribute is not in the supported subset.");
    }

    private static bool IsColor(string value) => value == "none" || Regex.IsMatch(value, "^#[0-9a-fA-F]{3}(?:[0-9a-fA-F]{3})?$", RegexOptions.CultureInvariant)
        || value is "black" or "white" or "red" or "green" or "blue" or "gray" or "grey" or "yellow" or "orange" or "purple";

    private static void ValidateTransform(string value)
    {
        if (value.Length > 4096) throw new InvalidDataException("SVG transform is too long.");
        var matches = TransformRegex().Matches(value);
        if (matches.Count == 0 || string.Concat(matches.Select(match => match.Value)).Replace(" ", string.Empty, StringComparison.Ordinal).Replace(",", string.Empty, StringComparison.Ordinal).Length != value.Replace(" ", string.Empty, StringComparison.Ordinal).Replace(",", string.Empty, StringComparison.Ordinal).Length)
            throw new InvalidDataException("SVG transform is unsupported.");
        foreach (Match match in matches)
        {
            var numbers = ParseNumbers(match.Groups[2].Value, minimum: 1);
            var required = match.Groups[1].Value switch { "matrix" => 6, "translate" => 1, "scale" => 1, "rotate" => 1, _ => -1 };
            if (required < 0 || numbers.Length != required && !(numbers.Length == 2 && match.Groups[1].Value is "translate" or "scale")
                || numbers.Any(number => Math.Abs(number) > 1_000_000)) throw new InvalidDataException("SVG transform is invalid.");
        }
    }

    private static double[] ParseNumbers(string value, int? exactly = null, int? minimum = null)
    {
        var matches = NumberRegex().Matches(value);
        var residue = NumberRegex().Replace(value, string.Empty).Replace(",", string.Empty, StringComparison.Ordinal).Trim();
        if (residue.Length != 0 || exactly is not null && matches.Count != exactly || minimum is not null && matches.Count < minimum)
            throw new InvalidDataException("SVG numeric list is invalid.");
        var numbers = matches.Select(match => double.Parse(match.Value, CultureInfo.InvariantCulture)).ToArray();
        if (numbers.Any(number => !double.IsFinite(number))) throw new InvalidDataException("SVG numbers must be finite.");
        return numbers;
    }

    private static string JoinNumbers(IEnumerable<double> values) => string.Join(" ", values.Select(value => value.ToString("0.######", CultureInfo.InvariantCulture)));

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_.-]{0,127}$", RegexOptions.CultureInvariant)] private static partial Regex IdRegex();
    [GeneratedRegex("^(?:[MmLlHhVvCcSsQqTtAaZz]|[-+]?(?:\\d*\\.)?\\d+(?:[eE][-+]?\\d+)?|[,\\s]+)+$", RegexOptions.CultureInvariant)] private static partial Regex PathDataRegex();
    [GeneratedRegex("[-+]?(?:\\d*\\.)?\\d+(?:[eE][-+]?\\d+)?", RegexOptions.CultureInvariant)] private static partial Regex PathNumberRegex();
    [GeneratedRegex("(matrix|translate|scale|rotate)\\s*\\(([^)]*)\\)", RegexOptions.CultureInvariant)] private static partial Regex TransformRegex();
    [GeneratedRegex("[-+]?(?:\\d*\\.)?\\d+(?:[eE][-+]?\\d+)?", RegexOptions.CultureInvariant)] private static partial Regex NumberRegex();
}
