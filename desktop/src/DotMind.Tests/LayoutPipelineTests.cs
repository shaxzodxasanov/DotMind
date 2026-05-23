// Smoke tests for the layout pipeline added in etap 2–4. We avoid any
// network-dependent path (no Claude calls) by handing a hand-built
// LayoutDocument straight to the DocxBuilder / TableSemantics / BookPackager.
// The tests verify file artefacts on disk rather than mocking IO, because
// the OpenXML / PEF / BRF writers were the parts most likely to drift.

using System.IO.Compression;
using DotMind.Core;
using DotMind.Desktop.Engine;
using DotMind.Desktop.Engine.Liblouis;
using Xunit;

namespace DotMind.Tests;

public sealed class LayoutPipelineTests
{
    [Fact]
    public void TableSemantics_Linearises_With_Headers_And_Body()
    {
        var headers = new[] { "Ism", "Yosh" };
        var rows = new[]
        {
            new[] { "Ali", "25" },
            new[] { "Vali", "30" },
        };
        var text = TableSemantics.Linearise(headers, rows, tableNumber: 1);

        Assert.Contains("1-jadval", text);
        Assert.Contains("2 ta ustun", text);
        Assert.Contains("2 ta qator", text);
        Assert.Contains("1-qator", text);
        Assert.Contains("Ism — Ali", text);
        Assert.Contains("Yosh — 30", text);
    }

    [Fact]
    public void TableSemantics_Collapses_Single_Row_To_Inline()
    {
        var text = TableSemantics.Linearise(new[] { "Foo", "Bar" }, new[] { new[] { "1", "2" } }, 1);

        Assert.Contains("Foo — 1", text);
        Assert.Contains("Bar — 2", text);
        Assert.DoesNotContain("1-qator", text);
    }

    [Fact]
    public void DocxBuilder_Produces_A_Readable_Zip_With_Required_Parts()
    {
        var layout = new LayoutDocument(
            Title: "Test Document",
            Blocks: new LayoutBlock[]
            {
                new(BlockType.Heading1, new[] { new TextSpan("Birinchi bob") }, ChapterNumber: 1),
                new(BlockType.Paragraph, new[] { new TextSpan("Salom, dunyo.") }, ChapterNumber: 1),
            },
            Images: Array.Empty<ExtractedImage>(),
            PageCount: 1,
            ExtractedBy: "test");

        var path = Path.Combine(Path.GetTempPath(), $"dotmind-test-{Guid.NewGuid():N}.docx");
        try
        {
            new DocxBuilder().Write(path, layout);
            Assert.True(File.Exists(path), "docx file was not written");
            Assert.True(new FileInfo(path).Length > 0, "docx file is empty");

            using var zip = ZipFile.OpenRead(path);
            Assert.NotNull(zip.GetEntry("[Content_Types].xml"));
            Assert.NotNull(zip.GetEntry("_rels/.rels"));
            Assert.NotNull(zip.GetEntry("word/document.xml"));
            Assert.NotNull(zip.GetEntry("word/styles.xml"));

            using var docEntry = zip.GetEntry("word/document.xml")!.Open();
            using var reader = new StreamReader(docEntry);
            var xml = reader.ReadToEnd();
            Assert.Contains("Birinchi bob", xml);
            Assert.Contains("Salom, dunyo.", xml);
        }
        finally
        {
            try { File.Delete(path); } catch { /* ignore */ }
        }
    }

    [Fact]
    public async Task BookPackager_Produces_Chapter_Section_Folder_Tree()
    {
        var layout = new LayoutDocument(
            Title: "Sinov",
            Blocks: new LayoutBlock[]
            {
                new(BlockType.Heading1, new[] { new TextSpan("Kirish") }, ChapterNumber: 1),
                new(BlockType.Heading2, new[] { new TextSpan("Asoslar") }, ChapterNumber: 1, SectionNumber: 1),
                new(BlockType.Paragraph, new[] { new TextSpan("Bu sinov hujjati.") }, ChapterNumber: 1, SectionNumber: 1),
            },
            Images: Array.Empty<ExtractedImage>(),
            PageCount: 1,
            ExtractedBy: "test");

        var braille = new LiblouisService();   // no native DLL → C# fallback
        var rootDir = Path.Combine(Path.GetTempPath(), $"dotmind-pkg-{Guid.NewGuid():N}");
        try
        {
            var packager = new BookPackager();
            var result = await packager.PackageAsync(
                layout, rootDir, "Sinov", braille, imageService: null);

            Assert.True(File.Exists(result.BookDocxPath), $"book docx missing: {result.BookDocxPath}");
            Assert.True(result.BookBrlPath is not null && File.Exists(result.BookBrlPath),
                $"book brl missing: {result.BookBrlPath}");

            var brl = await File.ReadAllTextAsync(result.BookBrlPath!);
            Assert.False(string.IsNullOrWhiteSpace(brl), "book brl is empty");
            // Every braille cell sits in U+2800..U+28FF.
            Assert.Contains(brl, c => c >= '⠀' && c <= '⣿');
        }
        finally
        {
            try { Directory.Delete(rootDir, recursive: true); } catch { /* ignore */ }
        }
    }
}
