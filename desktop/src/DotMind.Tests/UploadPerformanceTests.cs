// Regression guards for the bugs found in the 11 MB PDF report:
//
//   1) UploadDocumentAsync must NOT synchronously crawl the file for text —
//      that was the path that hung the UI for several minutes on large PDFs.
//      We assert by uploading a 6 MB junk file and timing the call.
//   2) MinimalPdfText.IndexOf used to be O(N) per call and O(N^2) overall on
//      multi-stream PDFs. We assert the new Span-based search returns from a
//      synthetic 5 MB binary in well under one second.
//
// These are timing-sensitive but the bar is loose enough (≤ 2 s for a 6 MB
// upload, ≤ 1 s for a 5 MB needle scan) that even a slow CI box should pass.

using System.Diagnostics;
using DotMind.Desktop.Services;
using Xunit;

namespace DotMind.Tests;

public sealed class UploadPerformanceTests
{
    [Fact]
    public async Task UploadDocumentAsync_Does_Not_Block_On_Large_File()
    {
        // 6 MB of zeros — large enough that synchronous OCR would visibly hang.
        var tmp = Path.Combine(Path.GetTempPath(), $"dotmind-perf-{Guid.NewGuid():N}.pdf");
        await File.WriteAllBytesAsync(tmp, new byte[6 * 1024 * 1024]);
        try
        {
            using var sandbox = new IsolatedEngine();
            var engine = sandbox.Engine;
            var sw = Stopwatch.StartNew();
            var resp = await engine.UploadDocumentAsync(tmp);
            sw.Stop();

            Assert.NotNull(resp);
            Assert.True(sw.Elapsed.TotalSeconds < 2,
                $"Upload took {sw.Elapsed.TotalSeconds:F1}s — text extraction is leaking into the upload path.");
        }
        finally
        {
            try { File.Delete(tmp); } catch { /* ignore */ }
        }
    }

    [Fact]
    public async Task UploadDocumentAsync_Records_Document_Without_Source_Text()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"dotmind-perf-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(tmp, "salom dunyo");
        try
        {
            using var sandbox = new IsolatedEngine();
            var engine = sandbox.Engine;
            var resp = await engine.UploadDocumentAsync(tmp);
            Assert.NotNull(resp);
            var docs = await engine.ListDocumentsAsync();
            var doc = docs.First(d => d.Id == resp!.Id);
            Assert.Null(doc.SourceText);   // pre-extraction must not happen on upload
            Assert.Equal(resp.Filename, doc.Filename);

            // ExtractTextAsync should still produce the text on demand.
            var extracted = await engine.ExtractTextAsync(resp.Id);
            Assert.NotNull(extracted);
            Assert.Contains("salom", extracted!.Text);
        }
        finally
        {
            try { File.Delete(tmp); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void MinimalPdfText_Scans_A_5MB_Blob_In_Under_A_Second()
    {
        // A 5 MB synthetic blob with no PDF streams — exercises the IndexOf
        // path that used to be O(N^2). The function should bail out quickly
        // when no "stream" markers are found.
        var tmp = Path.Combine(Path.GetTempPath(), $"dotmind-perf-{Guid.NewGuid():N}.pdf");
        var bytes = new byte[5 * 1024 * 1024];
        new Random(42).NextBytes(bytes);
        File.WriteAllBytes(tmp, bytes);
        try
        {
            var sw = Stopwatch.StartNew();
            var (_, _) = DotMind.Desktop.Engine.MinimalPdfText.Extract(tmp);
            sw.Stop();

            Assert.True(sw.Elapsed.TotalSeconds < 1,
                $"MinimalPdfText.Extract took {sw.Elapsed.TotalSeconds:F2}s on a 5 MB blob — IndexOf is the bottleneck again.");
        }
        finally
        {
            try { File.Delete(tmp); } catch { /* ignore */ }
        }
    }
}
