// Validates the embosser page-imposition engine. Every case builds pages from
// single-character markers (one line per page) so the imposition order can be
// read straight off the output grids: marker 'a' = page 1, 'b' = page 2, …
//
// Layout per side row (gutter = 2, cells = 10):
//   [ left 10 chars ][ 2 gutter ][ right 10 chars ]   → left marker at col 0,
//                                                        right marker at col 12.

using System.Text;
using DotMind.Desktop.Engine.Emboss;
using Xunit;

namespace DotMind.Tests.Engine;

public sealed class EmbosserFormatterTests
{
    private const int Cells = 10;
    private const int Lines = 1;
    private const int Gutter = 2;

    // One marker char per page (lines-per-page = 1).
    private static string Markers(int n) =>
        string.Join('\n', Enumerable.Range(0, n).Select(i => ((char)('a' + i)).ToString()));

    private static EmbossOptions Opts(EmbossFormat fmt, int sheets = 2, IReadOnlyList<int>? pages = null) => new(
        Format: fmt, Copies: 1, CellsPerLine: Cells, LinesPerPage: Lines,
        TopMargin: 0, BottomMargin: 0, BindingMargin: 0, CenterGutter: Gutter,
        SheetsPerSignature: sheets, Interpoint: true, BannerPage: false,
        PrintPageNumbers: false, Pages: pages);

    private static char Left(string[] side) => side[0][0];
    private static char Right(string[] side) => side[0][Cells + Gutter];

    // -- pagination ----------------------------------------------------------

    [Fact]
    public void Paginate_Wraps_Long_Lines_And_Fills_Pages()
    {
        var opts = Opts(EmbossFormat.A4Simplex) with { LinesPerPage = 2 };
        // 25 chars, cells=10 → 3 wrapped lines → 2 pages (2 lines + 1 line).
        var pages = EmbosserFormatter.Paginate(new string('x', 25), opts);

        Assert.Equal(2, pages.Count);
        Assert.All(pages, p => Assert.Equal(2, p.Length));         // LinesPerPage rows
        Assert.All(pages, p => Assert.All(p, row => Assert.Equal(10, row.Length))); // padded to cells
        Assert.Equal("xxxxxxxxxx", pages[0][0]);
    }

    [Fact]
    public void Paginate_FormFeed_Forces_New_Page()
    {
        var opts = Opts(EmbossFormat.A4Simplex) with { LinesPerPage = 5 };
        var pages = EmbosserFormatter.Paginate("a\fb", opts); // two sections
        Assert.Equal(2, pages.Count);
        Assert.Equal('a', pages[0][0][0]);
        Assert.Equal('b', pages[1][0][0]);
    }

    // -- A4 ------------------------------------------------------------------

    [Fact]
    public void A4Simplex_Emits_One_Side_Per_Page_In_Order()
    {
        var sides = EmbosserFormatter.BuildSides(Markers(3), Opts(EmbossFormat.A4Simplex));
        Assert.Equal(3, sides.Count);
        Assert.Equal('a', sides[0][0][0]);
        Assert.Equal('b', sides[1][0][0]);
        Assert.Equal('c', sides[2][0][0]);
    }

    [Fact]
    public void A4Duplex_Binding_Alternates_Left_Then_Right()
    {
        var opts = Opts(EmbossFormat.A4Duplex) with { BindingMargin = 3 };
        var sides = EmbosserFormatter.BuildSides(Markers(2), opts);

        // Front (page 1) binds left → 3 blank cells then marker.
        Assert.Equal("   a", sides[0][0][..4]);
        // Back (page 2) binds right → marker at col 0.
        Assert.Equal('b', sides[1][0][0]);
    }

    // -- A3 sequential -------------------------------------------------------

    [Fact]
    public void A3Duplex_Pairs_Pages_Sequentially()
    {
        var sides = EmbosserFormatter.BuildSides(Markers(4), Opts(EmbossFormat.A3Duplex));
        Assert.Equal(2, sides.Count);
        Assert.Equal(('a', 'b'), (Left(sides[0]), Right(sides[0])));
        Assert.Equal(('c', 'd'), (Left(sides[1]), Right(sides[1])));
    }

    [Fact]
    public void A3Duplex_Pads_Odd_Page_Count_With_Blank()
    {
        var sides = EmbosserFormatter.BuildSides(Markers(3), Opts(EmbossFormat.A3Duplex));
        Assert.Equal(2, sides.Count);
        Assert.Equal(('a', 'b'), (Left(sides[0]), Right(sides[0])));
        Assert.Equal('c', Left(sides[1]));
        Assert.Equal(' ', Right(sides[1])); // blank padding leaf
    }

    // -- booklet imposition --------------------------------------------------

    [Fact]
    public void Booklet_TwoSheet_Signature_Imposes_Saddle_Stitch_Order()
    {
        // 8 pages a..h, S=2 → [h|a],[b|g],[f|c],[d|e]
        var sides = EmbosserFormatter.BuildSides(Markers(8), Opts(EmbossFormat.Booklet, sheets: 2));
        Assert.Equal(4, sides.Count);
        Assert.Equal(('h', 'a'), (Left(sides[0]), Right(sides[0])));
        Assert.Equal(('b', 'g'), (Left(sides[1]), Right(sides[1])));
        Assert.Equal(('f', 'c'), (Left(sides[2]), Right(sides[2])));
        Assert.Equal(('d', 'e'), (Left(sides[3]), Right(sides[3])));
    }

    [Fact]
    public void Booklet_ThreeSheet_Signature_Imposes_12_Pages()
    {
        // 12 pages a..l, S=3 → [l|a],[b|k],[j|c],[d|i],[h|e],[f|g]
        var sides = EmbosserFormatter.BuildSides(Markers(12), Opts(EmbossFormat.Booklet, sheets: 3));
        Assert.Equal(6, sides.Count);
        Assert.Equal(('l', 'a'), (Left(sides[0]), Right(sides[0])));
        Assert.Equal(('b', 'k'), (Left(sides[1]), Right(sides[1])));
        Assert.Equal(('j', 'c'), (Left(sides[2]), Right(sides[2])));
        Assert.Equal(('d', 'i'), (Left(sides[3]), Right(sides[3])));
        Assert.Equal(('h', 'e'), (Left(sides[4]), Right(sides[4])));
        Assert.Equal(('f', 'g'), (Left(sides[5]), Right(sides[5])));
    }

    [Fact]
    public void Booklet_Splits_Into_Multiple_Signatures()
    {
        // 16 pages, S=2 (8 per signature) → 2 signatures → 8 sides.
        var sides = EmbosserFormatter.BuildSides(Markers(16), Opts(EmbossFormat.Booklet, sheets: 2));
        Assert.Equal(8, sides.Count);
        // First signature pages a..h, second i..p.
        Assert.Equal(('h', 'a'), (Left(sides[0]), Right(sides[0])));
        Assert.Equal(('p', 'i'), (Left(sides[4]), Right(sides[4]))); // 2nd sig outer sheet
    }

    [Fact]
    public void Booklet_Pads_Last_Signature_With_Blanks()
    {
        // 5 pages, S=2 → one signature of 8, 3 trailing blanks.
        var sides = EmbosserFormatter.BuildSides(Markers(5), Opts(EmbossFormat.Booklet, sheets: 2));
        Assert.Equal(4, sides.Count);
        // Pages a..e present; f,g,h are blank. Outer front = [page8(blank)|page1(a)].
        Assert.Equal((' ', 'a'), (Left(sides[0]), Right(sides[0])));
        Assert.Equal(('b', ' '), (Left(sides[1]), Right(sides[1]))); // [2|7-blank]
    }

    // -- page range / copies / numbering ------------------------------------

    [Fact]
    public void PageRange_Selects_Only_Requested_Pages()
    {
        var sides = EmbosserFormatter.BuildSides(Markers(5),
            Opts(EmbossFormat.A4Simplex, pages: new[] { 2, 4 }));
        Assert.Equal(2, sides.Count);
        Assert.Equal('b', sides[0][0][0]);
        Assert.Equal('d', sides[1][0][0]);
    }

    [Fact]
    public void Copies_Repeats_The_Whole_Stream()
    {
        var opts = Opts(EmbossFormat.A4Simplex) with { Copies = 3 };
        var bytes = EmbosserFormatter.Format(Markers(2), opts);
        var formFeeds = bytes.Count(b => b == 0x0C);
        Assert.Equal(6, formFeeds); // 2 pages × 3 copies
    }

    [Fact]
    public void Format_Uses_CRLF_And_FormFeed()
    {
        var bytes = EmbosserFormatter.Format(Markers(1), Opts(EmbossFormat.A4Simplex));
        var text = Encoding.ASCII.GetString(bytes);
        Assert.Contains("\r\n", text);
        Assert.EndsWith("\f", text);
    }

    [Fact]
    public void PrintPageNumbers_Writes_Braille_Number_In_Header()
    {
        var opts = Opts(EmbossFormat.A4Simplex) with { PrintPageNumbers = true };
        var sides = EmbosserFormatter.BuildSides(Markers(2), opts);

        // TopMargin was 0 → a header row is reserved; page 1 → "#a" top-right.
        var header = sides[0][0];
        Assert.EndsWith("#a", header.TrimEnd());
        // Second page → "#b".
        Assert.EndsWith("#b", sides[1][0].TrimEnd());
    }

    [Fact]
    public void TopAndBottom_Margins_Add_Blank_Rows()
    {
        var opts = Opts(EmbossFormat.A4Simplex) with { TopMargin = 2, BottomMargin = 1 };
        var sides = EmbosserFormatter.BuildSides(Markers(1), opts);
        var side = sides[0];
        Assert.Equal(4, side.Length);                  // 2 top + 1 content + 1 bottom
        Assert.Equal(' ', side[0][0]);                 // top margin blank
        Assert.Equal('a', side[2][0]);                 // content row
        Assert.Equal(' ', side[3][0]);                 // bottom margin blank
    }
}
