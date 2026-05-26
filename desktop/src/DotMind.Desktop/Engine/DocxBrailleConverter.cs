// Lokal (AI'siz) DOCX → DOCX brayl unicode konverteri.
//
// Maqsad: foydalanuvchi yuklagan Word hujjatining shaklini saqlab qolib,
// ichidagi har bir matn run'ini Brayl Unicode (U+2800..U+28FF) belgilariga
// almashtirish. Hech qanday AI chaqiruvi yo'q — bu butunlay lokal, internet
// bo'lmasa ham ishlaydi.
//
// SAQLANADI:
//   • Paragraflar va tartibi (<w:p>)
//   • Sarlavhalar (Heading1/2/3 va <w:pStyle>)
//   • Jadvallar (<w:tbl>, <w:tr>, <w:tc>) — to'liq tuzilma
//   • Matn tekisligi (<w:jc> — left/right/center/both)
//   • Footnote / endnote referenslar va ularning matnlari
//   • Header/footer matnlari
//   • Ro'yxat tuzilmasi (<w:numPr>)
//   • Page break, line break
//
// OLIB TASHLANADI:
//   • Shrift va o'lcham (<w:rFonts>, <w:sz>, <w:szCs>) — brayl shrifti
//     bilan almashtiriladi (Consolas — braille glyflarni to'g'ri ko'rsatadi)
//   • Rang (<w:color>, <w:highlight>, <w:shd>)
//   • Qalin / kursiv / tagchiziq / o'chirilgan (<w:b>, <w:i>, <w:u>, <w:strike>)
//   • Tasvirlar (<w:drawing>, <w:pict>)
//   • Verticalga ko'tarish/tushirish (<w:vertAlign>)
//
// Yondashuv: docx fayl bu .zip arxiv. word/document.xml, word/footnotes.xml,
// word/endnotes.xml, word/headerN.xml, word/footerN.xml fayllarining har birini
// XDocument'da ochib, <w:t> matn elementlari ichidagi matnni tarjima qilib,
// <w:rPr> ichidagi bezak elementlarini olib tashlaymiz. Boshqa fayllar
// (styles.xml, numbering.xml, _rels va h.k.) o'zgartirilmaydi — ular tuzilmani
// ushlab turadi.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using DotMind.Desktop.Engine.Liblouis;

namespace DotMind.Desktop.Engine;

public sealed class DocxBrailleConverter
{
    private static readonly XNamespace W =
        "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    // <w:rPr> ichida olib tashlanadigan bezak elementlari. Brayl matnga rang/qalin/
    // shrift hech qanday foyda bermaydi — faqat ko'zgi uchun joy oladi.
    private static readonly HashSet<string> DecorativeRunProps = new(StringComparer.Ordinal)
    {
        "b", "bCs",                       // qalin
        "i", "iCs",                       // kursiv
        "u",                              // tagchiziq
        "strike", "dstrike",              // o'chirilgan
        "color", "highlight", "shd",      // rang
        "sz", "szCs",                     // o'lcham
        "rFonts",                         // shrift (o'zimiznikiga almashtiramiz)
        "vertAlign",                      // superscript / subscript
        "emboss", "imprint", "shadow", "outline",
        "caps", "smallCaps",
        "spacing", "kern", "position",
        "lang",
    };

    // word/ ichida ishlov beriladigan xml fayllar. document.xml majburiy;
    // qolganlari mavjud bo'lsa.
    private static readonly string[] InterestingPrefixes =
    {
        "word/document.xml",
        "word/footnotes.xml",
        "word/endnotes.xml",
        // headerN.xml, footerN.xml — alohida tekshiruv pastda.
    };

    private readonly LiblouisService _liblouis;

    public DocxBrailleConverter(LiblouisService liblouis)
    {
        _liblouis = liblouis;
    }

    /// <summary>
    /// Kiruvchi <paramref name="inputDocxPath"/> faylini o'qib, brayl unicode
    /// belgili yangi docxni <paramref name="outputDocxPath"/>'ga yozadi.
    /// </summary>
    public void Convert(string inputDocxPath, string outputDocxPath,
                        string language = "uz-latn", int grade = 1)
    {
        // ZIP arxivni xotirada ochib, har keraksiz fayl uchun XDocument'ni
        // qayta yozamiz, qolganini bayt-baytlik nusxalaymiz.
        var inputBytes = File.ReadAllBytes(inputDocxPath);
        using var outFs = File.Create(outputDocxPath);
        using var outZip = new ZipArchive(outFs, ZipArchiveMode.Create, leaveOpen: false);

        using var inStream = new MemoryStream(inputBytes);
        using var inZip = new ZipArchive(inStream, ZipArchiveMode.Read);

        foreach (var entry in inZip.Entries)
        {
            if (ShouldRewrite(entry.FullName))
            {
                using var rs = entry.Open();
                var xdoc = XDocument.Load(rs);
                TransformDocument(xdoc, language, grade);
                WriteXmlEntry(outZip, entry.FullName, xdoc);
            }
            else
            {
                CopyEntry(inZip, outZip, entry);
            }
        }
    }

    /// <summary>
    /// Convenience overload returning the result as a byte[] (foydali test va
    /// in-memory ish uchun).
    /// </summary>
    public byte[] Convert(byte[] inputDocxBytes, string language = "uz-latn", int grade = 1)
    {
        using var outMs = new MemoryStream();
        using (var outZip = new ZipArchive(outMs, ZipArchiveMode.Create, leaveOpen: true))
        using (var inStream = new MemoryStream(inputDocxBytes))
        using (var inZip = new ZipArchive(inStream, ZipArchiveMode.Read))
        {
            foreach (var entry in inZip.Entries)
            {
                if (ShouldRewrite(entry.FullName))
                {
                    using var rs = entry.Open();
                    var xdoc = XDocument.Load(rs);
                    TransformDocument(xdoc, language, grade);
                    WriteXmlEntry(outZip, entry.FullName, xdoc);
                }
                else
                {
                    CopyEntry(inZip, outZip, entry);
                }
            }
        }
        return outMs.ToArray();
    }

    private static bool ShouldRewrite(string entryName)
    {
        if (Array.IndexOf(InterestingPrefixes, entryName) >= 0) return true;
        if (entryName.StartsWith("word/header", StringComparison.Ordinal)
            && entryName.EndsWith(".xml", StringComparison.Ordinal)) return true;
        if (entryName.StartsWith("word/footer", StringComparison.Ordinal)
            && entryName.EndsWith(".xml", StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>
    /// XML'da uchta o'zgartirish: (a) har <w:t> matnini brayl unicode'ga;
    /// (b) <w:rPr> ichidagi bezak teglarini olib tashlash; (c) <w:drawing> va
    /// <w:pict> elementlarini butunlay yo'q qilish.
    /// </summary>
    private void TransformDocument(XDocument doc, string language, int grade)
    {
        if (doc.Root is null) return;

        // (c) Tasvirlarni olib tashlaymiz — ularning butun ota run/paragrafini
        // emas, faqat drawing/pict elementining o'zini.
        foreach (var drawing in doc.Descendants(W + "drawing").ToList()) drawing.Remove();
        foreach (var pict    in doc.Descendants(W + "pict").ToList())    pict.Remove();

        // (b) <w:rPr> bezak teglarini olib tashlaymiz va brayl shriftini joylab
        // qo'yamiz. Default — Consolas (Windows'da har doim mavjud, brayl
        // glyflarni qiynalmay chiqaradi).
        foreach (var rPr in doc.Descendants(W + "rPr").ToList())
        {
            foreach (var child in rPr.Elements().ToList())
            {
                if (DecorativeRunProps.Contains(child.Name.LocalName))
                {
                    child.Remove();
                }
            }
            // Brayl shrifti — element o'rniga oson topish uchun yangidan
            // qo'shamiz, hatto rPr bo'sh bo'lib qolgan bo'lsa ham.
            rPr.Add(new XElement(W + "rFonts",
                new XAttribute(W + "ascii",  "Consolas"),
                new XAttribute(W + "hAnsi",  "Consolas"),
                new XAttribute(W + "cs",     "Consolas")));
        }

        // (a) Matnni tarjima qilamiz. <w:t> matni bizning yagona o'zgartirish
        // nuqtamiz — body, jadval, footnote, header/footer hammasi bir xil
        // <w:t> elementlaridan iborat.
        foreach (var t in doc.Descendants(W + "t"))
        {
            var original = t.Value;
            if (string.IsNullOrEmpty(original)) continue;
            var translated = _liblouis.Translate(original, language, grade).Unicode;
            t.Value = translated;
            // xml:space="preserve" — agar matnda probel oxiri / boshida bo'lsa
            // yo'qolmasin (XML standart bo'yicha probellar siqib tashlanadi).
            if (HasLeadingOrTrailingSpace(translated))
            {
                t.SetAttributeValue(XNamespace.Xml + "space", "preserve");
            }
        }
    }

    private static bool HasLeadingOrTrailingSpace(string s) =>
        s.Length > 0 && (char.IsWhiteSpace(s[0]) || char.IsWhiteSpace(s[^1]));

    private static void WriteXmlEntry(ZipArchive zip, string entryName, XDocument doc)
    {
        var outEntry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        using var stream = outEntry.Open();
        using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        // XDocument.Save XML deklaratsiyasini standart bilan yozadi.
        doc.Save(writer, SaveOptions.DisableFormatting);
    }

    private static void CopyEntry(ZipArchive inZip, ZipArchive outZip, ZipArchiveEntry entry)
    {
        var outEntry = outZip.CreateEntry(entry.FullName, CompressionLevel.Optimal);
        using var src = entry.Open();
        using var dst = outEntry.Open();
        src.CopyTo(dst);
    }
}
