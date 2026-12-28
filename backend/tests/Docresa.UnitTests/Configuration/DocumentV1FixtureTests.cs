using Docresa.Infrastructure.Documents;
using Xunit;

namespace Docresa.UnitTests.Configuration;

public sealed class DocumentV1FixtureTests
{
    private static readonly string FixtureRoot = Path.Combine(AppContext.BaseDirectory, "document-schema", "fixtures");
    private static readonly HashSet<string> SupportedFonts = ["docresa-test-font"];
    private static readonly HashSet<Guid> ReadyAssets =
    [
        Guid.Parse("30000000-0000-4000-a000-000000000001"),
        Guid.Parse("30000000-0000-4000-a000-000000000002")
    ];

    [Theory]
    [InlineData("fa-mixed.json")]
    [InlineData("en-group.json")]
    [InlineData("triangle.json")]
    [InlineData("spline.json")]
    public void Accepts_bilingual_valid_fixture(string name)
    {
        var validator = CreateValidator();
        var result = validator.Validate(File.ReadAllText(Path.Combine(FixtureRoot, "valid", name)), SupportedFonts, ReadyAssets);
        Assert.True(result.IsValid, string.Join(", ", result.Errors));
    }

    [Theory]
    [InlineData("unknown-property.json")]
    [InlineData("unsupported-version.json")]
    [InlineData("singular-matrix.json")]
    [InlineData("dangling-variable-fa.json")]
    [InlineData("duplicate-element-id-fa.json")]
    [InlineData("unready-asset.json")]
    public void Rejects_invalid_shared_fixture(string name)
    {
        var validator = CreateValidator();
        var result = validator.Validate(File.ReadAllText(Path.Combine(FixtureRoot, "invalid", name)), SupportedFonts, ReadyAssets);
        Assert.False(result.IsValid);
    }

    [Fact]
    public void Reports_unsupported_schema_version_explicitly()
    {
        var result = CreateValidator().Validate(
            File.ReadAllText(Path.Combine(FixtureRoot, "invalid", "unsupported-version.json")),
            SupportedFonts, ReadyAssets);
        Assert.Equal("unsupported_schema_version", result.Code);
    }

    private static DocumentV1Validator CreateValidator()
    {
        var schemaPath = Path.Combine(AppContext.BaseDirectory, "document-schema", "v1", "document.schema.json");
        return new DocumentV1Validator(File.ReadAllText(schemaPath));
    }
}
