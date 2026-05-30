// The heart of the embossing pipeline: turns a stream of BRF ASCII braille
// (one char per cell, ' ' = blank cell, '\n' = line break, '\f' = hard page
// break) into a fully imposed BRF byte stream the embosser can consume.
//
// Pure, IO-free, deterministic — every branch is unit-tested. Geometry is in
// cells (width) and lines (height). Pipeline:
//
//   BRF text ──▶ word-wrap + paginate to A4 content pages
//            ──▶ number pages, apply page range, optional banner
//            ──▶ decorate (top/bottom margin, binding margin, page number)
//            ──▶ impose per format (A4 / A3 side-by-side / booklet signatures)
//            ──▶ join rows with CR/LF, separate pages with form-feed (0x0C)
//            ──▶ repeat for N copies
//
// Booklet imposition is saddle-stitch: a signature of S folded A3 sheets holds
// 4·S A4 pages; sheet s (1=outer) shows [P-2(s-1) | 2s-1] on the front and
// [2s | P-2s+1] on the back. The book is a run of signatures; the last is
// padded with blank pages to a full signature. Page numbers always reflect the
// logical reading order, so a reader of the folded booklet sees 1,2,3,…

using System.Text;

namespace DotMind.Desktop.Engine.Emboss;

public static class EmbosserFormatter
{
    private const char FormFeed = '\f';
    private const string NewLine = "\r\n";

    // A logical A4 page plus its reading-order number (null = blank padding).
    private readonly record struct Leaf(string[] Grid, int? Number);

    /// <summary>Full pipeline: BRF text + options → ready-to-send BRF bytes.</summary>
    public static byte[] Format(string brf, EmbossOptions opts, string? documentTitle = null)
    {
        var sides = BuildSides(brf, opts, documentTitle);
        var sb = new StringBuilder();
        var copies = Math.Max(1, opts.Copies);
        for (var c = 0; c < copies; c++)
        {
            foreach (var side in sides)
            {
                foreach (var row in side) sb.Append(row).Append(NewLine);
                sb.Append(FormFeed);
            }
        }
        // BRF is 7-bit ASCII; any stray non-ASCII degrades to '?' (embosser-safe).
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    /// <summary>
    /// One copy's worth of physical pages/sides, each a grid of equal-width rows.
    /// Exposed for tests so imposition order can be asserted directly.
    /// </summary>
    public static IReadOnlyList<string[]> BuildSides(string brf, EmbossOptions opts, string? documentTitle = null)
    {
        var contentPages = Paginate(brf, opts);

        var leaves = new List<Leaf>(contentPages.Count);
        for (var i = 0; i < contentPages.Count; i++)
            leaves.Add(new Leaf(contentPages[i], i + 1));

        // Page range keeps leaves whose reading-order number is selected.
        if (opts.Pages is { Count: > 0 })
        {
            var wanted = new HashSet<int>(opts.Pages);
            leaves = leaves.Where(l => l.Number is int n && wanted.Contains(n)).ToList();
        }

        var sides = new List<string[]>();
        if (opts.BannerPage)
            sides.Add(BuildBannerSide(opts, documentTitle, leaves.Count));

        switch (opts.Format)
        {
            case EmbossFormat.A4Simplex:
            case EmbossFormat.A4Duplex:
                for (var i = 0; i < leaves.Count; i++)
                {
                    // Binding alternates so punch holes line up on duplex: front
                    // (even index) binds left, back (odd index) binds right.
                    var bindLeft = opts.Format == EmbossFormat.A4Simplex || (i % 2 == 0);
                    sides.Add(DecorateA4(leaves[i].Grid, opts, opts.BindingMargin, bindLeft,
                        PageNoFor(opts, leaves[i].Number)));
                }
                break;

            case EmbossFormat.A3Duplex:
                AddA3Sides(sides, SequentialPairs(leaves, opts), opts);
                break;

            case EmbossFormat.Booklet:
                AddA3Sides(sides, BookletPairs(leaves, opts), opts);
                break;
        }
        return sides;
    }

    /// <summary>BRF text → list of A4 content pages (CellsPerLine × LinesPerPage grids).</summary>
    public static IReadOnlyList<string[]> Paginate(string brf, EmbossOptions opts)
    {
        var cells = Math.Max(1, opts.CellsPerLine);
        var linesPerPage = Math.Max(1, opts.LinesPerPage);

        var pages = new List<string[]>();
        var current = new List<string>();

        void Flush()
        {
            if (current.Count == 0) return;
            pages.Add(MakeContentPage(current, cells, linesPerPage));
            current.Clear();
        }

        // '\f' is a hard page break; sections between them never share a page.
        var sections = (brf ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split(FormFeed);
        foreach (var section in sections)
        {
            foreach (var srcLine in section.Split('\n'))
            {
                foreach (var wrapped in WrapLine(srcLine, cells))
                {
                    current.Add(wrapped);
                    if (current.Count == linesPerPage) Flush();
                }
            }
            Flush(); // form-feed boundary forces a new page
        }
        Flush();
        return pages;
    }

    // -- wrapping / page building -------------------------------------------

    private static IEnumerable<string> WrapLine(string line, int cells)
    {
        if (line.Length <= cells) { yield return line; yield break; }

        var words = line.Split(' ');
        var sb = new StringBuilder();
        foreach (var word in words)
        {
            var w = word;
            if (w.Length > cells)
            {
                if (sb.Length > 0) { yield return sb.ToString(); sb.Clear(); }
                while (w.Length > cells) { yield return w[..cells]; w = w[cells..]; }
                sb.Append(w);
                continue;
            }
            if (sb.Length == 0) sb.Append(w);
            else if (sb.Length + 1 + w.Length <= cells) sb.Append(' ').Append(w);
            else { yield return sb.ToString(); sb.Clear(); sb.Append(w); }
        }
        yield return sb.ToString();
    }

    private static string[] MakeContentPage(List<string> lines, int cells, int linesPerPage)
    {
        var page = new string[linesPerPage];
        for (var i = 0; i < linesPerPage; i++)
            page[i] = Fit(i < lines.Count ? lines[i] : "", cells);
        return page;
    }

    private static string[] BlankContentPage(EmbossOptions opts) =>
        MakeContentPage(new(), Math.Max(1, opts.CellsPerLine), Math.Max(1, opts.LinesPerPage));

    // -- decoration (margins, binding, page number) -------------------------

    private static string[] DecorateA4(
        string[] content, EmbossOptions opts, int bindingMargin, bool bindingOnLeft, string? pageNo)
    {
        var cells = Math.Max(1, opts.CellsPerLine);
        var topMargin = opts.TopMargin;
        if (pageNo is not null && topMargin == 0) topMargin = 1; // reserve a header row

        var bind = Math.Max(0, bindingMargin);
        var width = cells + bind;
        var height = topMargin + opts.LinesPerPage + Math.Max(0, opts.BottomMargin);
        var leftPad = bindingOnLeft ? bind : 0;

        var grid = new char[height][];
        for (var r = 0; r < height; r++)
        {
            grid[r] = new char[width];
            Array.Fill(grid[r], ' ');
        }

        for (var r = 0; r < opts.LinesPerPage && r < content.Length; r++)
        {
            var src = content[r];
            for (var c = 0; c < cells && c < src.Length; c++)
                grid[topMargin + r][leftPad + c] = src[c];
        }

        if (pageNo is not null)
        {
            // Top-right of the content area, on the reserved header row.
            var headerRow = topMargin - 1;
            var rightEdge = leftPad + cells;
            var start = rightEdge - pageNo.Length;
            for (var k = 0; k < pageNo.Length && start + k >= 0 && start + k < width; k++)
                grid[headerRow][start + k] = pageNo[k];
        }

        return ToRows(grid);
    }

    // -- imposition ----------------------------------------------------------

    /// <summary>Sequential A4 page pairs (1|2),(3|4)…; pads to an even count.</summary>
    private static List<(Leaf Left, Leaf Right)> SequentialPairs(List<Leaf> leaves, EmbossOptions opts)
    {
        var padded = PadTo(leaves, RoundUp(leaves.Count, 2), opts);
        var pairs = new List<(Leaf, Leaf)>();
        for (var i = 0; i < padded.Count; i += 2)
            pairs.Add((padded[i], padded[i + 1]));
        return pairs;
    }

    /// <summary>
    /// Saddle-stitch booklet imposition. Splits the book into signatures of
    /// 4·S pages and lays each out so the folded, nested sheets read in order.
    /// </summary>
    private static List<(Leaf Left, Leaf Right)> BookletPairs(List<Leaf> leaves, EmbossOptions opts)
    {
        var s = Math.Max(1, opts.SheetsPerSignature);
        var perSig = 4 * s;
        var padded = PadTo(leaves, RoundUp(leaves.Count, perSig), opts);

        var pairs = new List<(Leaf, Leaf)>();
        for (var sigStart = 0; sigStart < padded.Count; sigStart += perSig)
        {
            Leaf P(int oneBased) => padded[sigStart + oneBased - 1]; // 1-based within signature
            for (var sheet = 1; sheet <= s; sheet++)
            {
                pairs.Add((P(perSig - 2 * (sheet - 1)), P(2 * sheet - 1))); // front
                pairs.Add((P(2 * sheet), P(perSig - 2 * sheet + 1)));       // back
            }
        }
        return pairs;
    }

    private static void AddA3Sides(List<string[]> sides, List<(Leaf Left, Leaf Right)> pairs, EmbossOptions opts)
    {
        // In a folded A3 sheet the binding is the centre fold, so there is no
        // per-page binding margin — the centre gutter provides the spine space.
        var gutter = Math.Max(0, opts.CenterGutter);
        foreach (var (left, right) in pairs)
        {
            var l = DecorateA4(left.Grid, opts, bindingMargin: 0, bindingOnLeft: true, PageNoFor(opts, left.Number));
            var r = DecorateA4(right.Grid, opts, bindingMargin: 0, bindingOnLeft: true, PageNoFor(opts, right.Number));
            sides.Add(JoinSideBySide(l, r, gutter));
        }
    }

    private static string[] JoinSideBySide(string[] left, string[] right, int gutter)
    {
        var height = Math.Max(left.Length, right.Length);
        var lw = left.Length > 0 ? left[0].Length : 0;
        var rw = right.Length > 0 ? right[0].Length : 0;
        var pad = new string(' ', gutter);
        var rows = new string[height];
        for (var r = 0; r < height; r++)
        {
            var l = r < left.Length ? left[r] : new string(' ', lw);
            var rr = r < right.Length ? right[r] : new string(' ', rw);
            rows[r] = l + pad + rr;
        }
        return rows;
    }

    // -- banner --------------------------------------------------------------

    private static string[] BuildBannerSide(EmbossOptions opts, string? title, int pageCount)
    {
        var cells = Math.Max(1, opts.CellsPerLine);
        var lines = new List<string>
        {
            Fit("dotmind", cells),
            "",
            Fit(BrfText(title ?? "braille document"), cells),
            "",
            Fit("pages " + BrfNumber(pageCount), cells),
        };
        var content = MakeContentPage(lines, cells, opts.LinesPerPage);
        var page = DecorateA4(content, opts, bindingMargin: 0, bindingOnLeft: true, pageNo: null);

        // Match the physical width of the body so the embosser paging is uniform.
        if (opts.Format is EmbossFormat.A3Duplex or EmbossFormat.Booklet)
        {
            var blank = DecorateA4(BlankContentPage(opts), opts, bindingMargin: 0, bindingOnLeft: true, pageNo: null);
            return JoinSideBySide(page, blank, Math.Max(0, opts.CenterGutter));
        }
        return page;
    }

    // -- helpers -------------------------------------------------------------

    private static string? PageNoFor(EmbossOptions opts, int? number) =>
        opts.PrintPageNumbers && number is int n ? BrfNumber(n) : null;

    /// <summary>Braille-ASCII number: '#' sign then digits as a–i,j (1–9,0).</summary>
    private static string BrfNumber(int n)
    {
        var sb = new StringBuilder("#");
        foreach (var d in n.ToString())
            sb.Append(d == '0' ? 'j' : (char)('a' + (d - '1')));
        return sb.ToString();
    }

    /// <summary>Lowercase ASCII letters/digits/spaces; digits get a number sign.</summary>
    private static string BrfText(string s)
    {
        var sb = new StringBuilder();
        var inNumber = false;
        foreach (var ch in s.ToLowerInvariant())
        {
            if (ch is >= 'a' and <= 'z') { sb.Append(ch); inNumber = false; }
            else if (ch is >= '0' and <= '9')
            {
                if (!inNumber) { sb.Append('#'); inNumber = true; }
                sb.Append(ch == '0' ? 'j' : (char)('a' + (ch - '1')));
            }
            else { sb.Append(' '); inNumber = false; }
        }
        return sb.ToString();
    }

    private static List<Leaf> PadTo(List<Leaf> leaves, int target, EmbossOptions opts)
    {
        var result = new List<Leaf>(leaves);
        var blank = new Leaf(BlankContentPage(opts), null);
        while (result.Count < target) result.Add(blank);
        return result;
    }

    private static int RoundUp(int n, int multiple) =>
        n <= 0 ? multiple : ((n + multiple - 1) / multiple) * multiple;

    private static string Fit(string s, int width) =>
        s.Length == width ? s : (s.Length > width ? s[..width] : s.PadRight(width));

    private static string[] ToRows(char[][] grid)
    {
        var rows = new string[grid.Length];
        for (var r = 0; r < grid.Length; r++) rows[r] = new string(grid[r]);
        return rows;
    }
}
