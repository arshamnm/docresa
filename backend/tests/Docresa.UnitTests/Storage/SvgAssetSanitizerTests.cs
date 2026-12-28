using System.Text;
using Docresa.Infrastructure.Storage;
using Xunit;

namespace Docresa.UnitTests.Storage;

public sealed class SvgAssetSanitizerTests
{
    private readonly SvgAssetSanitizer _sanitizer = new();

    [Fact]
    public void Rebuilds_supported_shape_subset_without_source_attributes()
    {
        const string svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 20 10\" width=\"20\"><g transform=\"translate(2 3)\"><rect x=\"1\" y=\"2\" width=\"8\" height=\"4\" fill=\"#ff0000\"/><path d=\"M0 0 L5 5 Z\" fill=\"none\" stroke=\"black\"/></g></svg>";

        var result = _sanitizer.Sanitize(Encoding.UTF8.GetBytes(svg), maximumElements: 20, maximumDepth: 8);
        var output = Encoding.UTF8.GetString(result.Bytes);

        Assert.Equal(20, result.Width);
        Assert.Equal(10, result.Height);
        Assert.Contains("<rect", output);
        Assert.Contains("<path", output);
        Assert.DoesNotContain("viewBox=\"0 0 20 10\" width=", output);
        Assert.DoesNotContain("xmlns:", output);
    }

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><script>alert(1)</script></svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><text>live text</text></svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><image href=\"https://example.invalid/a.png\" width=\"10\" height=\"10\"/></svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\" onclick=\"alert(1)\"/></svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><path d=\"M0 0 L2 2\"/></wrong-root>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\" fill=\"url(https://example.invalid/x)\"/></svg>")]
    public void Rejects_active_external_text_and_malformed_svg(string svg)
    {
        Assert.ThrowsAny<Exception>(() => _sanitizer.Sanitize(Encoding.UTF8.GetBytes(svg), 100, 8));
    }

    [Fact]
    public void Rejects_dtd_and_entity_expansion()
    {
        const string svg = "<!DOCTYPE svg [<!ENTITY payload SYSTEM 'file:///etc/passwd'>]><svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\">&payload;</svg>";
        Assert.ThrowsAny<Exception>(() => _sanitizer.Sanitize(Encoding.UTF8.GetBytes(svg), 100, 8));
    }

    [Fact]
    public void Gives_live_text_an_explicit_outline_policy()
    {
        const string svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><text x=\"1\" y=\"8\">Hello</text></svg>";
        Assert.Throws<SvgTextRequiresOutlineException>(() => _sanitizer.Sanitize(Encoding.UTF8.GetBytes(svg), 100, 8));
    }

    [Fact]
    public void Accepts_root_presentation_and_safe_inline_styles_with_pixel_dimensions()
    {
        const string svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"24px\" height=\"12px\" fill=\"none\"><g style=\"stroke:#123456;stroke-width:2px\"><path d=\"M0 0 L10 10\" style=\"fill:none;opacity:0.5\"/></g></svg>";
        var result = _sanitizer.Sanitize(Encoding.UTF8.GetBytes(svg), 20, 8);
        var output = Encoding.UTF8.GetString(result.Bytes);
        Assert.Equal(24, result.Width);
        Assert.Equal(12, result.Height);
        Assert.Contains("viewBox=\"0 0 24 12\"", output);
        Assert.Contains("stroke-width=\"2\"", output);
        Assert.Contains("opacity=\"0.5\"", output);
        Assert.DoesNotContain("style=", output);
    }

    [Theory]
    [InlineData("fill:url(https://example.invalid/x)")]
    [InlineData("background:red")]
    [InlineData("fill:red;onclick:alert(1)")]
    public void Rejects_unsafe_inline_styles(string style)
    {
        var svg = $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\" style=\"{style}\"/></svg>";
        Assert.Throws<InvalidDataException>(() => _sanitizer.Sanitize(Encoding.UTF8.GetBytes(svg), 20, 8));
    }

    [Fact]
    public void Applies_depth_and_element_bounds()
    {
        const string svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><g><g><rect width=\"2\" height=\"2\"/></g></g></svg>";
        Assert.Throws<InvalidDataException>(() => _sanitizer.Sanitize(Encoding.UTF8.GetBytes(svg), 20, 1));
        Assert.Throws<InvalidDataException>(() => _sanitizer.Sanitize(Encoding.UTF8.GetBytes(svg), 2, 8));
    }
}
