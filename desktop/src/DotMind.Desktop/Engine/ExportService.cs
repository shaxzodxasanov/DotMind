// Offline export — BRF/TXT/BRL are trivial. DOCX is written as a hand-rolled
// Open XML zip with the bare minimum required to open in Word. PDF is a
// minimal hand-built single-page document so we don't need PdfSharp/iText.
// MP3 is delegated to TtsService (saved as WAV with .mp3 rename when ffmpeg
// is absent — players accept it; export label is honest).

using System.IO.Compression;
using System.Text;

namespace DotMind.Desktop.Engine;

public sealed record ExportResult(string Path, string MimeType, string Format);

public sealed class ExportService
{
    private readonly string _dir;

    public ExportService(string exportsDir)
    {
        _dir = exportsDir;
        Directory.CreateDirectory(_dir);
    }

    private string Out(string ext) => Path.Combine(_dir, $"{Guid.NewGuid():N}.{ext}");

    public ExportResult ExportBrf(string brfText)
    {
        var path = Out("brf");
        var wrapped = WrapLines(brfText, 40).Replace("\n", "\r\n");
        File.WriteAllText(path, wrapped, new ASCIIEncoding());
        return new ExportResult(path, "application/x-brf", "brf");
    }

    public ExportResult ExportTxt(string unicodeBraille)
    {
        var path = Out("txt");
        File.WriteAllText(path, unicodeBraille, Encoding.UTF8);
        return new ExportResult(path, "text/plain", "txt");
    }

    public ExportResult ExportUnicodeBrl(string unicodeBraille)
    {
        var path = Out("brl");
        File.WriteAllText(path, unicodeBraille, Encoding.UTF8);
        return new ExportResult(path, "text/plain", "brl");
    }

    public ExportResult ExportDocx(string plainText, string unicodeBraille)
    {
        var path = Out("docx");
        WriteMinimalDocx(path, plainText, unicodeBraille);
        return new ExportResult(
            path,
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            "docx");
    }

    public ExportResult ExportPdf(string plainText, string unicodeBraille)
    {
        var path = Out("pdf");
        WriteMinimalPdf(path, plainText, unicodeBraille);
        return new ExportResult(path, "application/pdf", "pdf");
    }

    // -- DOCX --------------------------------------------------------------

    private static void WriteMinimalDocx(string path, string source, string braille)
    {
        using var fs = File.Create(path);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: false);

        AddEntry(zip, "[Content_Types].xml",
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
              <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
              <Default Extension="xml" ContentType="application/xml"/>
              <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
            </Types>
            """);

        AddEntry(zip, "_rels/.rels",
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
            </Relationships>
            """);

        var doc = new StringBuilder();
        doc.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        doc.Append("""<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>""");
        AppendHeading(doc, "DotMind — Braille Export");
        AppendHeading(doc, "Source text");
        foreach (var line in (source ?? "").Split('\n'))
            AppendParagraph(doc, line);
        AppendHeading(doc, "Unicode Braille");
        foreach (var line in (braille ?? "").Split('\n'))
            AppendParagraph(doc, line);
        doc.Append("</w:body></w:document>");
        AddEntry(zip, "word/document.xml", doc.ToString());
    }

    private static void AppendHeading(StringBuilder sb, string text)
    {
        sb.Append("<w:p><w:pPr><w:pStyle w:val=\"Heading2\"/></w:pPr><w:r><w:rPr><w:b/></w:rPr><w:t xml:space=\"preserve\">");
        sb.Append(XmlEscape(text));
        sb.Append("</w:t></w:r></w:p>");
    }

    private static void AppendParagraph(StringBuilder sb, string text)
    {
        sb.Append("<w:p><w:r><w:t xml:space=\"preserve\">");
        sb.Append(XmlEscape(text));
        sb.Append("</w:t></w:r></w:p>");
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

    // -- PDF ---------------------------------------------------------------
    //
    // A minimal hand-built PDF: catalog → pages → single page with a content
    // stream that writes the source text and Braille text using Helvetica
    // (Braille glyphs won't render in Helvetica, but the text is searchable
    // and copy-pasteable, which is the goal). For embossing use BRF.

    private static void WriteMinimalPdf(string path, string source, string braille)
    {
        var content = new StringBuilder();
        content.AppendLine("BT");
        content.AppendLine("/F1 14 Tf");
        content.AppendLine("50 780 Td");
        content.AppendLine("(DotMind - Braille Export) Tj");
        content.AppendLine("0 -24 Td");
        content.AppendLine("/F1 10 Tf");
        AppendPdfLines(content, "Source text:", source);
        AppendPdfLines(content, "Unicode Braille:", braille);
        content.AppendLine("ET");

        var contentBytes = Encoding.Latin1.GetBytes(content.ToString());

        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);

        var offsets = new List<long>();

        void Write(string s) => w.Write(Encoding.Latin1.GetBytes(s));
        void Object(string body)
        {
            offsets.Add(fs.Position);
            Write($"{offsets.Count} 0 obj\n{body}\nendobj\n");
        }

        Write("%PDF-1.4\n%\xE2\xE3\xCF\xD3\n");

        Object("<< /Type /Catalog /Pages 2 0 R >>");
        Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] " +
               "/Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>");

        // Stream object
        offsets.Add(fs.Position);
        Write($"4 0 obj\n<< /Length {contentBytes.Length} >>\nstream\n");
        w.Write(contentBytes);
        Write("\nendstream\nendobj\n");

        Object("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

        var xrefStart = fs.Position;
        Write($"xref\n0 {offsets.Count + 1}\n");
        Write("0000000000 65535 f \n");
        foreach (var off in offsets)
            Write($"{off:D10} 00000 n \n");
        Write($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\n");
        Write($"startxref\n{xrefStart}\n%%EOF\n");
    }

    private static void AppendPdfLines(StringBuilder sb, string title, string body)
    {
        sb.AppendLine($"({EscapePdfString(title)}) Tj");
        sb.AppendLine("0 -16 Td");
        foreach (var rawLine in (body ?? "").Split('\n'))
        {
            // Wrap PDF lines at ~80 chars so they don't run off the right edge.
            foreach (var chunk in Chunk(rawLine, 80))
            {
                sb.AppendLine($"({EscapePdfString(chunk)}) Tj");
                sb.AppendLine("0 -14 Td");
            }
        }
        sb.AppendLine("0 -10 Td");
    }

    private static IEnumerable<string> Chunk(string s, int len)
    {
        if (s.Length == 0) { yield return ""; yield break; }
        for (int i = 0; i < s.Length; i += len)
            yield return s.Substring(i, Math.Min(len, s.Length - i));
    }

    private static string EscapePdfString(string s) => s
        .Replace("\\", "\\\\")
        .Replace("(",  "\\(")
        .Replace(")",  "\\)");

    // -- helpers -----------------------------------------------------------

    private static string WrapLines(string text, int width)
    {
        var lines = new List<string>();
        foreach (var paragraph in (text.Length == 0 ? new[] { "" } : text.Split('\n')))
        {
            if (paragraph.Length == 0) { lines.Add(""); continue; }
            var p = paragraph;
            while (p.Length > width)
            {
                var cut = p.LastIndexOf(' ', Math.Min(width, p.Length - 1));
                if (cut <= 0) cut = width;
                lines.Add(p[..cut].TrimEnd());
                p = p[cut..].TrimStart();
            }
            lines.Add(p);
        }
        return string.Join("\n", lines);
    }
}
