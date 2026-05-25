// Shared layout-block helpers used by the extractors.
//
// All three extractors (table / image / code) need the same kind of
// information to label their output files: "this came from chapter N,
// topic T, page P of book B". Building those lookups in one place keeps the
// extractors short and prevents the four headings from drifting apart.

using System.Text;
using DotMind.Core;

namespace DotMind.Desktop.Engine;

public static class LayoutContext
{
    /// <summary>
    /// Compose the 1-4 metadata lines that head every extracted file:
    /// "Kitob:", "Bob:", "Mavzu:", "Sahifa:". Lines with no data are
    /// omitted — a missing topic shouldn't push a blank "Mavzu:" line.
    /// </summary>
    public static string BuildSourceHeader(
        string? bookTitle,
        int? chapterNumber,
        string? chapterTitle,
        string? topic,
        int page)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(bookTitle))
            sb.AppendLine($"Kitob: {bookTitle.Trim()}");
        if (chapterNumber is int ch && ch > 0)
        {
            var chTitle = string.IsNullOrWhiteSpace(chapterTitle) ? "" : $" — {chapterTitle.Trim()}";
            sb.AppendLine($"Bob: {ch}{chTitle}");
        }
        if (!string.IsNullOrWhiteSpace(topic))
            sb.AppendLine($"Mavzu: {topic.Trim()}");
        if (page > 0)
            sb.AppendLine($"Sahifa: {page}");
        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// Walk backwards from <paramref name="fromIndex"/> looking for the
    /// nearest section heading (Heading2 / Heading3 first, then Heading1).
    /// Returns the heading text or null when none is found.
    /// </summary>
    public static string? FindNearestHeading(IReadOnlyList<LayoutBlock> blocks, int fromIndex)
    {
        if (fromIndex < 0 || fromIndex >= blocks.Count) return null;
        for (int i = fromIndex - 1; i >= 0; i--)
        {
            var b = blocks[i];
            if (b.Type is BlockType.Heading2 or BlockType.Heading3)
                return JoinSpans(b.Spans);
        }
        for (int i = fromIndex - 1; i >= 0; i--)
        {
            var b = blocks[i];
            if (b.Type == BlockType.Heading1)
                return JoinSpans(b.Spans);
        }
        return null;
    }

    /// <summary>
    /// First block of type Image whose <c>ImageRef</c> matches the given id.
    /// Returns -1 when no matching block exists (the image will fall back to
    /// its <c>ExtractedImage.ChapterNumber</c> / <c>Page</c> metadata).
    /// </summary>
    public static int FindImageBlockIndex(IReadOnlyList<LayoutBlock> blocks, string? imageRef)
    {
        if (string.IsNullOrEmpty(imageRef)) return -1;
        for (int i = 0; i < blocks.Count; i++)
        {
            var b = blocks[i];
            if (b.Type == BlockType.Image && string.Equals(b.ImageRef, imageRef, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    /// <summary>
    /// Yield up to <paramref name="take"/> prose blocks in the given direction
    /// (-1 for before, +1 for after). Skips images / tables / headings /
    /// page breaks / code / formula blocks. Bumps into another table or page
    /// break and stops — context past those boundaries is about something
    /// else.
    /// </summary>
    public static IReadOnlyList<LayoutBlock> SurroundingProse(
        IReadOnlyList<LayoutBlock> blocks, int fromIndex, int direction, int take)
    {
        var collected = new List<LayoutBlock>();
        if (fromIndex < 0 || fromIndex >= blocks.Count) return collected;
        for (int i = fromIndex + direction; i >= 0 && i < blocks.Count && collected.Count < take; i += direction)
        {
            var b = blocks[i];
            switch (b.Type)
            {
                case BlockType.Paragraph:
                case BlockType.BulletItem:
                case BlockType.NumberedItem:
                case BlockType.Caption:
                    if (b.Spans.Count == 0) continue;
                    collected.Add(b);
                    break;
                case BlockType.Table:
                case BlockType.PageBreak:
                    return collected;
                default:
                    continue;
            }
        }
        return collected;
    }

    public static string LabelFor(LayoutBlock b) => b.Type switch
    {
        BlockType.Caption => "caption",
        BlockType.BulletItem or BlockType.NumberedItem => "ro'yxat",
        _ => "paragraf",
    };

    public static string JoinSpans(IReadOnlyList<TextSpan> spans)
    {
        var sb = new StringBuilder();
        foreach (var s in spans) sb.Append(s.Text);
        return sb.ToString().Trim();
    }
}
