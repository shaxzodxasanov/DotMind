// Page-range parsing, interpoint hint, and braille-Unicode detection.

using DotMind.Desktop.Engine.Emboss;
using Xunit;

namespace DotMind.Tests.Engine;

public sealed class EmbossOptionsTests
{
    [Fact]
    public void PageRange_Parses_Mixed_Ranges_And_Singletons()
    {
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 7, 10, 11, 12 }, PageRange.Parse("1-5,7,10-12"));
    }

    [Fact]
    public void PageRange_Sorts_And_Dedupes()
    {
        Assert.Equal(new[] { 1, 2, 3 }, PageRange.Parse("3,1,2,2"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void PageRange_Empty_Means_All(string? input)
    {
        Assert.Null(PageRange.Parse(input));
    }

    [Theory]
    [InlineData("5-3")]   // reversed
    [InlineData("abc")]   // not a number
    [InlineData("0")]     // below 1
    [InlineData("1-")]    // missing end
    public void PageRange_Rejects_Malformed(string input)
    {
        Assert.Throws<FormatException>(() => PageRange.Parse(input));
    }

    [Theory]
    [InlineData(new[] { 1, 2, 3, 4, 5, 6, 7, 8 }, false)] // odd→even: fine
    [InlineData(new[] { 2, 3 }, true)]                    // starts even
    [InlineData(new[] { 1, 3 }, true)]                    // ends odd
    public void NeedsInterpointHint_Flags_Bad_Range_Boundaries(int[] pages, bool expected)
    {
        Assert.Equal(expected, PageRange.NeedsInterpointHint(pages));
    }

    [Fact]
    public void NeedsInterpointHint_Null_Is_False()
    {
        Assert.False(PageRange.NeedsInterpointHint(null));
    }

    [Theory]
    [InlineData("⠁⠃⠉", true)]   // braille cells
    [InlineData("hello", false)] // plain ASCII
    [InlineData("salom ⠁", true)] // mixed → still braille present
    public void IsBrailleUnicode_Detects_Cells(string text, bool expected)
    {
        Assert.Equal(expected, EmbosserService.IsBrailleUnicode(text));
    }
}
