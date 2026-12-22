using System.Text.Json;

namespace Docresa.Infrastructure.Documents;

public sealed record DesignImportReportAssessment(string? BlockingCode, IReadOnlyList<string> WarningIds)
{
    public bool CanCommit => BlockingCode is null;
}

/// <summary>Validates import reports and requires explicit acknowledgement for each lossy result.</summary>
public static class DesignImportReportPolicy
{
    public static DesignImportReportAssessment Assess(string reportJson, IReadOnlyCollection<string>? acknowledgedWarningIds,
        bool acknowledgeFlattened)
    {
        if (reportJson.Length > 1_000_000) return new("invalid_import_report", []);
        try
        {
            using var document = JsonDocument.Parse(reportJson, new JsonDocumentOptions { MaxDepth = 16 });
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("entries", out var entries) ||
                entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() > 1000)
                return new("invalid_import_report", []);
            var warnings = new HashSet<string>(StringComparer.Ordinal);
            var blocking = false;
            var flattened = false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in entries.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object || !TryBoundedString(entry, "id", 128, out var id) ||
                    !TryBoundedString(entry, "code", 128, out _) || !TryBoundedString(entry, "severity", 16, out var severity) ||
                    !TryBoundedString(entry, "result", 32, out var result) || !TryBoundedString(entry, "message", 1000, out _) || !seen.Add(id))
                    return new("invalid_import_report", []);
                if (entry.TryGetProperty("sourcePath", out var sourcePath) && sourcePath.ValueKind != JsonValueKind.Null &&
                    (sourcePath.ValueKind != JsonValueKind.String || sourcePath.GetString()!.Length > 512)) return new("invalid_import_report", []);
                if (!entry.TryGetProperty("affectedElementIds", out var ids) || ids.ValueKind != JsonValueKind.Array || ids.GetArrayLength() > 5000 ||
                    ids.EnumerateArray().Any(value => value.ValueKind != JsonValueKind.String || value.GetString()!.Length > 128))
                    return new("invalid_import_report", []);
                switch (severity)
                {
                    case "info": break;
                    case "warning":
                        warnings.Add(id);
                        if (result == "flattened") flattened = true;
                        break;
                    case "blocking": blocking = true; break;
                    default: return new("invalid_import_report", []);
                }
            }
            if (blocking) return new("import_blocked", warnings.Order(StringComparer.Ordinal).ToArray());
            var acknowledgements = acknowledgedWarningIds is null ? new HashSet<string>(StringComparer.Ordinal) :
                new HashSet<string>(acknowledgedWarningIds, StringComparer.Ordinal);
            if (acknowledgements.Count != (acknowledgedWarningIds?.Count ?? 0) || acknowledgements.Any(id => !warnings.Contains(id)))
                return new("invalid_warning_acknowledgement", warnings.Order(StringComparer.Ordinal).ToArray());
            if (flattened && !acknowledgeFlattened)
                return new("flattened_acknowledgement_required", warnings.Order(StringComparer.Ordinal).ToArray());
            if (warnings.Any(id => !acknowledgements.Contains(id)))
                return new("import_acknowledgement_required", warnings.Order(StringComparer.Ordinal).ToArray());
            return new(null, warnings.Order(StringComparer.Ordinal).ToArray());
        }
        catch (JsonException)
        {
            return new("invalid_import_report", []);
        }
    }

    private static bool TryBoundedString(JsonElement entry, string property, int maximumLength, out string value)
    {
        value = string.Empty;
        if (!entry.TryGetProperty(property, out var item) || item.ValueKind != JsonValueKind.String) return false;
        value = item.GetString() ?? string.Empty;
        return value.Length is > 0 && value.Length <= maximumLength;
    }
}
