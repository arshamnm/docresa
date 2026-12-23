using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Docresa.Infrastructure.Documents;
using Docresa.Infrastructure.Storage;
using Xunit;

namespace Docresa.UnitTests.Storage;

public sealed class OraArchiveReaderTests
{
    private readonly OraArchiveReader _reader = new();

    [Fact]
    public void Reads_nested_stack_metadata_and_preserves_source_paint_order()
    {
        var source = BuildOra("""
            <image version="0.0.1" w="8" h="6" name="fixture">
              <stack>
                <layer name="top" src="data/top.png" x="-1" y="2" opacity="0.5" visibility="visible" composite-op="svg:src-over"/>
                <stack name="group" opacity="0.75" visibility="hidden">
                  <layer name="bottom" src="data/bottom.png" x="3" y="4"/>
                </stack>
              </stack>
            </image>
            """);

        var result = _reader.Read(source);

        Assert.Equal(8, result.Width);
        Assert.Equal(6, result.Height);
        Assert.Equal(new[] { "top", "group" }, result.Layers.Select(layer => layer.Name));
        Assert.Equal(-1, result.Layers[0].X);
        Assert.Equal(0.5, result.Layers[0].Opacity);
        Assert.False(result.Layers[1].Visible);
        Assert.Equal("bottom", result.Layers[1].Children.Single().Name);
        Assert.Equal(3, result.Layers[1].Children.Single().X);
        Assert.NotNull(result.Layers[0].PngBytes);
    }

    [Fact]
    public void Reports_unsupported_composite_operation_and_retains_merged_fallback()
    {
        var source = BuildOra("<image w=\"2\" h=\"2\"><stack><layer name=\"blend\" src=\"data/a.png\" composite-op=\"svg:multiply\"/></stack></image>", includeMerged: true);

        var result = _reader.Read(source);

        Assert.Contains("unsupported_blend_mode", result.Layers.Single().Warnings);
        Assert.NotNull(result.MergedImagePng);
    }

    [Theory]
    [InlineData("<!DOCTYPE image [<!ENTITY x SYSTEM 'file:///etc/passwd'>]><image w=\"2\" h=\"2\"><stack><layer name=\"&x;\" src=\"data/a.png\"/></stack></image>")]
    [InlineData("<image w=\"2\" h=\"2\"><stack><layer name=\"escape\" src=\"../outside.png\"/></stack></image>")]
    [InlineData("<image w=\"20001\" h=\"2\"><stack/></image>")]
    public void Rejects_xml_entities_paths_and_oversized_dimensions(string xml)
    {
        Assert.ThrowsAny<Exception>(() => _reader.Read(BuildOra(xml)));
    }

    [Fact]
    public void Enforces_archive_and_layer_limits()
    {
        var source = BuildOra("<image w=\"2\" h=\"2\"><stack><layer name=\"one\" src=\"data/a.png\"/><layer name=\"two\" src=\"data/b.png\"/></stack></image>");
        Assert.Throws<InvalidDataException>(() => _reader.Read(source, maximumLayers: 1));
        Assert.Throws<InvalidDataException>(() => _reader.Read(source, maximumArchiveBytes: source.Length - 1));
        Assert.Throws<InvalidDataException>(() => _reader.Read(source, maximumDecodedBytes: 1));
    }

    [Fact]
    public void Builds_editable_layer_draft_with_order_and_acknowledgeable_fallback_report()
    {
        var source = BuildOra("""
            <image version="0.0.1" w="8" h="6" name="fixture">
              <stack>
                <layer name="top" src="data/top.png" x="-1" y="2" composite-op="svg:multiply"/>
                <stack name="group" opacity="0.75" visibility="hidden">
                  <layer name="bottom" src="data/bottom.png" x="3" y="4"/>
                </stack>
              </stack>
            </image>
            """);
        var parsed = _reader.Read(source);
        var registered = new List<Guid>();

        var result = OraDocumentDraftBuilder.Build(parsed, _ =>
        {
            var id = Guid.NewGuid(); registered.Add(id); return id;
        });

        using var draft = JsonDocument.Parse(result.DraftJson);
        var elements = draft.RootElement.GetProperty("elements");
        Assert.Equal("top", elements[0].GetProperty("name").GetString());
        Assert.Equal(-1, elements[0].GetProperty("transform")[4].GetInt32());
        Assert.Equal("group", elements[1].GetProperty("kind").GetString());
        Assert.False(elements[1].GetProperty("visible").GetBoolean());
        Assert.Equal("bottom", elements[1].GetProperty("children")[0].GetProperty("name").GetString());
        Assert.Equal(2, registered.Count);
        using var report = JsonDocument.Parse(result.ReportJson);
        Assert.Equal("unsupported_blend_mode", report.RootElement.GetProperty("entries")[0].GetProperty("code").GetString());
    }

    [Fact]
    public void Maps_psd_manifest_groups_text_and_normalized_raster_assets()
    {
        using var manifest = JsonDocument.Parse("""
            {"width":120,"height":90,"layers":[{"kind":"group","name":"Group","visible":true,"opacity":1,"left":0,"top":0,"children":[{"kind":"raster","name":"Photo","visible":true,"opacity":0.8,"left":3,"top":4,"width":24,"height":18,"blendMode":"multiply","fileName":"layer-00001.png"},{"kind":"text","name":"Title","visible":true,"opacity":1,"left":5,"top":6,"element":{"kind":"text","id":"00000000-0000-0000-0000-000000000123","width":40,"height":20,"transform":[1,0,0,1,5,6],"segments":[{"kind":"literal","text":"Hello"}],"fontId":"noto-sans","fontSize":16,"fontWeight":400,"color":"#000000","alignment":"start","direction":"ltr","lineHeight":1.2,"wrap":"none","overflow":"clip"}}]}],"report":[{"code":"font_substitution","severity":"warning"}]}
            """);
        var assetId = Guid.NewGuid();

        var result = PsdDocumentDraftBuilder.Build(manifest.RootElement, fileName => fileName == "layer-00001.png" ? assetId : Guid.Empty);

        using var draft = JsonDocument.Parse(result.DraftJson);
        var group = draft.RootElement.GetProperty("elements")[0];
        Assert.Equal("group", group.GetProperty("kind").GetString());
        Assert.Equal(assetId, group.GetProperty("children")[0].GetProperty("assetId").GetGuid());
        Assert.Equal("text", group.GetProperty("children")[1].GetProperty("kind").GetString());
        using var report = JsonDocument.Parse(result.ReportJson);
        Assert.Contains(report.RootElement.GetProperty("entries").EnumerateArray(), entry => entry.GetProperty("code").GetString() == "unsupported_blend_mode");
        Assert.Contains(report.RootElement.GetProperty("entries").EnumerateArray(), entry => entry.GetProperty("code").GetString() == "font_substitution");
    }

    private static byte[] BuildOra(string xml, bool includeMerged = false)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(archive, "mimetype", Encoding.ASCII.GetBytes("image/openraster"));
            Add(archive, "stack.xml", Encoding.UTF8.GetBytes(xml));
            Add(archive, "data/a.png", MinimalPng(2, 2));
            Add(archive, "data/b.png", MinimalPng(2, 2));
            Add(archive, "data/top.png", MinimalPng(2, 2));
            Add(archive, "data/bottom.png", MinimalPng(2, 2));
            if (includeMerged) Add(archive, "mergedimage.png", MinimalPng(2, 2));
        }
        return output.ToArray();
    }

    private static void Add(ZipArchive archive, string name, byte[] bytes)
    {
        using var stream = archive.CreateEntry(name).Open();
        stream.Write(bytes);
    }

    private static byte[] MinimalPng(int width, int height)
    {
        var bytes = new byte[24];
        new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }.CopyTo(bytes, 0);
        Encoding.ASCII.GetBytes("IHDR").CopyTo(bytes, 12);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(16), (uint)width);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(20), (uint)height);
        return bytes;
    }
}
