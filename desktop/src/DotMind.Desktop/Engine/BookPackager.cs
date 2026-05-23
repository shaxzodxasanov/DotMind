// Lays out a LayoutDocument as a directory tree the user can hand to an
// embosser operator: per-chapter / per-section folders, with each figure
// emitted as four side-by-side files (original, text description as docx,
// description in braille, tactile graphic in PEF/BRF/PNG).
//
// Folder naming is zero-padded so file managers sort by chapter order:
//   01_Bob_<title>/
//     01_01_Bolim_<title>/
//       rasm_01_01_01.png
//       rasm_01_01_01_tarifi.docx
//       rasm_01_01_01_tarifi.brl
//       rasm_01_01_01_tactile.pef
//       rasm_01_01_01_tactile.png
//       rasm_01_01_01_tactile.brf
//   _book.docx        — fully formatted DOCX of the whole document
//   _book.brl         — unicode braille of the whole document body
//
// Chapter / section titles are pulled from the nearest preceding Heading1 /
// Heading2 block. When titles are missing we just use the number ("Bob 3").

using System.Runtime.Versioning;
using System.Text;
using DotMind.Core;
using DotMind.Desktop.Engine.Cloud;
using DotMind.Desktop.Engine.Liblouis;

namespace DotMind.Desktop.Engine;

[SupportedOSPlatform("windows")]
public sealed class BookPackager
{
    private readonly DocxBuilder _docx = new();
    private readonly TactileService _tactile = new();

    public async Task<BookPackageResult> PackageAsync(
        LayoutDocument layout,
        string rootDir,
        string bookTitle,
        LiblouisService braille,
        ClaudeImageService? imageService,
        string language = "uz-latn",
        int grade = 1,
        CancellationToken ct = default)
    {
        Directory.CreateDirectory(rootDir);

        // 1) Per-chapter / per-section folder names, derived from headings.
        var headings = CollectHeadings(layout);

        // 2) The whole-book docx + brl.
        var bookDocxPath = Path.Combine(rootDir, "_book.docx");
        _docx.Write(bookDocxPath, layout);

        string? bookBrlPath = null;
        var plain = LayoutToPlainText(layout);
        if (!string.IsNullOrWhiteSpace(plain))
        {
            var brl = braille.Translate(plain, language, grade).Unicode;
            bookBrlPath = Path.Combine(rootDir, "_book.brl");
            File.WriteAllText(bookBrlPath, brl, new UTF8Encoding(false));
        }

        // 3) Walk images, drop each into the matching chapter/section folder.
        var packaged = new List<PackagedImage>();
        foreach (var img in layout.Images)
        {
            var sectionDir = ResolveSectionDir(rootDir, img, headings);
            Directory.CreateDirectory(sectionDir);

            var baseName = BuildFigureBaseName(img);
            var ext = MimeToExt(img.MediaType);
            var originalPath = Path.Combine(sectionDir, baseName + ext);
            await File.WriteAllBytesAsync(originalPath, img.Bytes, ct);

            string? descDocx = null;
            string? descBrl = null;
            ImageDescription? desc = null;
            if (imageService is not null)
            {
                try
                {
                    desc = await imageService.DescribeAsync(img.Bytes, img.MediaType, ct);
                }
                catch
                {
                    // Per-image failure is non-fatal; the original file is still saved.
                }
            }

            if (desc is not null)
            {
                descDocx = Path.Combine(sectionDir, baseName + "_tarifi.docx");
                _docx.Write(descDocx, DescriptionToLayout(desc, img));

                var brl = braille.Translate(desc.LongDescription, language, grade).Unicode;
                descBrl = Path.Combine(sectionDir, baseName + "_tarifi.brl");
                File.WriteAllText(descBrl, brl, new UTF8Encoding(false));
            }

            TactileOutput? tactile = null;
            try
            {
                tactile = _tactile.Render(originalPath, Path.Combine(sectionDir, baseName + "_tactile"));
            }
            catch
            {
                // Unreadable image bytes — original is still saved.
            }

            packaged.Add(new PackagedImage(
                ImageRef: img.Ref,
                ChapterNumber: img.ChapterNumber,
                SectionNumber: img.SectionNumber,
                FigureNumber: img.FigureNumber,
                OriginalPath: originalPath,
                DescriptionDocxPath: descDocx,
                DescriptionBrlPath: descBrl,
                Tactile: tactile));
        }

        return new BookPackageResult(rootDir, bookDocxPath, bookBrlPath, packaged);
    }

    // -- helpers -------------------------------------------------------------

    private sealed record HeadingTitles(Dictionary<int, string> Chapters, Dictionary<(int, int), string> Sections);

    private static HeadingTitles CollectHeadings(LayoutDocument layout)
    {
        var ch = new Dictionary<int, string>();
        var sec = new Dictionary<(int, int), string>();
        foreach (var b in layout.Blocks)
        {
            if (b.Type == BlockType.Heading1 && b.ChapterNumber is int cn)
                ch.TryAdd(cn, JoinSpans(b.Spans));
            else if (b.Type == BlockType.Heading2 && b.ChapterNumber is int cn2 && b.SectionNumber is int sn)
                sec.TryAdd((cn2, sn), JoinSpans(b.Spans));
        }
        return new HeadingTitles(ch, sec);
    }

    private static string ResolveSectionDir(string root, ExtractedImage img, HeadingTitles titles)
    {
        if (img.ChapterNumber is null)
            return Path.Combine(root, "00_Boshqa");

        var ch = img.ChapterNumber.Value;
        var chTitle = titles.Chapters.TryGetValue(ch, out var t) ? t : "Bob";
        var chDir = Path.Combine(root, $"{ch:D2}_Bob_{Sanitise(chTitle)}");

        if (img.SectionNumber is null) return chDir;

        var sn = img.SectionNumber.Value;
        var snTitle = titles.Sections.TryGetValue((ch, sn), out var st) ? st : "Bolim";
        return Path.Combine(chDir, $"{ch:D2}_{sn:D2}_Bolim_{Sanitise(snTitle)}");
    }

    private static string BuildFigureBaseName(ExtractedImage img)
    {
        var c = img.ChapterNumber ?? 0;
        var s = img.SectionNumber ?? 0;
        var f = img.FigureNumber ?? 0;
        return $"rasm_{c:D2}_{s:D2}_{f:D2}";
    }

    private static LayoutDocument DescriptionToLayout(ImageDescription desc, ExtractedImage img)
    {
        var blocks = new List<LayoutBlock>
        {
            new(BlockType.Heading2, new[] { new TextSpan($"Rasm {img.ChapterNumber}.{img.SectionNumber}.{img.FigureNumber}", Bold: true) }),
            new(BlockType.Caption, new[] { new TextSpan(desc.ShortCaption, Italic: true) }),
            new(BlockType.Paragraph, new[] { new TextSpan(desc.LongDescription) }),
        };
        if (desc.Objects.Count > 0)
            blocks.Add(new LayoutBlock(BlockType.Paragraph, new[]
            {
                new TextSpan("Obyektlar: ", Bold: true),
                new TextSpan(string.Join(", ", desc.Objects))
            }));
        if (desc.Colors.Count > 0)
            blocks.Add(new LayoutBlock(BlockType.Paragraph, new[]
            {
                new TextSpan("Ranglar: ", Bold: true),
                new TextSpan(string.Join(", ", desc.Colors))
            }));
        if (!string.IsNullOrWhiteSpace(desc.Mood))
            blocks.Add(new LayoutBlock(BlockType.Paragraph, new[]
            {
                new TextSpan("Kayfiyat: ", Bold: true),
                new TextSpan(desc.Mood!)
            }));

        return new LayoutDocument(
            Title: desc.ShortCaption,
            Blocks: blocks,
            Images: Array.Empty<ExtractedImage>(),
            PageCount: 1,
            ExtractedBy: "image-description");
    }

    private static string LayoutToPlainText(LayoutDocument layout)
    {
        var sb = new StringBuilder();
        foreach (var b in layout.Blocks)
        {
            switch (b.Type)
            {
                case BlockType.Heading1:
                case BlockType.Heading2:
                case BlockType.Heading3:
                case BlockType.Paragraph:
                case BlockType.BulletItem:
                case BlockType.NumberedItem:
                case BlockType.Caption:
                    sb.AppendLine(JoinSpans(b.Spans));
                    sb.AppendLine();
                    break;
                case BlockType.Formula:
                    if (!string.IsNullOrEmpty(b.Latex)) sb.AppendLine("$" + b.Latex + "$").AppendLine();
                    break;
                case BlockType.Table:
                    var lin = TableSemantics.Linearise(b);
                    if (!string.IsNullOrEmpty(lin)) sb.AppendLine(lin).AppendLine();
                    break;
            }
        }
        return sb.ToString().Trim();
    }

    private static string JoinSpans(IReadOnlyList<TextSpan> spans)
    {
        var sb = new StringBuilder();
        foreach (var s in spans) sb.Append(s.Text);
        return sb.ToString();
    }

    private static string Sanitise(string name)
    {
        var trimmed = (name ?? "").Trim();
        foreach (var c in Path.GetInvalidFileNameChars())
            trimmed = trimmed.Replace(c, '_');
        if (trimmed.Length > 40) trimmed = trimmed[..40];
        return trimmed.Length == 0 ? "untitled" : trimmed;
    }

    private static string MimeToExt(string mime) => mime switch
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
