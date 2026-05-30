// Verifies the LaTeX → linear Unicode math pass that feeds the braille math
// table. Each case is a textbook-shaped formula; we assert the linear notation
// a braille table can read, not the final braille cells.

using DotMind.Desktop.Engine;
using Xunit;

namespace DotMind.Tests.Engine;

public sealed class MathLinearizerTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    // Fractions
    [InlineData(@"\frac{1}{2}", "1/2")]
    [InlineData(@"\frac{a+b}{c}", "(a+b)/c")]
    [InlineData(@"\frac{\pi}{2}", "π/2")]
    // Powers and subscripts
    [InlineData("x^2", "x^2")]
    [InlineData("x^{n+1}", "x^(n+1)")]
    [InlineData("a_{i}", "a_i")]
    [InlineData("a_{i+1}", "a_(i+1)")]
    [InlineData("E = mc^2", "E = mc^2")]
    // Roots
    [InlineData(@"\sqrt{x}", "√(x)")]
    [InlineData(@"\sqrt{x+1}", "√(x+1)")]
    [InlineData(@"\sqrt[3]{x}", "root(3)(x)")]
    // Greek + operators
    [InlineData(@"\alpha + \beta", "α + β")]
    [InlineData(@"2 \times 3", "2 × 3")]
    [InlineData(@"x \leq y", "x ≤ y")]
    [InlineData(@"a \neq b", "a ≠ b")]
    // Math-mode delimiters are stripped
    [InlineData("$x^2$", "x^2")]
    [InlineData(@"\(a+b\)", "a+b")]
    // Unknown wrapper commands keep their content
    [InlineData(@"\text{kg}", "kg")]
    [InlineData(@"\mathbb{R}", "R")]
    // Sum with both scripts
    [InlineData(@"\sum_{i=1}^{n} i", "Σ_(i=1)^n i")]
    public void Linearizes(string? input, string expected)
    {
        Assert.Equal(expected, MathLinearizer.Linearize(input));
    }

    [Fact]
    public void Drops_Bare_Unknown_Command_But_Keeps_Rest()
    {
        // \displaystyle has no symbol and no braced arg → dropped; "x=1" stays.
        Assert.Equal("x=1", MathLinearizer.Linearize(@"\displaystyle x=1"));
    }

    [Fact]
    public void Nested_Fraction_Wraps_Correctly()
    {
        // 1 / (1 + 1/x)
        Assert.Equal("1/(1+1/x)", MathLinearizer.Linearize(@"\frac{1}{1+\frac{1}{x}}"));
    }

    [Fact]
    public void Produces_No_Backslashes_Or_Braces()
    {
        var result = MathLinearizer.Linearize(@"\frac{\alpha^2}{\sqrt{\beta}} \geq \gamma");
        Assert.DoesNotContain('\\', result);
        Assert.DoesNotContain('{', result);
        Assert.DoesNotContain('}', result);
    }
}
