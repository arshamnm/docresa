using Docresa.Api.Services;
using Docresa.Infrastructure.Documents;
using Xunit;

namespace Docresa.IntegrationTests;

public sealed class DocumentTemplateTests
{
    [Fact]
    public void Catalog_is_searchable_paged_and_every_design_is_valid()
    {
        var validator = new DocumentV1Validator(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "document-schema", "v1", "document.schema.json")));
        var fonts = new HashSet<string>(["vazirmatn", "noto-sans"], StringComparer.Ordinal);
        var first = DocumentTemplateCatalog.Search(null, 0, 8);
        Assert.Equal(8, first.Items.Length);
        Assert.Equal(8, first.NextOffset);
        var all = DocumentTemplateCatalog.Search(null, 0, 50);
        Assert.True(all.Items.Length >= 24);
        Assert.Null(all.NextOffset);
        Assert.Equal(all.Items.Length, all.Items.Select(item => item.Id).Distinct().Count());
        Assert.Single(DocumentTemplateCatalog.Search("گواهی حضور", 0, 12).Items);
        Assert.Empty(DocumentTemplateCatalog.Search("ناموجود", 0, 12).Items);
        foreach (var title in new[] { "گواهی حضور", "گواهی پایان دوره", "تشویق نامه", "کارت دعوت", "بلیط رویداد", "بلیط کنسرت" })
        {
            var template = Assert.Single(all.Items, item => item.Title == title);
            var elements = template.Design.GetProperty("elements").EnumerateArray().ToArray();
            Assert.Contains(elements, element => element.GetProperty("kind").GetString() == "ellipse");
            Assert.Contains(elements, element => element.GetProperty("kind").GetString() == "text");
        }
        foreach (var template in all.Items)
        {
            var result = validator.Validate(template.Design.GetRawText(), fonts, new HashSet<Guid>());
            Assert.True(result.IsValid, $"{template.Id}: {result.Code} {string.Join(", ", result.Errors)}");
        }
    }
}
