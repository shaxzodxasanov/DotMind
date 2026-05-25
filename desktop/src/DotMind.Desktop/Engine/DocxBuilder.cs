// LayoutDocument → fully-formatted .docx writer.
//
// Hand-rolled OpenXML, same approach as the minimal exporter in ExportService —
// but here we emit real styles (Heading1/2/3, ListParagraph, Caption), tables
// with borders, and embedded images via /word/media + relationships. This is
// the file the proofreading and Braille stages will read from, so getting the
// styles right matters: liblouis paragraph break detection keys off them.
//
// The /word/styles.xml part declares the styles the document references. We
// include only what we actually use, keeping the file small and Word's "Apply
// Styles" list short.

using System.IO.Compression;
using System.Text;
using DotMind.Core;

namespace DotMind.Desktop.Engine;

public sealed class DocxBuilder
{
    public void Write(string path, LayoutDocument layout)
    {
        using var fs = File.Create(path);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: false);

        var imageEntries = new Dictionary<string, (string EntryName, string Rel)>();
        int imgIdx = 0;
        foreach (var img in layout.Images)
        {
            imgIdx++;
            var ext = MimeToExt(img.MediaType);
            var entryName = $"word/media/image{imgIdx}{ext}";
            var rel = $"rId{100 + imgIdx}";
            AddBinaryEntry(zip, entryName, img.Bytes);
            imageEntries[img.Ref] = (entryName, rel);
        }

        AddEntry(zip, "[Content_Types].xml", BuildContentTypes(imageEntries.Values.Select(v => v.EntryName)));
        AddEntry(zip, "_rels/.rels", BuildRootRels());
        AddEntry(zip, "word/_rels/document.xml.rels", BuildDocumentRels(imageEntries));
        AddEntry(zip, "word/styles.xml", BuildStyles());
        AddEntry(zip, "word/numbering.xml", BuildNumbering());
        AddEntry(zip, "word/document.xml", BuildDocument(layout, imageEntries));
    }

    // -- document.xml ---------------------------------------------------------

    private static string BuildDocument(
        LayoutDocument layout,
        Dictionary<string, (string EntryName, string Rel)> images)
    {
        var sb = new StringBuilder();
        sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.Append("""<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main" """);
        sb.Append("""xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" """);
        sb.Append("""xmlns:wp="http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing" """);
        sb.Append("""xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" """);
        sb.Append("""xmlns:pic="http://schemas.openxmlformats.org/drawingml/2006/picture">""");
        sb.Append("<w:body>");

        if (!string.IsNullOrWhiteSpace(layout.Title))
            EmitHeading(sb, layout.Title!, "Title");

        int picCounter = 0;
        foreach (var block in layout.Blocks)
            EmitBlock(sb, block, images, ref picCounter);

        // Section properties (page size A4 portrait, 1 inch margins).
        sb.Append("""<w:sectPr><w:pgSz w:w="11906" w:h="16838"/>""");
        sb.Append("""<w:pgMar w:top="1440" w:right="1440" w:bottom="1440" w:left="1440" w:header="708" w:footer="708" w:gutter="0"/></w:sectPr>""");
        sb.Append("</w:body></w:document>");
        return sb.ToString();
    }

    private static void EmitBlock(
        StringBuilder sb, LayoutBlock block,
        Dictionary<string, (string EntryName, string Rel)> images,
        ref int picCounter)
    {
        switch (block.Type)
        {
            case BlockType.Heading1: EmitHeading(sb, JoinSpans(block.Spans), "Heading1"); break;
            case BlockType.Heading2: EmitHeading(sb, JoinSpans(block.Spans), "Heading2"); break;
            case BlockType.Heading3: EmitHeading(sb, JoinSpans(block.Spans), "Heading3"); break;
            case BlockType.Caption:  EmitStyledParagraph(sb, block.Spans, "Caption"); break;
            case BlockType.BulletItem:    EmitListItem(sb, block.Spans, numId: 1); break;
            case BlockType.NumberedItem:  EmitListItem(sb, block.Spans, numId: 2); break;
            case BlockType.Formula:
                EmitStyledParagraph(sb,
                    string.IsNullOrEmpty(block.Latex)
                        ? block.Spans
                        : new[] { new TextSpan("$" + block.Latex + "$", Italic: true) },
                    "FormulaPara");
                break;
            case BlockType.Table:
                if (block.TableRows is not null) EmitTable(sb, block.TableRows);
                break;
            case BlockType.Image:
                if (block.ImageRef is not null && images.TryGetValue(block.ImageRef, out var img))
                {
                    picCounter++;
                    EmitImage(sb, img.Rel, picCounter);
                }
                break;
            case BlockType.PageBreak:
                sb.Append("""<w:p><w:r><w:br w:type="page"/></w:r></w:p>""");
                break;
            case BlockType.Code:
                EmitCode(sb, block.Spans);
                break;
            default:
                EmitParagraph(sb, block.Spans);
                break;
        }
    }

    private static void EmitCode(StringBuilder sb, IReadOnlyList<TextSpan> spans)
    {
        // Split the verbatim code into individual paragraphs per line, so
        // Word preserves the indentation and lets a teacher copy-paste it
        // back into an IDE without reformatting.
        var body = string.Concat(spans.Select(s => s.Text));
        var lines = body.Replace("\r\n", "\n").Split('\n');
        foreach (var line in lines)
        {
            sb.Append("""<w:p><w:pPr><w:pStyle w:val="CodeBlock"/></w:pPr><w:r><w:rPr>""");
            sb.Append("""<w:rFonts w:ascii="Consolas" w:hAnsi="Consolas"/></w:rPr>""");
            sb.Append("""<w:t xml:space="preserve">""");
            sb.Append(XmlEscape(line));
            sb.Append("</w:t></w:r></w:p>");
        }
    }

    private static void EmitHeading(StringBuilder sb, string text, string style)
    {
        sb.Append($"""<w:p><w:pPr><w:pStyle w:val="{style}"/></w:pPr>""");
        sb.Append("""<w:r><w:t xml:space="preserve">""");
        sb.Append(XmlEscape(text));
        sb.Append("</w:t></w:r></w:p>");
    }

    private static void EmitParagraph(StringBuilder sb, IReadOnlyList<TextSpan> spans)
    {
        sb.Append("<w:p>");
        foreach (var span in spans) EmitRun(sb, span);
        sb.Append("</w:p>");
    }

    private static void EmitStyledParagraph(StringBuilder sb, IReadOnlyList<TextSpan> spans, string style)
    {
        sb.Append($"""<w:p><w:pPr><w:pStyle w:val="{style}"/></w:pPr>""");
        foreach (var span in spans) EmitRun(sb, span);
        sb.Append("</w:p>");
    }

    private static void EmitListItem(StringBuilder sb, IReadOnlyList<TextSpan> spans, int numId)
    {
        sb.Append("""<w:p><w:pPr><w:pStyle w:val="ListParagraph"/>""");
        sb.Append($"""<w:numPr><w:ilvl w:val="0"/><w:numId w:val="{numId}"/></w:numPr></w:pPr>""");
        foreach (var span in spans) EmitRun(sb, span);
        sb.Append("</w:p>");
    }

    private static void EmitRun(StringBuilder sb, TextSpan span)
    {
        sb.Append("<w:r>");
        bool hasProps = span.Bold || span.Italic || span.Underline;
        if (hasProps)
        {
            sb.Append("<w:rPr>");
            if (span.Bold) sb.Append("<w:b/>");
            if (span.Italic) sb.Append("<w:i/>");
            if (span.Underline) sb.Append("""<w:u w:val="single"/>""");
            sb.Append("</w:rPr>");
        }
        sb.Append("""<w:t xml:space="preserve">""");
        sb.Append(XmlEscape(span.Text));
        sb.Append("</w:t></w:r>");
    }

    private static void EmitTable(StringBuilder sb, IReadOnlyList<IReadOnlyList<IReadOnlyList<TextSpan>>> rows)
    {
        sb.Append("<w:tbl><w:tblPr>");
        sb.Append("""<w:tblBorders>""");
        foreach (var edge in new[] { "top", "left", "bottom", "right", "insideH", "insideV" })
            sb.Append($"""<w:{edge} w:val="single" w:sz="4" w:color="auto"/>""");
        sb.Append("""</w:tblBorders><w:tblW w:w="0" w:type="auto"/></w:tblPr>""");

        foreach (var row in rows)
        {
            sb.Append("<w:tr>");
            foreach (var cell in row)
            {
                sb.Append("<w:tc><w:tcPr><w:tcW w:w=\"0\" w:type=\"auto\"/></w:tcPr>");
                sb.Append("<w:p>");
                foreach (var span in cell) EmitRun(sb, span);
                sb.Append("</w:p></w:tc>");
            }
            sb.Append("</w:tr>");
        }
        sb.Append("</w:tbl>");
    }

    private static void EmitImage(StringBuilder sb, string rel, int id)
    {
        // 6 inch wide, scaled to keep aspect — Word will respect the cx/cy at
        // 914400 EMU per inch.
        const long emuPerInch = 914400;
        long cx = 6 * emuPerInch;
        long cy = (long)(4.5 * emuPerInch);

        sb.Append("<w:p><w:r>");
        sb.Append("<w:drawing>");
        sb.Append($"""<wp:inline distT="0" distB="0" distL="0" distR="0">""");
        sb.Append($"""<wp:extent cx="{cx}" cy="{cy}"/>""");
        sb.Append("""<wp:effectExtent l="0" t="0" r="0" b="0"/>""");
        sb.Append($"""<wp:docPr id="{id}" name="Image{id}"/>""");
        sb.Append("<wp:cNvGraphicFramePr/>");
        sb.Append("""<a:graphic xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">""");
        sb.Append("""<a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/picture">""");
        sb.Append("""<pic:pic xmlns:pic="http://schemas.openxmlformats.org/drawingml/2006/picture">""");
        sb.Append($"""<pic:nvPicPr><pic:cNvPr id="{id}" name="Image{id}"/><pic:cNvPicPr/></pic:nvPicPr>""");
        sb.Append($"""<pic:blipFill><a:blip r:embed="{rel}"/><a:stretch><a:fillRect/></a:stretch></pic:blipFill>""");
        sb.Append($"""<pic:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="{cx}" cy="{cy}"/></a:xfrm>""");
        sb.Append("""<a:prstGeom prst="rect"><a:avLst/></a:prstGeom></pic:spPr></pic:pic>""");
        sb.Append("</a:graphicData></a:graphic></wp:inline></w:drawing></w:r></w:p>");
    }

    // -- static parts --------------------------------------------------------

    private static string BuildContentTypes(IEnumerable<string> imageEntries)
    {
        var sb = new StringBuilder();
        sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.Append("""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""");
        sb.Append("""<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        sb.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        sb.Append("""<Default Extension="png" ContentType="image/png"/>""");
        sb.Append("""<Default Extension="jpeg" ContentType="image/jpeg"/>""");
        sb.Append("""<Default Extension="jpg" ContentType="image/jpeg"/>""");
        sb.Append("""<Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>""");
        sb.Append("""<Override PartName="/word/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml"/>""");
        sb.Append("""<Override PartName="/word/numbering.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.numbering+xml"/>""");
        sb.Append("</Types>");
        return sb.ToString();
    }

    private static string BuildRootRels() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
        </Relationships>
        """;

    private static string BuildDocumentRels(Dictionary<string, (string EntryName, string Rel)> images)
    {
        var sb = new StringBuilder();
        sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.Append("""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
        sb.Append("""<Relationship Id="rIdStyles" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>""");
        sb.Append("""<Relationship Id="rIdNum" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/numbering" Target="numbering.xml"/>""");
        foreach (var (_, (entryName, rel)) in images)
        {
            var target = entryName.StartsWith("word/") ? entryName[5..] : entryName;
            sb.Append($"""<Relationship Id="{rel}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/image" Target="{target}"/>""");
        }
        sb.Append("</Relationships>");
        return sb.ToString();
    }

    private static string BuildStyles() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
          <w:style w:type="paragraph" w:styleId="Title"><w:name w:val="Title"/>
            <w:pPr><w:spacing w:before="240" w:after="240"/></w:pPr>
            <w:rPr><w:b/><w:sz w:val="48"/></w:rPr></w:style>
          <w:style w:type="paragraph" w:styleId="Heading1"><w:name w:val="heading 1"/>
            <w:pPr><w:outlineLvl w:val="0"/><w:spacing w:before="240" w:after="120"/></w:pPr>
            <w:rPr><w:b/><w:sz w:val="36"/></w:rPr></w:style>
          <w:style w:type="paragraph" w:styleId="Heading2"><w:name w:val="heading 2"/>
            <w:pPr><w:outlineLvl w:val="1"/><w:spacing w:before="200" w:after="100"/></w:pPr>
            <w:rPr><w:b/><w:sz w:val="30"/></w:rPr></w:style>
          <w:style w:type="paragraph" w:styleId="Heading3"><w:name w:val="heading 3"/>
            <w:pPr><w:outlineLvl w:val="2"/><w:spacing w:before="160" w:after="80"/></w:pPr>
            <w:rPr><w:b/><w:sz w:val="26"/></w:rPr></w:style>
          <w:style w:type="paragraph" w:styleId="Caption"><w:name w:val="caption"/>
            <w:pPr><w:spacing w:before="80" w:after="160"/></w:pPr>
            <w:rPr><w:i/><w:sz w:val="20"/></w:rPr></w:style>
          <w:style w:type="paragraph" w:styleId="FormulaPara"><w:name w:val="Formula"/>
            <w:pPr><w:jc w:val="center"/><w:spacing w:before="120" w:after="120"/></w:pPr>
            <w:rPr><w:rFonts w:ascii="Cambria Math" w:hAnsi="Cambria Math"/></w:rPr></w:style>
          <w:style w:type="paragraph" w:styleId="ListParagraph"><w:name w:val="List Paragraph"/>
            <w:pPr><w:ind w:left="720"/></w:pPr></w:style>
          <w:style w:type="paragraph" w:styleId="CodeBlock"><w:name w:val="Code Block"/>
            <w:pPr><w:spacing w:before="40" w:after="40"/><w:ind w:left="240"/></w:pPr>
            <w:rPr><w:rFonts w:ascii="Consolas" w:hAnsi="Consolas"/><w:sz w:val="20"/></w:rPr></w:style>
        </w:styles>
        """;

    private static string BuildNumbering() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <w:numbering xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
          <w:abstractNum w:abstractNumId="0">
            <w:lvl w:ilvl="0"><w:numFmt w:val="bullet"/><w:lvlText w:val="•"/>
              <w:pPr><w:ind w:left="720" w:hanging="360"/></w:pPr></w:lvl>
          </w:abstractNum>
          <w:abstractNum w:abstractNumId="1">
            <w:lvl w:ilvl="0"><w:start w:val="1"/><w:numFmt w:val="decimal"/><w:lvlText w:val="%1."/>
              <w:pPr><w:ind w:left="720" w:hanging="360"/></w:pPr></w:lvl>
          </w:abstractNum>
          <w:num w:numId="1"><w:abstractNumId w:val="0"/></w:num>
          <w:num w:numId="2"><w:abstractNumId w:val="1"/></w:num>
        </w:numbering>
        """;

    // -- helpers --------------------------------------------------------------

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

    private static string JoinSpans(IReadOnlyList<TextSpan> spans)
    {
        var sb = new StringBuilder();
        foreach (var s in spans) sb.Append(s.Text);
        return sb.ToString();
    }

    private static string XmlEscape(string s) => s
        .Replace("&", "&amp;")
        .Replace("<", "&lt;")
        .Replace(">", "&gt;");

    private static void AddEntry(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        writer.Write(content);
    }

    private static void AddBinaryEntry(ZipArchive zip, string name, byte[] bytes)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        stream.Write(bytes, 0, bytes.Length);
    }
}
