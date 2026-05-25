// Stand-alone image extractor.
//
// Walks layout.Images and writes each one to {outDir}/{name}.{ext}. A
// {name}_description.txt sidecar is ALWAYS written — even when no AI
// describer is supplied — because the metadata header ("Kitob / Bob / Mavzu /
// Sahifa") is the user's source-tracking anchor. When a describer is plugged
// in, the AI-derived caption / long description / objects / colors / mood
// lines are appended after the header.
//
// This is the workhorse for the "Rasmlarni ajratish" quick-action button —
// BookPackager performs the same loop but under chapter folders.

using System.Text;
using DotMind.Core;
using DotMind.Desktop.Engine.Cloud;
using DotMind.Desktop.Services.Progress;

namespace DotMind.Desktop.Engine;

public sealed record ExtractedImageFile(
    string OriginalPath,
    string? DescriptionTxtPath,
    int? ChapterNumber,
    string? OriginalName);

public sealed class ImageExtractor
{
    public async Task<List<ExtractedImageFile>> ExtractAsync(
        LayoutDocument layout,
        string outDir,
        ImageService? describer,
        string? bookTitle = null,
        IProgress<ProgressReport>? progress = null,
        int progressStepIndex = 0,
        CancellationToken ct = default)
    {
        Directory.CreateDirectory(outDir);

        var result = new List<ExtractedImageFile>();
        if (layout.Images.Count == 0)
        {
            progress?.Report(new ProgressReport(progressStepIndex, 1));
            return result;
        }

        var blocks = layout.Blocks;
        for (int i = 0; i < layout.Images.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var img = layout.Images[i];
            var baseName = Sanitise(img.OriginalName ?? BuildFallbackName(img));
            var ext = MimeToExt(img.MediaType);

            progress?.Report(new ProgressReport(
                progressStepIndex,
                (double)i / layout.Images.Count,
                ItemIndex: i + 1,
                ItemCount: layout.Images.Count,
                DetailKey: "progress.detail.image",
                DetailArg: baseName));

            var originalPath = Path.Combine(outDir, baseName + ext);
            await File.WriteAllBytesAsync(originalPath, img.Bytes, ct);

            // Resolve the layout block this image belongs to so we can recover
            // the nearest section heading. ExtractedImage carries chapter +
            // page directly, but the "Mavzu" line needs a block index.
            var blockIdx = LayoutContext.FindImageBlockIndex(blocks, img.Ref);
            string? topic = blockIdx >= 0 ? LayoutContext.FindNearestHeading(blocks, blockIdx) : null;
            string? chapterTitle = blockIdx >= 0 ? blocks[blockIdx].ChapterTitle : null;

            // Describer call is optional — try it, but ALWAYS produce the
            // description file with whatever metadata we have.
            ImageDescription? desc = null;
            if (describer is not null)
            {
                try
                {
                    desc = await describer.DescribeAsync(img.Bytes, img.MediaType, baseName + ext, ct);
                }
                catch (OperationCanceledException) { throw; }
                catch { /* Per-image describe failure is non-fatal — header still goes out. */ }
            }

            var descTxt = Path.Combine(outDir, baseName + "_description.txt");
            await File.WriteAllTextAsync(
                descTxt,
                BuildDescription(bookTitle ?? layout.Title, img, chapterTitle, topic, desc),
                new UTF8Encoding(false),
                ct);

            result.Add(new ExtractedImageFile(originalPath, descTxt, img.ChapterNumber, img.OriginalName));
        }

        progress?.Report(new ProgressReport(progressStepIndex, 1));
        return result;
    }

    /// <summary>
    /// Build the description body: 1-4 metadata lines from LayoutContext,
    /// then the AI block (if available).
    /// </summary>
    internal static string BuildDescription(
        string? bookTitle, ExtractedImage img, string? chapterTitle, string? topic, ImageDescription? desc)
    {
        var sb = new StringBuilder();
        var header = LayoutContext.BuildSourceHeader(bookTitle, img.ChapterNumber, chapterTitle, topic, img.Page);
        if (header.Length > 0)
        {
            sb.AppendLine(header);
        }

        if (desc is not null)
        {
            if (header.Length > 0) sb.AppendLine();
            sb.AppendLine("Qisqa nomi: " + desc.ShortCaption);
            sb.AppendLine();
            sb.AppendLine("Ta'lim maqsadi:");
            sb.AppendLine(desc.LongDescription);
            if (desc.Objects.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Asosiy elementlar: " + string.Join(", ", desc.Objects));
            }
            if (desc.Colors.Count > 0) sb.AppendLine("Ranglar: " + string.Join(", ", desc.Colors));
            if (!string.IsNullOrWhiteSpace(desc.Mood)) sb.AppendLine("Kayfiyat: " + desc.Mood);
        }
        return sb.ToString().TrimEnd();
    }

    internal static string BuildFallbackName(ExtractedImage img)
    {
        var c = img.ChapterNumber ?? 0;
        var f = img.FigureNumber ?? 0;
        return $"{c}.{f:D2}-rasm";
    }

    internal static string Sanitise(string name)
    {
        var trimmed = (name ?? "").Trim();
        foreach (var c in Path.GetInvalidFileNameChars())
            trimmed = trimmed.Replace(c, '_');
        if (trimmed.Length > 80) trimmed = trimmed[..80];
        return trimmed.Length == 0 ? "untitled" : trimmed;
    }

    internal static string MimeToExt(string mime) => mime switch
    {
        "image/png" => ".png",
        "image/jpeg" => ".jpeg",
        "image/gif" => ".gif",
        "image/bmp" => ".bmp",
        "image/tiff" => ".tiff",
        "image/webp" => ".webp",
        _ => ".bin",
    };
}
