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
        using var reader = new StreamReader(brfPath);

        doc.PrintPage += (_, e) =>
        {
            using var font = new Font("Consolas", 10f);
            var brush = System.Drawing.Brushes.Black;
            var margin = e.MarginBounds;
            float y = margin.Top;
            float lineH = font.GetHeight(e.Graphics!);
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                if (y + lineH > margin.Bottom)
                {
                    e.HasMorePages = true;
                    return;
                }
                e.Graphics.DrawString(line, font, brush, margin.Left, y);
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
