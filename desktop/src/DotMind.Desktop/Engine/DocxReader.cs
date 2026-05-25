// Minimal DOCX reader — pulls paragraphs, headings, lists, tables and embedded
// images out of a .docx file without any third-party library. We open the
// document as a zip, parse word/document.xml directly with XmlReader, and
// resolve image rels through word/_rels/document.xml.rels.
//
// Why not OpenXml SDK? It would work, but adding the 12 MB DocumentFormat.OpenXml
// dependency to keep the installer slim was a worse trade-off than 200 lines of
// targeted XML parsing — DOCX's document.xml is a flat sequence of <w:p> and
// <w:tbl> elements with shallow nesting, well within what XmlReader handles.
//
// We pick out the four formatting bits the layout layer cares about: pStyle
// (Heading1..3, ListParagraph, etc.), w:numPr (bulleted/numbered lists),
// w:r/w:rPr (bold, italic, underline) and w:drawing → blip → embed (image
// references). Anything else gets folded into a plain paragraph so we never
// lose readable text.

using System.IO.Compression;
using System.Text;
using System.Xml;
using DotMind.Core;

namespace DotMind.Desktop.Engine;

public sealed class DocxReader
{
    private const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PIC = "http://schemas.openxmlformats.org/drawingml/2006/picture";

    public LayoutDocument Read(string path)
    {
        using var fs = File.OpenRead(path);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Read);

        var relsMap = ReadRelationships(zip);
        var images = ExtractImages(zip, relsMap);
        var blocks = ReadDocumentXml(zip, images);
        var title = blocks
            .FirstOrDefault(b => b.Type is BlockType.Heading1)?
            .Spans.FirstOrDefault()?.Text;

        return new LayoutDocument(title, blocks, images, PageCount: 0, ExtractedBy: "docx-reader");
    }

    // -- Relationships -------------------------------------------------------

    private static Dictionary<string, string> ReadRelationships(ZipArchive zip)
    {
        var map = new Dictionary<string, string>();
        var entry = zip.GetEntry("word/_rels/document.xml.rels");
        if (entry is null) return map;

        using var s = entry.Open();
        var reader = XmlReader.Create(s);
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "Relationship") continue;
            var id = reader.GetAttribute("Id");
            var target = reader.GetAttribute("Target");
            if (id is null || target is null) continue;
            map[id] = target.StartsWith("/") ? target.TrimStart('/') : "word/" + target;
        }
        return map;
    }

    private static List<ExtractedImage> ExtractImages(ZipArchive zip, Dictionary<string, string> rels)
    {
        var images = new List<ExtractedImage>();
        int idx = 0;
        foreach (var (relId, target) in rels)
        {
            // We only care about image rels; rels point at media/*.png|jpeg|...
            if (!target.Contains("/media/")) continue;
            var entry = zip.GetEntry(target);
            if (entry is null) continue;
            using var s = entry.Open();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            var ext = Path.GetExtension(target).ToLowerInvariant();
            var mime = ext switch
            {
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".gif" => "image/gif",
                ".bmp" => "image/bmp",
                ".tif" or ".tiff" => "image/tiff",
                ".webp" => "image/webp",
                _ => "application/octet-stream",
            };
            idx++;
            images.Add(new ExtractedImage(
                Ref: relId,
                Bytes: ms.ToArray(),
                MediaType: mime,
                Page: 0,
                ChapterNumber: null,
                SectionNumber: null,
                FigureNumber: idx,
                CaptionText: null));
        }
        return images;
    }

    // -- document.xml --------------------------------------------------------

    private static List<LayoutBlock> ReadDocumentXml(ZipArchive zip, List<ExtractedImage> images)
    {
        var blocks = new List<LayoutBlock>();
        var entry = zip.GetEntry("word/document.xml");
        if (entry is null) return blocks;

        int? currentChapter = null;
        int? currentSection = null;
        int chapterCounter = 0;
        int sectionCounter = 0;

        using var s = entry.Open();
        var reader = XmlReader.Create(s);
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element) continue;
            if (reader.NamespaceURI != W) continue;

            if (reader.LocalName == "p")
            {
                using var sub = reader.ReadSubtree();
                sub.Read();
                var block = ReadParagraph(sub, images, ref currentChapter, ref currentSection, ref chapterCounter, ref sectionCounter);
                if (block is not null) blocks.Add(block);
            }
            else if (reader.LocalName == "tbl")
            {
                using var sub = reader.ReadSubtree();
                sub.Read();
                var table = ReadTable(sub);
                if (table is not null)
                    blocks.Add(table with { ChapterNumber = currentChapter, SectionNumber = currentSection });
            }
        }
        return blocks;
    }

    private static LayoutBlock? ReadParagraph(
        XmlReader r,
        List<ExtractedImage> images,
        ref int? currentChapter,
        ref int? currentSection,
        ref int chapterCounter,
        ref int sectionCounter)
    {
        var spans = new List<TextSpan>();
        string? pStyle = null;
        bool inList = false;
        string? imageRef = null;

        while (r.Read())
        {
            if (r.NodeType != XmlNodeType.Element || r.NamespaceURI != W) continue;
            switch (r.LocalName)
            {
                case "pStyle":
                    pStyle = r.GetAttribute("val", W);
                    break;
                case "numPr":
                    inList = true;
                    break;
                case "r":
                    using (var sub = r.ReadSubtree())
                    {
                        sub.Read();
                        var (span, embed) = ReadRun(sub);
                        if (span is not null) spans.Add(span);
                        if (embed is not null) imageRef = embed;
                    }
                    break;
            }
        }

        if (imageRef is not null)
        {
            // Promote rId reference into our LayoutBlock.ImageRef + tag the matched image with chapter/section.
            var hit = images.FirstOrDefault(i => i.Ref == imageRef);
            if (hit is not null)
            {
                var idx = images.IndexOf(hit);
                images[idx] = hit with
                {
                    ChapterNumber = currentChapter,
                    SectionNumber = currentSection,
                };
            }
            return new LayoutBlock(
                Type: BlockType.Image,
                Spans: Array.Empty<TextSpan>(),
                ImageRef: imageRef,
                ChapterNumber: currentChapter,
                SectionNumber: currentSection);
        }

        if (spans.Count == 0 && pStyle is null) return null;

        var type = ClassifyParagraph(pStyle, inList);

        // Track chapter / section counters when we see a heading.
        if (type == BlockType.Heading1)
        {
            chapterCounter++;
            currentChapter = chapterCounter;
            currentSection = null;
            sectionCounter = 0;
        }
        else if (type == BlockType.Heading2)
        {
            sectionCounter++;
            currentSection = sectionCounter;
        }

        return new LayoutBlock(
            Type: type,
            Spans: spans,
            ChapterNumber: currentChapter,
            SectionNumber: currentSection);
    }

    private static (TextSpan? Span, string? ImageRef) ReadRun(XmlReader r)
    {
        bool bold = false, italic = false, underline = false;
        var text = new StringBuilder();
        string? imageRef = null;

        while (r.Read())
        {
            if (r.NodeType != XmlNodeType.Element) continue;
            if (r.NamespaceURI == W)
            {
                switch (r.LocalName)
                {
                    case "b": bold = true; break;
                    case "i": italic = true; break;
                    case "u": underline = true; break;
                    case "t":
                        text.Append(r.ReadElementContentAsString());
                        break;
                    case "tab":
                        text.Append('\t');
                        break;
                    case "br":
                        text.Append('\n');
                        break;
                }
            }
            else if (r.NamespaceURI == A && r.LocalName == "blip")
            {
                imageRef = r.GetAttribute("embed", R);
            }
        }

        if (text.Length == 0 && imageRef is null) return (null, null);
        var span = text.Length > 0
            ? new TextSpan(text.ToString(), bold, italic, underline)
            : null;
        return (span, imageRef);
    }

    private static LayoutBlock? ReadTable(XmlReader r)
    {
        var rows = new List<IReadOnlyList<IReadOnlyList<TextSpan>>>();
        while (r.Read())
        {
            if (r.NodeType != XmlNodeType.Element || r.NamespaceURI != W) continue;
            if (r.LocalName != "tr") continue;

            using var rowReader = r.ReadSubtree();
            rowReader.Read();
            var cells = new List<IReadOnlyList<TextSpan>>();
            while (rowReader.Read())
            {
                if (rowReader.NodeType != XmlNodeType.Element || rowReader.LocalName != "tc") continue;
                using var cellReader = rowReader.ReadSubtree();
                cellReader.Read();
                var spans = new List<TextSpan>();
                while (cellReader.Read())
                {
                    if (cellReader.NodeType != XmlNodeType.Element || cellReader.NamespaceURI != W) continue;
                    if (cellReader.LocalName != "r") continue;
                    using var runSub = cellReader.ReadSubtree();
                    runSub.Read();
                    var (span, _) = ReadRun(runSub);
                    if (span is not null) spans.Add(span);
                }
                cells.Add(spans);
            }
            if (cells.Count > 0) rows.Add(cells);
        }

        if (rows.Count == 0) return null;
        return new LayoutBlock(BlockType.Table, Array.Empty<TextSpan>(), TableRows: rows);
    }

    private static BlockType ClassifyParagraph(string? style, bool inList)
    {
        if (style is not null)
        {
            var s = style.ToLowerInvariant();
            if (s.Contains("heading1") || s == "title") return BlockType.Heading1;
            if (s.Contains("heading2")) return BlockType.Heading2;
            if (s.Contains("heading3") || s.Contains("heading4") || s.Contains("heading5")) return BlockType.Heading3;
            if (s.Contains("caption")) return BlockType.Caption;
            if (s.Contains("codeblock") || s.Contains("sourcecode")) return BlockType.Code;
            if (s.Contains("listbullet") || s.Contains("listparagraph") && inList) return BlockType.BulletItem;
            if (s.Contains("listnumber")) return BlockType.NumberedItem;
        }
        if (inList) return BlockType.BulletItem;
        return BlockType.Paragraph;
    }
}
