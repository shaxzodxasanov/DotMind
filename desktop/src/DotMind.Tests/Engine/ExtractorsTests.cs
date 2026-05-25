// Quick-extract pipeline tests.
//
// Exercise TableExtractor / ImageExtractor / CodeExtractor against hand-built
// LayoutDocuments. No AI call is involved — these are pure file-writing
// services. Covers: file counts, naming convention, language → extension
// mapping for code blocks, and the no-op path when the layout has none of
// the target block type.

using System.Runtime.Versioning;
using DotMind.Core;
using DotMind.Desktop.Engine;
using Xunit;

namespace DotMind.Tests.Engine;

[SupportedOSPlatform("windows")]
public sealed class ExtractorsTests
{
    private static LayoutDocument LayoutWith(params LayoutBlock[] blocks) =>
        new(Title: "Test",
            Blocks: blocks,
            Images: Array.Empty<ExtractedImage>(),
            PageCount: 1,
            ExtractedBy: "test-fixture");

    private static string NewTempDir()
    {
        var path = Path.Combine(Path.GetTempPath(), $"dotmind-ex-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public async Task TableExtractor_Meaning_Includes_Chapter_Topic_And_Surrounding_Text()
    {
        // A small fixture: chapter heading → section heading → paragraph →
        // table → caption → paragraph. The meaning file should pick up the
        // section heading as the topic and include the surrounding prose.
        var layout = LayoutWith(
            new LayoutBlock(BlockType.Heading1,
                new[] { new TextSpan("1-bob — Kompyuter tizimlari") },
                ChapterNumber: 1, ChapterTitle: "Kompyuter tizimlari"),
            new LayoutBlock(BlockType.Heading2,
                new[] { new TextSpan("Operatsion tizimlar") },
                ChapterNumber: 1),
            new LayoutBlock(BlockType.Paragraph,
                new[] { new TextSpan("Quyidagi jadvalda OT turlari keltirilgan.") },
                ChapterNumber: 1, Page: 17),
            new LayoutBlock(BlockType.Table,
                Spans: Array.Empty<TextSpan>(),
                TableRows: new[]
                {
                    new[]
                    {
                        new[] { new TextSpan("Tur") } as IReadOnlyList<TextSpan>,
                        new[] { new TextSpan("Misol") } as IReadOnlyList<TextSpan>,
                    } as IReadOnlyList<IReadOnlyList<TextSpan>>,
                },
                ChapterNumber: 1,
                ChapterTitle: "Kompyuter tizimlari",
                TableName: "1.01-jadval",
                TablePurpose: "OT turlari va misollar",
                Page: 17),
            new LayoutBlock(BlockType.Caption,
                new[] { new TextSpan("1.01-jadval. Operatsion tizimlar turlari.") },
                ChapterNumber: 1),
            new LayoutBlock(BlockType.Paragraph,
                new[] { new TextSpan("Jadvaldan ko'rinib turibdiki...") },
                ChapterNumber: 1));

        var dir = NewTempDir();
        try
        {
            var files = await new TableExtractor().ExtractAsync(layout, dir, bookTitle: "Informatika 9-sinf");
            Assert.Single(files);
            var meaning = await File.ReadAllTextAsync(files[0].MeaningTxtPath);
            // Book name leads the file so a meaning.txt dropped anywhere can
            // still be traced back.
            Assert.Contains("Kitob: Informatika 9-sinf", meaning);
            // Chapter + section topic + page came through.
            Assert.Contains("Bob: 1", meaning);
            Assert.Contains("Kompyuter tizimlari", meaning);
            Assert.Contains("Mavzu: Operatsion tizimlar", meaning);
            Assert.Contains("Sahifa: 17", meaning);
            Assert.Contains("Maqsad:", meaning);
            Assert.Contains("OT turlari va misollar", meaning);
            // Atrofdagi matn: pulled the paragraph BEFORE and the caption +
            // paragraph AFTER.
            Assert.Contains("Atrofdagi matn:", meaning);
            Assert.Contains("Quyidagi jadvalda OT turlari", meaning);
            Assert.Contains("1.01-jadval. Operatsion tizimlar turlari.", meaning);
            Assert.Contains("Jadvaldan ko'rinib turibdiki", meaning);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public async Task TableExtractor_Writes_Xlsx_And_Meaning_Per_Table()
    {
        var layout = LayoutWith(
            new LayoutBlock(
                BlockType.Table,
                Spans: Array.Empty<TextSpan>(),
                TableRows: new[]
                {
                    new[]
                    {
                        new[] { new TextSpan("a") } as IReadOnlyList<TextSpan>,
                        new[] { new TextSpan("b") } as IReadOnlyList<TextSpan>,
                    } as IReadOnlyList<IReadOnlyList<TextSpan>>,
                },
                ChapterNumber: 1,
                TableName: "1.01-jadval",
                TablePurpose: "Test purpose"));

        var dir = NewTempDir();
        try
        {
            var files = await new TableExtractor().ExtractAsync(layout, dir);
            Assert.Single(files);
            Assert.True(File.Exists(files[0].XlsxPath));
            Assert.True(File.Exists(files[0].MeaningTxtPath));
            var meaning = await File.ReadAllTextAsync(files[0].MeaningTxtPath);
            Assert.Contains("1.01-jadval", meaning);
            Assert.Contains("Test purpose", meaning);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public async Task CodeExtractor_Maps_Language_To_Extension()
    {
        var layout = LayoutWith(
            new LayoutBlock(
                BlockType.Code,
                Spans: new[] { new TextSpan("<!DOCTYPE html><body>hi</body>") },
                ChapterNumber: 3,
                CodeLang: "html"),
            new LayoutBlock(
                BlockType.Code,
                Spans: new[] { new TextSpan("print('ok')") },
                ChapterNumber: 3,
                CodeLang: "python",
                CodeFile: "demo.py"),
            new LayoutBlock(
                BlockType.Code,
                Spans: new[] { new TextSpan("console.log(1);") },
                ChapterNumber: 3,
                CodeLang: "javascript"));

        var dir = NewTempDir();
        try
        {
            var files = await new CodeExtractor().ExtractAsync(layout, dir);
            Assert.Equal(3, files.Count);
            Assert.Contains(files, f => f.SourcePath.EndsWith(".html"));
            Assert.Contains(files, f => f.SourcePath.EndsWith("demo.py"));
            Assert.Contains(files, f => f.SourcePath.EndsWith(".js"));
            // The HTML body should be written verbatim under the metadata
            // header. Indentation inside the body is preserved.
            var html = files.First(f => f.SourcePath.EndsWith(".html"));
            var htmlContent = await File.ReadAllTextAsync(html.SourcePath);
            Assert.EndsWith("<!DOCTYPE html><body>hi</body>", htmlContent);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public async Task ImageExtractor_Writes_Original_Bytes()
    {
        var pngHeader = new byte[]
        {
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, // PNG signature
            0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52, // IHDR
        };
        var layout = new LayoutDocument(
            Title: "Test",
            Blocks: Array.Empty<LayoutBlock>(),
            Images: new[]
            {
                new ExtractedImage(
                    Ref: "img1",
                    Bytes: pngHeader,
                    MediaType: "image/png",
                    Page: 1,
                    ChapterNumber: 1,
                    SectionNumber: null,
                    FigureNumber: 1,
                    CaptionText: null,
                    OriginalName: "1.01-rasm"),
            },
            PageCount: 1,
            ExtractedBy: "test-fixture");

        var dir = NewTempDir();
        try
        {
            // describer = null — no AI call, but the metadata description
            // file is written regardless so the user knows where the image
            // came from.
            var files = await new ImageExtractor().ExtractAsync(layout, dir, describer: null, bookTitle: "Test Book");
            Assert.Single(files);
            var fileBytes = await File.ReadAllBytesAsync(files[0].OriginalPath);
            Assert.Equal(pngHeader, fileBytes);
            Assert.NotNull(files[0].DescriptionTxtPath);
            var desc = await File.ReadAllTextAsync(files[0].DescriptionTxtPath!);
            Assert.Contains("Kitob: Test Book", desc);
            Assert.Contains("Bob: 1", desc);
            Assert.Contains("Sahifa: 1", desc);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public async Task ImageExtractor_Description_Picks_Up_Nearest_Topic()
    {
        var pngHeader = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        var layout = new LayoutDocument(
            Title: "Informatika 9-sinf",
            Blocks: new[]
            {
                new LayoutBlock(BlockType.Heading1,
                    new[] { new TextSpan("1-bob") },
                    ChapterNumber: 1, ChapterTitle: "Kompyuter tizimlari"),
                new LayoutBlock(BlockType.Heading2,
                    new[] { new TextSpan("Operatsion tizimlar") },
                    ChapterNumber: 1),
                new LayoutBlock(BlockType.Image,
                    Spans: Array.Empty<TextSpan>(),
                    ImageRef: "img1",
                    ChapterNumber: 1,
                    ChapterTitle: "Kompyuter tizimlari",
                    Page: 17),
            },
            Images: new[]
            {
                new ExtractedImage(
                    Ref: "img1",
                    Bytes: pngHeader,
                    MediaType: "image/png",
                    Page: 17,
                    ChapterNumber: 1,
                    SectionNumber: null,
                    FigureNumber: 1,
                    CaptionText: null,
                    OriginalName: "1.01-rasm"),
            },
            PageCount: 1,
            ExtractedBy: "test-fixture");

        var dir = NewTempDir();
        try
        {
            var files = await new ImageExtractor().ExtractAsync(layout, dir, describer: null, bookTitle: "Informatika 9-sinf");
            Assert.Single(files);
            var desc = await File.ReadAllTextAsync(files[0].DescriptionTxtPath!);
            Assert.Contains("Kitob: Informatika 9-sinf", desc);
            Assert.Contains("Bob: 1 — Kompyuter tizimlari", desc);
            Assert.Contains("Mavzu: Operatsion tizimlar", desc);
            Assert.Contains("Sahifa: 17", desc);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public async Task CodeExtractor_Writes_Language_Specific_Comment_Header()
    {
        var layout = new LayoutDocument(
            Title: "Informatika 9-sinf",
            Blocks: new[]
            {
                new LayoutBlock(BlockType.Heading2,
                    new[] { new TextSpan("HTML asoslari") },
                    ChapterNumber: 3, ChapterTitle: "Web texnologiyalari"),
                new LayoutBlock(BlockType.Code,
                    new[] { new TextSpan("<!DOCTYPE html><body>hi</body>") },
                    ChapterNumber: 3, ChapterTitle: "Web texnologiyalari",
                    CodeLang: "html", Page: 71),
                new LayoutBlock(BlockType.Code,
                    new[] { new TextSpan("print('ok')") },
                    ChapterNumber: 3, ChapterTitle: "Web texnologiyalari",
                    CodeLang: "python", Page: 71),
                new LayoutBlock(BlockType.Code,
                    new[] { new TextSpan("body { color: red; }") },
                    ChapterNumber: 3, ChapterTitle: "Web texnologiyalari",
                    CodeLang: "css", Page: 72),
                new LayoutBlock(BlockType.Code,
                    new[] { new TextSpan("SELECT * FROM t;") },
                    ChapterNumber: 3, ChapterTitle: "Web texnologiyalari",
                    CodeLang: "sql", Page: 73),
                new LayoutBlock(BlockType.Code,
                    new[] { new TextSpan("console.log(1);") },
                    ChapterNumber: 3, ChapterTitle: "Web texnologiyalari",
                    CodeLang: "javascript", Page: 74),
                new LayoutBlock(BlockType.Code,
                    new[] { new TextSpan("{\"x\":1}") },
                    ChapterNumber: 3, ChapterTitle: "Web texnologiyalari",
                    CodeLang: "json", Page: 75),
            },
            Images: Array.Empty<ExtractedImage>(),
            PageCount: 1,
            ExtractedBy: "test-fixture");

        var dir = NewTempDir();
        try
        {
            var files = await new CodeExtractor().ExtractAsync(layout, dir, bookTitle: "Informatika 9-sinf");
            Assert.Equal(6, files.Count);
            var html = await File.ReadAllTextAsync(files.First(f => f.SourcePath.EndsWith(".html")).SourcePath);
            var py   = await File.ReadAllTextAsync(files.First(f => f.SourcePath.EndsWith(".py")).SourcePath);
            var css  = await File.ReadAllTextAsync(files.First(f => f.SourcePath.EndsWith(".css")).SourcePath);
            var sql  = await File.ReadAllTextAsync(files.First(f => f.SourcePath.EndsWith(".sql")).SourcePath);
            var js   = await File.ReadAllTextAsync(files.First(f => f.SourcePath.EndsWith(".js")).SourcePath);
            var json = await File.ReadAllTextAsync(files.First(f => f.SourcePath.EndsWith(".json")).SourcePath);

            // HTML — block comment.
            Assert.StartsWith("<!--", html);
            Assert.Contains("Kitob: Informatika 9-sinf", html);
            Assert.Contains("Bob: 3 — Web texnologiyalari", html);
            Assert.Contains("Mavzu: HTML asoslari", html);
            Assert.Contains("Sahifa: 71", html);
            Assert.Contains("-->", html);
            Assert.EndsWith("<!DOCTYPE html><body>hi</body>", html);

            // Python — # line comments.
            Assert.StartsWith("# Kitob: Informatika 9-sinf", py);
            Assert.Contains("# Sahifa: 71", py);
            Assert.EndsWith("print('ok')", py);

            // CSS — /* … */ block.
            Assert.StartsWith("/*", css);
            Assert.Contains("*/", css);
            Assert.EndsWith("body { color: red; }", css);

            // SQL — -- line comments.
            Assert.StartsWith("-- Kitob: Informatika 9-sinf", sql);
            Assert.EndsWith("SELECT * FROM t;", sql);

            // JS — // line comments.
            Assert.StartsWith("// Kitob: Informatika 9-sinf", js);
            Assert.EndsWith("console.log(1);", js);

            // JSON — no header (parser-unsafe), body is raw.
            Assert.Equal("{\"x\":1}", json);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public async Task Extractors_Are_NoOps_When_Layout_Has_None()
    {
        var emptyLayout = LayoutWith(new LayoutBlock(BlockType.Paragraph, new[] { new TextSpan("nothing here") }));
        var dir = NewTempDir();
        try
        {
            Assert.Empty(await new TableExtractor().ExtractAsync(emptyLayout, dir));
            Assert.Empty(await new CodeExtractor().ExtractAsync(emptyLayout, dir));
            Assert.Empty(await new ImageExtractor().ExtractAsync(emptyLayout, dir, describer: null));
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }
}
