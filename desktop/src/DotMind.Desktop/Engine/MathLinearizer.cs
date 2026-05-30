// Turns a LaTeX formula into a linear Unicode math string that a braille math
// table (liblouis en-ueb-math.ctb / ru-math.ctb) — or the C# fallback engine —
// can translate cell by cell.
//
// Why this exists: the layout model stores formulas as LaTeX (the vision model
// emits it), but a braille table expects linear math *notation*, not backslash
// commands and braces. Feeding "\frac{1}{2}" straight into a table produces
// garbage (a literal backslash, the letters "frac", braces). This pass rewrites
// the structural LaTeX — \frac, ^, _, \sqrt, Greek letters, operators — into the
// linear Unicode form those tables understand: "1/2", "x^2", "√(x)", "α", "×".
//
// Scope: NOT full Nemeth/Marburg spatial braille (liblouis' math tables own the
// final cell mapping). This only normalises the *input* so the table sees sane
// notation. Unknown commands degrade gracefully — a braced argument is inlined
// (\text{kg} → kg), a bare command is dropped.

using System.Text;

namespace DotMind.Desktop.Engine;

public static class MathLinearizer
{
    // \command → Unicode symbol (or kept word for functions). Names are matched
    // whole (letters run), so \le and \leq never collide.
    private static readonly Dictionary<string, string> Symbols = new()
    {
        // Greek — lowercase
        ["alpha"] = "α", ["beta"] = "β", ["gamma"] = "γ", ["delta"] = "δ",
        ["epsilon"] = "ε", ["zeta"] = "ζ", ["eta"] = "η", ["theta"] = "θ",
        ["iota"] = "ι", ["kappa"] = "κ", ["lambda"] = "λ", ["mu"] = "μ",
        ["nu"] = "ν", ["xi"] = "ξ", ["pi"] = "π", ["rho"] = "ρ",
        ["sigma"] = "σ", ["tau"] = "τ", ["phi"] = "φ", ["chi"] = "χ",
        ["psi"] = "ψ", ["omega"] = "ω",
        // Greek — uppercase
        ["Gamma"] = "Γ", ["Delta"] = "Δ", ["Theta"] = "Θ", ["Lambda"] = "Λ",
        ["Xi"] = "Ξ", ["Pi"] = "Π", ["Sigma"] = "Σ", ["Phi"] = "Φ",
        ["Psi"] = "Ψ", ["Omega"] = "Ω",
        // Operators and relations
        ["times"] = "×", ["cdot"] = "·", ["div"] = "÷", ["pm"] = "±", ["mp"] = "∓",
        ["leq"] = "≤", ["le"] = "≤", ["geq"] = "≥", ["ge"] = "≥",
        ["neq"] = "≠", ["ne"] = "≠", ["approx"] = "≈", ["equiv"] = "≡",
        ["sim"] = "∼", ["propto"] = "∝", ["infty"] = "∞", ["partial"] = "∂",
        ["nabla"] = "∇", ["sum"] = "Σ", ["prod"] = "∏", ["int"] = "∫",
        ["oint"] = "∮", ["angle"] = "∠", ["circ"] = "∘", ["degree"] = "°",
        ["to"] = "→", ["rightarrow"] = "→", ["leftarrow"] = "←",
        ["Rightarrow"] = "⇒", ["Leftarrow"] = "⇐", ["leftrightarrow"] = "↔",
        ["in"] = "∈", ["notin"] = "∉", ["subset"] = "⊂", ["supset"] = "⊃",
        ["cup"] = "∪", ["cap"] = "∩", ["emptyset"] = "∅",
        ["forall"] = "∀", ["exists"] = "∃", ["land"] = "∧", ["lor"] = "∨",
        ["neg"] = "¬", ["cdots"] = "⋯", ["ldots"] = "…", ["dots"] = "…",
        // Functions — kept as words (a math table renders them letter by letter)
        ["sin"] = "sin", ["cos"] = "cos", ["tan"] = "tan", ["cot"] = "cot",
        ["sec"] = "sec", ["csc"] = "csc", ["log"] = "log", ["ln"] = "ln",
        ["lim"] = "lim", ["exp"] = "exp", ["min"] = "min", ["max"] = "max",
        ["det"] = "det", ["dim"] = "dim", ["arg"] = "arg",
    };

    /// <summary>
    /// Convert a LaTeX formula to linear Unicode math notation. Returns "" for
    /// null/blank input.
    /// </summary>
    public static string Linearize(string? latex)
    {
        if (string.IsNullOrWhiteSpace(latex)) return "";
        var s = StripDelimiters(latex.Trim());
        var sb = new StringBuilder(s.Length);
        int pos = 0;
        ParseInto(sb, s, ref pos, stopAtBrace: false);
        return Cleanup(sb.ToString());
    }

    private static string StripDelimiters(string s)
    {
        // Drop math-mode wrappers so they don't leak into the output.
        s = s.Replace("$$", "").Replace("$", "")
             .Replace("\\(", "").Replace("\\)", "")
             .Replace("\\[", "").Replace("\\]", "");
        return s;
    }

    private static void ParseInto(StringBuilder sb, string s, ref int pos, bool stopAtBrace)
    {
        while (pos < s.Length)
        {
            char c = s[pos];
            switch (c)
            {
                case '}':
                    pos++;
                    if (stopAtBrace) return; // consume the closing brace and stop
                    continue;               // stray close brace — drop it
                case '{':
                    pos++;
                    ParseInto(sb, s, ref pos, stopAtBrace: true); // inline; braces vanish
                    continue;
                case '\\':
                    pos++;
                    ParseCommand(sb, s, ref pos);
                    continue;
                case '^':
                    pos++;
                    AppendScript(sb, '^', ReadGroup(s, ref pos));
                    continue;
                case '_':
                    pos++;
                    AppendScript(sb, '_', ReadGroup(s, ref pos));
                    continue;
                default:
                    sb.Append(c);
                    pos++;
                    continue;
            }
        }
    }

    private static void AppendScript(StringBuilder sb, char marker, string group)
    {
        sb.Append(marker);
        sb.Append(group.Length <= 1 ? group : "(" + group + ")");
    }

    private static void ParseCommand(StringBuilder sb, string s, ref int pos)
    {
        if (pos >= s.Length) return;

        char c = s[pos];
        if (!char.IsLetter(c))
        {
            // Control symbol: \, \; \! → space; \{ \} → literal brace; \\ → space;
            // any other escaped char (\% \& \#) is kept verbatim.
            pos++;
            switch (c)
            {
                case ',': case ';': case ':': case '!': case ' ': case '\\':
                    sb.Append(' '); break;
                case '{': sb.Append('{'); break;
                case '}': sb.Append('}'); break;
                default: sb.Append(c); break;
            }
            return;
        }

        int start = pos;
        while (pos < s.Length && char.IsLetter(s[pos])) pos++;
        string name = s[start..pos];

        switch (name)
        {
            case "frac":
            case "dfrac":
            case "tfrac":
            {
                var num = ReadGroup(s, ref pos);
                var den = ReadGroup(s, ref pos);
                sb.Append(Wrap(num)).Append('/').Append(Wrap(den));
                return;
            }
            case "sqrt":
            {
                string? index = null;
                if (pos < s.Length && s[pos] == '[')
                    index = ReadOptionalIndex(s, ref pos);
                var radicand = ReadGroup(s, ref pos);
                if (index is null)
                    sb.Append('√').Append('(').Append(radicand).Append(')');
                else
                    sb.Append("root(").Append(index).Append(")(").Append(radicand).Append(')');
                return;
            }
            default:
                if (Symbols.TryGetValue(name, out var sym))
                {
                    sb.Append(sym);
                }
                else if (pos < s.Length && s[pos] == '{')
                {
                    // Unknown wrapper command (\text, \mathbb, \mathrm…): keep
                    // its content, drop the command.
                    sb.Append(ReadGroup(s, ref pos));
                }
                // else: bare unknown command — drop it entirely.
                return;
        }
    }

    /// <summary>
    /// Read the next group: a braced {…} (linearised, braces removed), a single
    /// \command, or a single character.
    /// </summary>
    private static string ReadGroup(string s, ref int pos)
    {
        if (pos >= s.Length) return "";
        if (s[pos] == '{')
        {
            pos++;
            var t = new StringBuilder();
            ParseInto(t, s, ref pos, stopAtBrace: true);
            return t.ToString();
        }
        if (s[pos] == '\\')
        {
            pos++;
            var t = new StringBuilder();
            ParseCommand(t, s, ref pos);
            return t.ToString();
        }
        return s[pos++].ToString();
    }

    private static string ReadOptionalIndex(string s, ref int pos)
    {
        // pos is at '['. Capture up to the matching ']' and linearise it.
        pos++; // consume '['
        int start = pos;
        while (pos < s.Length && s[pos] != ']') pos++;
        var raw = s[start..pos];
        if (pos < s.Length) pos++; // consume ']'
        return Linearize(raw);
    }

    private static string Wrap(string s)
    {
        if (s.Length <= 1) return s;
        if (IsFullyWrapped(s)) return s;
        return "(" + s + ")";
    }

    private static bool IsFullyWrapped(string s)
    {
        if (s.Length < 2 || s[0] != '(' || s[^1] != ')') return false;
        int depth = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '(') depth++;
            else if (s[i] == ')')
            {
                depth--;
                if (depth == 0 && i != s.Length - 1) return false; // closed early
            }
        }
        return depth == 0;
    }

    private static string Cleanup(string s)
    {
        var sb = new StringBuilder(s.Length);
        bool prevSpace = false;
        foreach (var c in s)
        {
            bool isSpace = c == ' ';
            if (isSpace && prevSpace) continue; // collapse runs of spaces
            sb.Append(c);
            prevSpace = isSpace;
        }
        return sb.ToString().Trim();
    }
}
