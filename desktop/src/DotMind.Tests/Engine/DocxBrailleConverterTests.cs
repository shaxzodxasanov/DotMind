// Lokal DocxBrailleConverter testlari — sintetik DOCX qurib, brayl
// unicode'ga aylantirishni tasdiqlaymiz va bezakli teglar olib
// tashlanganini ko'ramiz.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using DotMind.Core;
using DotMind.Desktop.Engine;
using DotMind.Desktop.Engine.Liblouis;
using Xunit;

namespace DotMind.Tests.Engine;

public class DocxBrailleConverterTests
{
    private static readonly XNamespace W =
        "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    [Fact]
    public void Convert_Translates_Plain_Text_To_Braille()
    {
        var docxIn = BuildSyntheticDocx(
            paragraphs: new[] { "Salom" },
            headings: Array.Empty<string>());

        var conv = new DocxBrailleConverter(new LiblouisService());
        var docxOut = conv.Convert(docxIn, "uz-latn", 1);

        // <w:t> matni faqat brayl unicode'da bo'lishi shart.
        var docXml = ExtractDocumentXml(docxOut);
        var texts = docXml.Descendants(W + "t").Select(t => t.Value).ToArray();
        Assert.Single(texts);
        Assert.All(texts, txt =>
            Assert.True(txt.All(c => (c >= 0x2800 && c <= 0x28FF) || char.IsWhiteSpace(c)),
                $"\"{txt}\" tarkibida brayl bo'lmagan belgi bor"));
    }

    [Fact]
    public void Convert_Strips_Bold_Italic_Underline_Color_Size_FromRunProps()
    {
        var docxIn = BuildDecoratedDocx();
        var conv = new DocxBrailleConverter(new LiblouisService());
        var docxOut = conv.Convert(docxIn, "uz-latn", 1);

        var docXml = ExtractDocumentXml(docxOut);
        var rPrs = docXml.Descendants(W + "rPr").ToList();
        Assert.NotEmpty(rPrs);
        foreach (var rPr in rPrs)
        {
            Assert.False(rPr.Elements(W + "b").Any(),       "<w:b/> qolib ketgan");
            Assert.False(rPr.Elements(W + "i").Any(),       "<w:i/> qolib ketgan");
            Assert.False(rPr.Elements(W + "u").Any(),       "<w:u/> qolib ketgan");
            Assert.False(rPr.Elements(W + "color").Any(),   "<w:color/> qolib ketgan");
            Assert.False(rPr.Elements(W + "sz").Any(),      "<w:sz/> qolib ketgan");
            Assert.False(rPr.Elements(W + "highlight").Any(),"<w:highlight/> qolib ketgan");
            // Yangi shrift qo'yilgan — Consolas
            var rFonts = rPr.Element(W + "rFonts");
            Assert.NotNull(rFonts);
            Assert.Equal("Consolas", (string?)rFonts!.Attribute(W + "ascii"));
        }
    }

    [Fact]
    public void Convert_Removes_Drawing_Elements()
    {
        var docxIn = BuildDocxWithDrawing();
        var conv = new DocxBrailleConverter(new LiblouisService());
        var docxOut = conv.Convert(docxIn, "uz-latn", 1);

        var docXml = ExtractDocumentXml(docxOut);
        Assert.Empty(docXml.Descendants(W + "drawing"));
    }

    [Fact]
    public void Convert_Preserves_Paragraph_Style_And_Alignment()
    {
        var docxIn = BuildHeadingAndAlignedDocx();
        var conv = new DocxBrailleConverter(new LiblouisService());
        var docxOut = conv.Convert(docxIn, "uz-latn", 1);

        var docXml = ExtractDocumentXml(docxOut);
        // Heading1 style va center alignment qoladi.
        var paras = docXml.Descendants(W + "p").ToList();
        Assert.Contains(paras, p =>
            p.Descendants(W + "pStyle").Any(s => (string?)s.Attribute(W + "val") == "Heading1"));
        Assert.Contains(paras, p =>
            p.Descendants(W + "jc").Any(j => (string?)j.Attribute(W + "val") == "center"));
    }

    // -- Sintetik DOCX qurish ---------------------------------------------

    /// <summary>Hand-rolled minimal DOCX zip with given paragraphs/headings.</summary>
    private static byte[] BuildSyntheticDocx(string[] paragraphs, string[] headings)
    {
        var body = new StringBuilder();
        foreach (var h in headings)
            body.Append($"""<w:p><w:pPr><w:pStyle w:val="Heading1"/></w:pPr><w:r><w:t>{XmlEscape(h)}</w:t></w:r></w:p>""");
        foreach (var p in paragraphs)
            body.Append($"""<w:p><w:r><w:t>{XmlEscape(p)}</w:t></w:r></w:p>""");
        return BuildDocxFromBodyXml(body.ToString());
    }

    private static byte[] BuildDecoratedDocx()
    {
        // Bitta paragraf — <w:rPr> ichida bold/italic/underline/color/size/highlight.
        var body =
            """<w:p><w:r><w:rPr>"""
            + """<w:b/><w:i/><w:u w:val="single"/>"""
            + """<w:color w:val="FF0000"/><w:sz w:val="32"/>"""
            + """<w:rFonts w:ascii="Arial" w:hAnsi="Arial"/>"""
            + """<w:highlight w:val="yellow"/>"""
            + """</w:rPr><w:t>Salom</w:t></w:r></w:p>""";
        return BuildDocxFromBodyXml(body);
    }

    private static byte[] BuildDocxWithDrawing()
    {
        // Bitta paragraf bilan inline drawing (rasm placeholder).
        var body =
            "<w:p><w:r>"
            + "<w:drawing>"
            + "<wp:inline xmlns:wp=\"http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing\"><wp:extent cx=\"100\" cy=\"100\"/></wp:inline>"
            + "</w:drawing>"
            + "</w:r></w:p>"
            + "<w:p><w:r><w:t>matn</w:t></w:r></w:p>";
        return BuildDocxFromBodyXml(body);
    }

    private static byte[] BuildHeadingAndAlignedDocx()
    {
        var body =
            """<w:p><w:pPr><w:pStyle w:val="Heading1"/></w:pPr><w:r><w:t>Bob 1</w:t></w:r></w:p>"""
          + """<w:p><w:pPr><w:jc w:val="center"/></w:pPr><w:r><w:t>oddiy</w:t></w:r></w:p>""";
        return BuildDocxFromBodyXml(body);
    }

    private static byte[] BuildDocxFromBodyXml(string bodyInner)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            AddEntry(zip, "[Content_Types].xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
                + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
                + "<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>"
                + "</Types>");
            AddEntry(zip, "_rels/.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
                + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/>"
                + "</Relationships>");
            AddEntry(zip, "word/document.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
                + "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">"
                + "<w:body>" + bodyInner + "</w:body></w:document>");
        }
        return ms.ToArray();
    }

    private static void AddEntry(ZipArchive zip, string name, string content)
    {
        var e = zip.CreateEntry(name);
        using var s = e.Open();
        var bytes = Encoding.UTF8.GetBytes(content);
        s.Write(bytes, 0, bytes.Length);
    }

    private static XDocument ExtractDocumentXml(byte[] docxBytes)
    {
        using var ms = new MemoryStream(docxBytes);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
        var entry = zip.GetEntry("word/document.xml")
            ?? throw new InvalidOperationException("word/document.xml topilmadi.");
        using var stream = entry.Open();
        return XDocument.Load(stream);
    }

    private static string XmlEscape(string s) =>
        s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
