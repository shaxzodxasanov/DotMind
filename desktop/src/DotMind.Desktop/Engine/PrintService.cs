// Send a BRF / text file to a Windows printer.
//
// Most braille embossers (Index, Braillo, Enabling Technologies) install
// as text-mode printers and accept raw ASCII braille verbatim — the BRF
// file we already produce. We use System.Drawing.Printing.PrintDocument
// with a printer dialog so the user picks the correct embosser per print.
//
// For non-text printers we fall back to a monospace render that the user
// can inspect on paper, but that path is informational only; nothing
// embosses without an actual braille printer at the other end.

using System.Drawing.Printing;
using System.Runtime.Versioning;

namespace DotMind.Desktop.Engine;

[SupportedOSPlatform("windows")]
public sealed class PrintService
{
    /// <summary>
    /// Show the Windows printer dialog and stream the given BRF/text file to
    /// the chosen printer. Returns the chosen printer name, or null when the
    /// user cancelled.
    /// </summary>
    public string? PrintBrfFile(string brfPath, IWin32Window? owner = null)
    {
        if (!File.Exists(brfPath))
            throw new FileNotFoundException("BRF file not found", brfPath);

        var doc = new PrintDocument { DocumentName = Path.GetFileName(brfPath) };
        // Read the whole file up front and page through it with a persistent
        // index. The old StreamReader-in-the-handler approach lost one line at
        // every page boundary: the while-condition read the next line, but when
        // the page was full it returned without drawing it, so that line never
        // made it onto paper. A dropped braille line on an embosser is a silent
        // data-loss bug, so we keep the line until it is actually rendered.
        var lines = File.ReadAllLines(brfPath);
        int next = 0;

        doc.PrintPage += (_, e) =>
        {
            using var font = new Font("Consolas", 10f);
            var brush = System.Drawing.Brushes.Black;
            var g = e.Graphics!;
            var margin = e.MarginBounds;
            float y = margin.Top;
            float lineH = font.GetHeight(g);
            while (next < lines.Length)
            {
                // Break only after at least one line on this page — otherwise a
                // line taller than the page would loop forever.
                if (y + lineH > margin.Bottom && y > margin.Top)
                {
                    e.HasMorePages = true;
                    return;
                }
                g.DrawString(lines[next], font, brush, margin.Left, y);
                next++;
                y += lineH;
            }
            e.HasMorePages = false;
        };

        using var dlg = new PrintDialog { Document = doc, UseEXDialog = true };
        var result = owner is null ? dlg.ShowDialog() : dlg.ShowDialog(owner);
        if (result != DialogResult.OK) return null;

        doc.Print();
        return dlg.PrinterSettings.PrinterName;
    }
}
