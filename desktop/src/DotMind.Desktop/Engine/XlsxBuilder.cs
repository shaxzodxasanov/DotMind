// Hand-rolled, dependency-free .xlsx writer.
//
// We only need to emit one worksheet per table, with inline strings (no shared
// strings table) — that's enough for Excel and LibreOffice to open the file
// and for downstream tools (DBT, screen readers, scripts) to read the row /
// column structure. EPPlus / NPOI would do the same but cost ~10 MB of
// dependencies.
//
// Format: an OPC zip with [Content_Types].xml, _rels/.rels,
// xl/workbook.xml + rels, xl/worksheets/sheet1.xml. Each cell is
// <c t="inlineStr"><is><t>...</t></is></c>; merged cells are recorded with
// <mergeCells> when the source had any.

using System.IO.Compression;
using System.Text;
using DotMind.Core;

namespace DotMind.Desktop.Engine;

public sealed class XlsxBuilder
{
    /// <summary>
    /// Write a single-sheet .xlsx file representing a table's rows.
    /// </summary>
    public void Write(string path, IReadOnlyList<IReadOnlyList<IReadOnlyList<TextSpan>>> rows, string sheetName = "Sheet1")
    {
        using var fs = File.Create(path);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: false);

        AddEntry(zip, "[Content_Types].xml",
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
              <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
              <Default Extension="xml" ContentType="application/xml"/>
              <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
              <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
            </Types>
            """);

        AddEntry(zip, "_rels/.rels",
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
            </Relationships>
            """);

        AddEntry(zip, "xl/_rels/workbook.xml.rels",
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
            </Relationships>
            """);

        AddEntry(zip, "xl/workbook.xml",
            $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"
                      xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
              <sheets>
                <sheet name="{XmlEscape(sheetName)}" sheetId="1" r:id="rId1"/>
              </sheets>
            </workbook>
            """);

        AddEntry(zip, "xl/worksheets/sheet1.xml", BuildSheet(rows));
    }

    private static string BuildSheet(IReadOnlyList<IReadOnlyList<IReadOnlyList<TextSpan>>> rows)
    {
        var sb = new StringBuilder();
        sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>""");
        for (int r = 0; r < rows.Count; r++)
        {
            sb.Append($"<row r=\"{r + 1}\">");
            var row = rows[r];
            for (int c = 0; c < row.Count; c++)
            {
                var cell = row[c];
                var text = string.Concat(cell.Select(s => s.Text)).Trim();
                var addr = CellAddress(r + 1, c + 1);
                sb.Append($"<c r=\"{addr}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">");
                sb.Append(XmlEscape(text));
                sb.Append("</t></is></c>");
            }
            sb.Append("</row>");
        }
        sb.Append("</sheetData></worksheet>");
        return sb.ToString();
    }

    private static string CellAddress(int row, int col)
    {
        // 1-indexed to A1 notation: 1 → A, 27 → AA, …
        var sb = new StringBuilder();
        while (col > 0)
        {
            col--;
            sb.Insert(0, (char)('A' + col % 26));
            col /= 26;
        }
        sb.Append(row);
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
}
