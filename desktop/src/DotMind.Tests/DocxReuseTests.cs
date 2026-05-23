// Guards the "reuse converted DOCX" path:
//
// When the user first runs "Convert to DOCX" and then "Braille book bundle"
// against the same document, the bundle step must read the produced DOCX
// instead of re-asking Claude vision about the original file. The state
// service holds the cache; LocalEngine.ReadDocxAsLayoutAsync turns a DOCX
// path back into a LayoutDocument with no network calls. We exercise both
// here against hand-built fixtures (no Claude key needed).

using DotMind.Core;
using DotMind.Desktop.Engine;
using DotMind.Desktop.Services;
using Xunit;

namespace DotMind.Tests;

public sealed class DocxReuseTests
{
    [Fact]
    public void AppStateService_Tracks_Converted_Docx_Per_Document()
    {
        var state = new AppStateService();
        var docA = new DocumentRead(Guid.NewGuid(), "a.pdf", "application/pdf", 100, null, null, DateTime.UtcNow);
        var docB = new DocumentRead(Guid.NewGuid(), "b.pdf", "application/pdf", 100, null, null, DateTime.UtcNow);

        // Pretend the converter wrote a real DOCX to disk for doc A.
        var tmpDocx = Path.Combine(Path.GetTempPath(), $"dotmind-reuse-{Guid.NewGuid():N}.docx");
        File.WriteAllText(tmpDocx, "placeholder");
        try
        {
            state.SetActiveDocument(docA);
            state.SetConvertedDocx(docA.Id, tmpDocx);

            // Same id → cache hit.
            Assert.Equal(tmpDocx, state.GetConvertedDocxFor(docA.Id));

            // Different id → cache miss.
            Assert.Null(state.GetConvertedDocxFor(docB.Id));

            // Switching the active document clears the cache.
            state.SetActiveDocument(docB);
            Assert.Null(state.GetConvertedDocxFor(docA.Id));
            Assert.Null(state.ConvertedDocxPath);
        }
        finally
        {
            try { File.Delete(tmpDocx); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void AppStateService_Cache_Returns_Null_When_File_Was_Deleted()
    {
        var state = new AppStateService();
        var doc = new DocumentRead(Guid.NewGuid(), "x.pdf", "application/pdf", 100, null, null, DateTime.UtcNow);
        var path = Path.Combine(Path.GetTempPath(), $"dotmind-gone-{Guid.NewGuid():N}.docx");
        File.WriteAllText(path, "");
        state.SetActiveDocument(doc);
        state.SetConvertedDocx(doc.Id, path);

        File.Delete(path);

        // File gone → cache must report no hit so the caller falls back to Claude.
        Assert.Null(state.GetConvertedDocxFor(doc.Id));
    }

    [Fact]
    public async Task ReadDocxAsLayoutAsync_Round_Trips_Through_DocxBuilder()
    {
        // Build a tiny layout, write it out as DOCX, read it back. The reader
        // is what the braille bundle uses when the cache is warm; it has to
        // surface the same blocks DocxBuilder wrote.
        var layout = new LayoutDocument(
            Title: "Sinov",
            Blocks: new LayoutBlock[]
            {
                new(BlockType.Heading1, new[] { new TextSpan("Kirish") }, ChapterNumber: 1),
                new(BlockType.Paragraph, new[] { new TextSpan("Bu ikkinchi qator.") }, ChapterNumber: 1),
            },
            Images: Array.Empty<ExtractedImage>(),
            PageCount: 1,
            ExtractedBy: "test");

        var path = Path.Combine(Path.GetTempPath(), $"dotmind-rt-{Guid.NewGuid():N}.docx");
        try
        {
            new DocxBuilder().Write(path, layout);

            using var sandbox = new IsolatedEngine();
            var engine = sandbox.Engine;
            var roundTripped = await engine.ReadDocxAsLayoutAsync(path);

            Assert.Equal("docx-reader", roundTripped.ExtractedBy);
            Assert.Contains(roundTripped.Blocks,
                b => b.Type == BlockType.Heading1
                  && string.Concat(b.Spans.Select(s => s.Text)).Contains("Kirish"));
            Assert.Contains(roundTripped.Blocks,
                b => b.Type == BlockType.Paragraph
                  && string.Concat(b.Spans.Select(s => s.Text)).Contains("ikkinchi qator"));
        }
        finally
        {
            try { File.Delete(path); } catch { /* ignore */ }
        }
    }
}
