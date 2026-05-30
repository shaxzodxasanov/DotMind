// Orchestrates the embossing pipeline end to end: load a braille source, format
// it for the chosen embosser/layout, then either stream it raw to the queue or
// save the formatted .brf file.
//
// Sources:
//   .brf / .txt (ASCII BRF)        → used as-is
//   .brl / .txt with U+2800 cells  → UnicodeBrailleToBrf
//   .docx already in braille Unicode → DocxReader → flatten → UnicodeBrailleToBrf
//
// A .docx that is NOT yet braille throws EmbossSourceException so the UI can
// tell the user to translate it first (the "Brayl Unicode DOCX" button).

using System.Text;
using DotMind.Core;
using DotMind.Desktop.Engine.Liblouis;

namespace DotMind.Desktop.Engine.Emboss;

/// <summary>Thrown when a source can't be embossed as-is (e.g. a plain-text DOCX).</summary>
public sealed class EmbossSourceException : Exception
{
    /// <summary>Localization key the dialog shows.</summary>
    public string MessageKey { get; }
    public EmbossSourceException(string messageKey) : base(messageKey) => MessageKey = messageKey;
}

public sealed record EmbossSource(string Brf, string? Title);

public sealed class EmbosserService
{
    private readonly DocxReader _docx = new();

    private const string DocxMime = ".docx";

    /// <summary>True if the text contains any braille cell (U+2800..U+28FF).</summary>
    public static bool IsBrailleUnicode(string text) =>
        text.Any(c => c is >= '⠀' and <= '⣿');

    /// <summary>
    /// Load a file and return its BRF ASCII content (ready for the formatter).
    /// Throws <see cref="EmbossSourceException"/> for a non-braille DOCX.
    /// </summary>
    public EmbossSource Load(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();

        if (ext == DocxMime)
        {
            var layout = _docx.Read(path);
            var text = FlattenToText(layout);
            if (!IsBrailleUnicode(text))
                throw new EmbossSourceException("emboss.error.docx_not_braille");
            return new EmbossSource(BrailleService.UnicodeBrailleToBrf(text), layout.Title);
        }

        var raw = File.ReadAllText(path);
        var brf = IsBrailleUnicode(raw) ? BrailleService.UnicodeBrailleToBrf(raw) : raw;
        return new EmbossSource(brf, Path.GetFileNameWithoutExtension(path));
    }

    /// <summary>Format BRF text into an imposed, ready-to-send BRF byte stream.</summary>
    public byte[] Format(string brf, EmbossOptions opts, string? title) =>
        EmbosserFormatter.Format(brf, opts, title);

    /// <summary>Stream formatted BRF straight to the named printer queue (RAW).</summary>
    public void Emboss(string printerName, byte[] data) =>
        RawPrinterHelper.SendBytes(printerName, data);

    /// <summary>Write the formatted BRF stream to a file for later embossing.</summary>
    public void SaveBrf(string path, byte[] data) => File.WriteAllBytes(path, data);

    // -- helpers -------------------------------------------------------------

    /// <summary>Flatten a layout's blocks into plain lines, preserving order.</summary>
    private static string FlattenToText(LayoutDocument layout)
    {
        var sb = new StringBuilder();
        foreach (var block in layout.Blocks)
        {
            if (block.TableRows is { } rows)
            {
                foreach (var row in rows)
                {
                    var cells = row.Select(cell => string.Concat(cell.Select(s => s.Text)));
                    sb.AppendLine(string.Join("  ", cells));
                }
            }
            else
            {
                sb.AppendLine(string.Concat(block.Spans.Select(s => s.Text)));
            }
        }
        return sb.ToString();
    }
}
