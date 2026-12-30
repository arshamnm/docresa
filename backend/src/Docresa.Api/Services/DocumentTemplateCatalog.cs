using System.Text.Json;

namespace Docresa.Api.Services;

public sealed record DocumentTemplate(string Id, string Title, JsonElement Design);
public sealed record DocumentTemplatePage(DocumentTemplate[] Items, int? NextOffset);

public static class DocumentTemplateCatalog
{
    private static readonly DocumentTemplate[] Templates = Load();

    private static DocumentTemplate[] Load()
    {
        using var stream = typeof(DocumentTemplateCatalog).Assembly.GetManifestResourceStream("Docresa.DocumentTemplates.json")
            ?? throw new InvalidOperationException("Document template catalog is missing.");
        return JsonSerializer.Deserialize<DocumentTemplate[]>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("Document template catalog is invalid.");
    }

    public static DocumentTemplate? Find(string id) => Templates.FirstOrDefault(item => item.Id == id);

    public static DocumentTemplatePage Search(string? search, int offset, int limit)
    {
        static string Normalize(string value) => value.Trim().Replace('ي', 'ی').Replace('ك', 'ک');
        var query = Normalize(search ?? "");
        var matches = Templates.Where(item => Normalize(item.Title).Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        var items = matches.Skip(offset).Take(limit).ToArray();
        return new(items, offset + items.Length < matches.Length ? offset + items.Length : null);
    }
}
