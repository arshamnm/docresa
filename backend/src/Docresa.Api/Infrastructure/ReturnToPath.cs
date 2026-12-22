namespace Docresa.Api.Infrastructure;

public static class ReturnToPath
{
    public const string Default = "/workspace";

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 2048)
            return Default;

        var candidate = value.Trim();
        if (!candidate.StartsWith("/", StringComparison.Ordinal)
            || candidate.StartsWith("//", StringComparison.Ordinal)
            || candidate.Contains('\\')
            || candidate.Contains('?')
            || candidate.Contains('#')
            || candidate.Any(char.IsControl))
            return Default;

        var decoded = candidate;
        for (var i = 0; i < 3; i++)
        {
            try
            {
                var next = Uri.UnescapeDataString(decoded);
                if (next == decoded) break;
                decoded = next;
            }
            catch (UriFormatException)
            {
                return Default;
            }
        }

        if (!decoded.StartsWith("/", StringComparison.Ordinal)
            || decoded.StartsWith("//", StringComparison.Ordinal)
            || decoded.Contains('\\')
            || decoded.Contains(':')
            || decoded.Contains('?')
            || decoded.Contains('#')
            || decoded.Any(char.IsControl)
            || decoded.Split('/').Any(segment => segment is "." or ".."))
            return Default;

        var allowed = decoded.Equals(Default, StringComparison.Ordinal)
            || decoded.StartsWith(Default + "/", StringComparison.Ordinal)
            || decoded.Equals("/documents", StringComparison.Ordinal)
            || decoded.StartsWith("/documents/", StringComparison.Ordinal)
            || decoded.Equals("/editor", StringComparison.Ordinal)
            || decoded.StartsWith("/editor/", StringComparison.Ordinal)
            || decoded.Equals("/datasets", StringComparison.Ordinal)
            || decoded.StartsWith("/datasets/", StringComparison.Ordinal);
        return allowed ? decoded : Default;
    }
}
