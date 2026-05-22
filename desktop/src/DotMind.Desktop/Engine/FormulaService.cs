// Math + chemistry formula detection. Port of backend formula_service.py.

using System.Text;
using System.Text.RegularExpressions;

namespace DotMind.Desktop.Engine;

public sealed record FormulaHit(string Raw, string Normalised, string Kind);
public sealed record FormulaAnalysis(IReadOnlyList<FormulaHit> Hits, bool HasMath)
{
    public string SuggestedTable => HasMath ? "math" : "";
}

public sealed class FormulaService
{
    private static readonly Regex ElementToken = new(
        @"\b(?:H|He|Li|Be|B|C|N|O|F|Ne|Na|Mg|Al|Si|P|S|Cl|Ar|K|Ca|Fe|Cu|Zn|Ag|Au|Hg)" +
        @"(?:[₀-₉0-9]+|[A-Z][a-z]?[₀-₉0-9]+)+",
        RegexOptions.Compiled);

    private static readonly Regex MathToken = new(
        @"(?:[a-zA-Z]\s*=\s*[^=\n]{1,40})" +                       // E=mc^2, F=ma
        @"|(?:\\(?:int|sum|frac|sqrt|alpha|beta|gamma|theta|pi|infty)\b[^\s]*)" +
        @"|(?:[∫∑√πθαβγ≈≠≤≥≡→⇒±·×])" +
        @"|(?:[A-Za-z0-9_]+\^[A-Za-z0-9{}_\-+]+)" +                // x^2, e^{i\pi}
        @"|(?:\d+\s*/\s*\d+)",                                      // simple fractions
        RegexOptions.Compiled);

    private static readonly Dictionary<char, char> SuperscriptMap = BuildMap(
        "⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻⁼⁽⁾ⁿⁱ",
        "0123456789+-=()ni");

    private static readonly Dictionary<char, char> SubscriptMap = BuildMap(
        "₀₁₂₃₄₅₆₇₈₉₊₋₌₍₎ₐₑᵢₒᵤ",
        "0123456789+-=()aeiou");

    private static Dictionary<char, char> BuildMap(string from, string to)
    {
        var m = new Dictionary<char, char>(from.Length);
        for (int i = 0; i < from.Length; i++) m[from[i]] = to[i];
        return m;
    }

    private static string Normalise(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (SuperscriptMap.TryGetValue(ch, out var s)) sb.Append(s);
            else if (SubscriptMap.TryGetValue(ch, out var b)) sb.Append(b);
            else sb.Append(ch);
        }
        return sb.ToString();
    }

    public FormulaAnalysis Analyse(string text)
    {
        var hits = new List<FormulaHit>();
        foreach (Match m in ElementToken.Matches(text))
            hits.Add(new FormulaHit(m.Value, Normalise(m.Value), "chemistry"));
        foreach (Match m in MathToken.Matches(text))
            hits.Add(new FormulaHit(m.Value, Normalise(m.Value), "math"));
        var hasMath = hits.Any(h => h.Kind == "math") || text.Contains('∫') || text.Contains('∑');
        return new FormulaAnalysis(hits, hasMath);
    }

    public string PrepareForBraille(string text) => Normalise(text);
}
