// Emboss job configuration + page-range parsing.
//
// EmbossOptions is the value object the EmbossDialog fills in and the
// EmbosserFormatter consumes. All geometry is in braille cells (width) and
// lines (height); CellsPerLine / LinesPerPage are the *usable* content area
// (DBT convention: they exclude the binding and top margins, which are added
// on top).

namespace DotMind.Desktop.Engine.Emboss;

public enum EmbossFormat
{
    /// <summary>One logical page per physical sheet side, single-sided.</summary>
    A4Simplex,
    /// <summary>One logical page per side; the embosser interpoints front/back.</summary>
    A4Duplex,
    /// <summary>Two A4 pages side by side per A3 side, sequential order.</summary>
    A3Duplex,
    /// <summary>Saddle-stitch signatures: 2–3 folded A3 sheets make an A4 booklet.</summary>
    Booklet,
}

public sealed record EmbossOptions(
    EmbossFormat Format,
    int Copies,
    int CellsPerLine,
    int LinesPerPage,
    int TopMargin,
    int BottomMargin,
    int BindingMargin,
    int CenterGutter,
    int SheetsPerSignature,
    bool Interpoint,
    bool BannerPage,
    bool PrintPageNumbers,
    IReadOnlyList<int>? Pages)
{
    /// <summary>Sensible defaults seeded from an embosser preset.</summary>
    public static EmbossOptions Default(EmbosserModel model) => new(
        Format: EmbossFormat.A4Duplex,
        Copies: 1,
        CellsPerLine: model.DefaultCellsPerLine,
        LinesPerPage: model.DefaultLinesPerPage,
        TopMargin: 0,
        BottomMargin: 0,
        BindingMargin: 0,
        CenterGutter: 4,
        SheetsPerSignature: 2,
        Interpoint: model.Interpoint,
        BannerPage: false,
        PrintPageNumbers: false,
        Pages: null);
}

public static class PageRange
{
    /// <summary>
    /// Parse a DBT-style page range like "1-5,7,10-15" into a sorted, distinct
    /// list of 1-based page numbers. Empty / null input means "all pages" and
    /// returns null. Throws <see cref="FormatException"/> on malformed input.
    /// </summary>
    public static IReadOnlyList<int>? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        var pages = new SortedSet<int>();
        foreach (var rawPart in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var dash = rawPart.IndexOf('-');
            if (dash < 0)
            {
                pages.Add(ParseOne(rawPart));
                continue;
            }

            var lo = ParseOne(rawPart[..dash].Trim());
            var hi = ParseOne(rawPart[(dash + 1)..].Trim());
            if (hi < lo)
                throw new FormatException($"Teskari oraliq: '{rawPart}' ({lo} > {hi}).");
            for (var p = lo; p <= hi; p++) pages.Add(p);
        }
        return pages.Count == 0 ? null : pages.ToArray();
    }

    private static int ParseOne(string s)
    {
        if (!int.TryParse(s, out var n) || n < 1)
            throw new FormatException($"Yaroqsiz sahifa raqami: '{s}'. 1 dan katta butun son kerak.");
        return n;
    }

    /// <summary>
    /// On interpoint (duplex / booklet) the front side carries the odd page and
    /// the back the even page, so a partial range should start odd and end even
    /// to avoid an orphaned blank back. Returns a warning key, or null when fine.
    /// </summary>
    public static bool NeedsInterpointHint(IReadOnlyList<int>? pages)
    {
        if (pages is null || pages.Count == 0) return false;
        var first = pages[0];
        var last = pages[^1];
        return (first % 2 == 0) || (last % 2 == 1);
    }
}
