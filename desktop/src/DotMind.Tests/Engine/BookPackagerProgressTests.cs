// Exercise BookPackager.PackageAsync to confirm it emits progress reports in
// the right order, with per-item ItemIndex/ItemCount for the image and table
// loops, and that cancellation surfaces as OperationCanceledException.

using System.Runtime.Versioning;
using DotMind.Core;
using DotMind.Desktop.Engine;
using DotMind.Desktop.Engine.Liblouis;
using DotMind.Desktop.Services.Progress;
using Xunit;

namespace DotMind.Tests.Engine;

[SupportedOSPlatform("windows")]
public sealed class BookPackagerProgressTests
{
    private static LayoutDocument BuildFixture(int imageCount, int tableCount)
    {
        var blocks = new List<LayoutBlock>
        {
            new(BlockType.Heading1,
                new[] { new TextSpan("01-bob") },
                ChapterNumber: 1,
                ChapterTitle: "Test"),
            new(BlockType.Paragraph,
                new[] { new TextSpan("Salom dunyo.") }),
        };
        // Tables
        for (var t = 0; t < tableCount; t++)
        {
            blocks.Add(new LayoutBlock(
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
                TableName: $"1.{t + 1:D2}-jadval"));
        }
        // Images
        var images = new List<ExtractedImage>();
        var pngHeader = new byte[]
        {
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, // PNG signature
        };
        for (var i = 0; i < imageCount; i++)
        {
            images.Add(new ExtractedImage(
                Ref: $"img{i}",
                Bytes: pngHeader,
                MediaType: "image/png",
                Page: 1,
                ChapterNumber: 1,
                SectionNumber: null,
                FigureNumber: i + 1,
                CaptionText: null,
                OriginalName: $"1.{i + 1:D2}-rasm"));
        }
        return new LayoutDocument(
            Title: "Test",
            Blocks: blocks,
            Images: images,
            PageCount: 1,
            ExtractedBy: "docx-reader");
    }

    [Fact]
    public async Task PackageAsync_Emits_Reports_In_Step_Order()
    {
        var braille = new LiblouisService();
        var packager = new BookPackager();
        var layout = BuildFixture(imageCount: 2, tableCount: 1);

        var rootDir = Path.Combine(Path.GetTempPath(), $"dotmind-test-{Guid.NewGuid():N}");
        var reports = new List<ProgressReport>();
        var reporter = new Progress<ProgressReport>(reports.Add);

        try
        {
            await packager.PackageAsync(
                layout, rootDir, "Test", braille, imageService: null,
                progress: reporter);
        }
        finally
        {
            try { Directory.Delete(rootDir, recursive: true); } catch { /* ignore */ }
        }

        // Progress<T> dispatches via SynchronizationContext.Post which queues
        // through the thread pool — drain by waiting a beat.
        await Task.Delay(80);

        Assert.NotEmpty(reports);
        // Step indices must be monotonically non-decreasing.
        for (var i = 1; i < reports.Count; i++)
            Assert.True(reports[i].StepIndex >= reports[i - 1].StepIndex,
                $"Step index regressed at #{i}: {reports[i - 1].StepIndex} → {reports[i].StepIndex}");
        // At least one report for each of the four packager phases (math,
        // docx, brl, assets).
        var distinctSteps = reports.Select(r => r.StepIndex).Distinct().ToList();
        Assert.Contains(0, distinctSteps);
        Assert.Contains(1, distinctSteps);
        Assert.Contains(2, distinctSteps);
        Assert.Contains(3, distinctSteps);
    }

    [Fact]
    public async Task PackageAsync_Emits_Per_Item_Reports_During_Image_Loop()
    {
        var braille = new LiblouisService();
        var packager = new BookPackager();
        var layout = BuildFixture(imageCount: 3, tableCount: 0);

        var rootDir = Path.Combine(Path.GetTempPath(), $"dotmind-test-{Guid.NewGuid():N}");
        var reports = new List<ProgressReport>();
        var reporter = new Progress<ProgressReport>(reports.Add);

        try
        {
            await packager.PackageAsync(
                layout, rootDir, "Test", braille, imageService: null,
                progress: reporter);
        }
        finally
        {
            try { Directory.Delete(rootDir, recursive: true); } catch { /* ignore */ }
        }
        await Task.Delay(80);

        var imageReports = reports
            .Where(r => r.DetailKey == "progress.detail.image")
            .ToList();
        Assert.Equal(3, imageReports.Count);
        Assert.Equal(1, imageReports[0].ItemIndex);
        Assert.Equal(3, imageReports[0].ItemCount);
        Assert.Equal(3, imageReports[2].ItemIndex);
    }

    [Fact]
    public async Task PackageAsync_Emits_Per_Item_Reports_During_Table_Loop()
    {
        var braille = new LiblouisService();
        var packager = new BookPackager();
        var layout = BuildFixture(imageCount: 0, tableCount: 2);

        var rootDir = Path.Combine(Path.GetTempPath(), $"dotmind-test-{Guid.NewGuid():N}");
        var reports = new List<ProgressReport>();
        var reporter = new Progress<ProgressReport>(reports.Add);

        try
        {
            await packager.PackageAsync(
                layout, rootDir, "Test", braille, imageService: null,
                progress: reporter);
        }
        finally
        {
            try { Directory.Delete(rootDir, recursive: true); } catch { /* ignore */ }
        }
        await Task.Delay(80);

        var tableReports = reports
            .Where(r => r.DetailKey == "progress.detail.table")
            .ToList();
        Assert.Equal(2, tableReports.Count);
        Assert.Equal(2, tableReports[0].ItemCount);
    }

    [Fact]
    public async Task PackageAsync_Respects_CancellationToken()
    {
        var braille = new LiblouisService();
        var packager = new BookPackager();
        var layout = BuildFixture(imageCount: 5, tableCount: 0);

        var rootDir = Path.Combine(Path.GetTempPath(), $"dotmind-test-{Guid.NewGuid():N}");
        using var cts = new CancellationTokenSource();
        cts.Cancel();   // pre-cancel; the first ThrowIfCancellationRequested in the image loop trips

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await packager.PackageAsync(
                layout, rootDir, "Test", braille, imageService: null,
                ct: cts.Token);
        });

        try { Directory.Delete(rootDir, recursive: true); } catch { /* ignore */ }
    }
}
