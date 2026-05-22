// Pure-C# Braille translator. Port of backend/app/services/braille_service.py
// pure-Python fallback path — no native libraries required.
//
// Output is always Unicode Braille (U+2800..U+28FF). BRF (ASCII Braille) is
// derived from the Unicode form via a fixed dot-pattern table, matching the
// North American ASCII-Braille standard that BRF embossers expect.

using System.Globalization;
using System.Text;

namespace DotMind.Desktop.Engine;

public sealed record BrailleResult(string Unicode, string Brf, string TableUsed, int CellCount);

public sealed class BrailleService
{
    private const string DigitPrefix = "⠼";    // ⠼
    private const string CapIndicator = "⠠";   // ⠠

    private static readonly Dictionary<string, string> LatinMap = new()
    {
        ["a"] = "⠁", ["b"] = "⠃", ["c"] = "⠉", ["d"] = "⠙",
        ["e"] = "⠑", ["f"] = "⠋", ["g"] = "⠛", ["h"] = "⠓",
        ["i"] = "⠊", ["j"] = "⠚", ["k"] = "⠅", ["l"] = "⠇",
        ["m"] = "⠍", ["n"] = "⠝", ["o"] = "⠕", ["p"] = "⠏",
        ["q"] = "⠟", ["r"] = "⠗", ["s"] = "⠎", ["t"] = "⠞",
        ["u"] = "⠥", ["v"] = "⠧", ["w"] = "⠺", ["x"] = "⠭",
        ["y"] = "⠽", ["z"] = "⠵",
        // Uzbek-Latin digraphs
        ["oʻ"] = "⠧", ["gʻ"] = "⠻",
        ["sh"] = "⠩", ["ch"] = "⠡", ["ng"] = "⠬",
        ["ʼ"] = "⠄",
    };

    private static readonly Dictionary<string, string> CyrillicMap = new()
    {
        ["а"] = "⠁", ["б"] = "⠃", ["в"] = "⠺",
        ["г"] = "⠛", ["д"] = "⠙", ["е"] = "⠑",
        ["ё"] = "⠡", ["ж"] = "⠚", ["з"] = "⠵",
        ["и"] = "⠊", ["й"] = "⠽", ["к"] = "⠅",
        ["л"] = "⠇", ["м"] = "⠍", ["н"] = "⠝",
        ["о"] = "⠕", ["п"] = "⠏", ["р"] = "⠗",
        ["с"] = "⠎", ["т"] = "⠞", ["у"] = "⠥",
        ["ф"] = "⠋", ["х"] = "⠓", ["ц"] = "⠉",
        ["ч"] = "⠟", ["ш"] = "⠱", ["щ"] = "⠭",
        ["ъ"] = "⠷", ["ы"] = "⠮", ["ь"] = "⠾",
        ["э"] = "⠪", ["ю"] = "⠳", ["я"] = "⠫",
        // Uzbek-Cyrillic additions
        ["ў"] = "⠭", ["ғ"] = "⠻", ["қ"] = "⠶",
        ["ҳ"] = "⠓", ["ҷ"] = "⠌",
    };

    private static readonly Dictionary<char, string> Digits = new()
    {
        ['1'] = "⠁", ['2'] = "⠃", ['3'] = "⠉", ['4'] = "⠙",
        ['5'] = "⠑", ['6'] = "⠋", ['7'] = "⠛", ['8'] = "⠓",
        ['9'] = "⠊", ['0'] = "⠚",
    };

    private static readonly Dictionary<char, string> Punct = new()
    {
        [' '] = " ", ['\n'] = "\n", ['\t'] = "  ",
        ['.'] = "⠲", [','] = "⠂", [';'] = "⠆", [':'] = "⠒",
        ['?'] = "⠦", ['!'] = "⠖", ['\''] = "⠄", ['"'] = "⠐",
        ['-'] = "⠤", ['('] = "⠦", [')'] = "⠴",
        ['/'] = "⠌", ['*'] = "⠔", ['+'] = "⠖", ['='] = "⠶",
    };

    // BRF: standard North American ASCII Braille mapping (dot bits → char).
    private static readonly Dictionary<int, char> BrfFromDots = new()
    {
        [0x00] = ' ', [0x01] = 'a', [0x03] = 'b', [0x09] = 'c', [0x19] = 'd',
        [0x11] = 'e', [0x0B] = 'f', [0x1B] = 'g', [0x13] = 'h', [0x0A] = 'i',
        [0x1A] = 'j', [0x05] = 'k', [0x07] = 'l', [0x0D] = 'm', [0x1D] = 'n',
        [0x15] = 'o', [0x0F] = 'p', [0x1F] = 'q', [0x17] = 'r', [0x0E] = 's',
        [0x1E] = 't', [0x25] = 'u', [0x27] = 'v', [0x3A] = 'w', [0x2D] = 'x',
        [0x3D] = 'y', [0x35] = 'z',
        [0x32] = '.', [0x02] = ',', [0x06] = ';', [0x12] = ':', [0x26] = '?',
        [0x16] = '!', [0x04] = '\'', [0x10] = '"', [0x24] = '-', [0x20] = '_',
        [0x40] = '@', [0x2A] = '*', [0x36] = '=', [0x21] = '/', [0x29] = '(',
        [0x39] = ')', [0x3C] = '1', [0x3E] = '+',
    };

    public static readonly string[] SupportedLanguages =
        ["uz-latn", "uz-cyrl", "en-us-g1", "en-us-g2", "math"];

    public BrailleResult Translate(string text, string language = "uz-latn", int grade = 1)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new BrailleResult("", "", "(empty)", 0);

        var unicode = TranslateInternal(text, language);
        var brf = UnicodeBrailleToBrf(unicode);
        var cells = unicode.Count(c => c >= 0x2800 && c <= 0x28FF);
        var table = language switch
        {
            "uz-latn" => "uz-latn.utb (pure-C#)",
            "uz-cyrl" => "uz-cyrl.utb (pure-C#)",
            "en-us-g1" or "en-us-g2" => "en-us (pure-C#)",
            "math" => "nemeth (pure-C#)",
            _ => $"{language} (pure-C#)",
        };
        return new BrailleResult(unicode, brf, table, cells);
    }

    private static string TranslateInternal(string text, string language)
    {
        var map = language == "uz-cyrl" ? CyrillicMap : LatinMap;
        var sb = new StringBuilder(text.Length * 2);
        var inNumber = false;
        var i = 0;

        while (i < text.Length)
        {
            var ch = text[i];

            // Two-letter Uzbek-Latin digraphs (sh, ch, ng, oʻ, gʻ)
            if (language == "uz-latn" && i + 1 < text.Length)
            {
                var digraph = text.Substring(i, 2).ToLower(CultureInfo.InvariantCulture);
                if (LatinMap.TryGetValue(digraph, out var dval))
                {
                    sb.Append(dval);
                    i += 2;
                    inNumber = false;
                    continue;
                }
            }

            if (char.IsDigit(ch))
            {
                if (!inNumber)
                {
                    sb.Append(DigitPrefix);
                    inNumber = true;
                }
                sb.Append(Digits[ch]);
                i++;
                continue;
            }

            inNumber = false;

            if (char.IsLetter(ch))
            {
                if (char.IsUpper(ch))
                    sb.Append(CapIndicator);
                var key = ch.ToString().ToLower(CultureInfo.InvariantCulture);
                if (map.TryGetValue(key, out var val))
                    sb.Append(val);
                else
                    sb.Append('⠿'); // ⠿ unknown-cell sentinel
                i++;
                continue;
            }

            sb.Append(Punct.TryGetValue(ch, out var p) ? p : ch.ToString());
            i++;
        }

        return sb.ToString();
    }

    public static string UnicodeBrailleToBrf(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            var cp = (int)ch;
            if (cp >= 0x2800 && cp <= 0x28FF)
            {
                var dots = cp - 0x2800;
                sb.Append(BrfFromDots.TryGetValue(dots, out var c) ? c : '?');
            }
            else if (ch == '\n')
            {
                sb.Append('\n');
            }
            else
            {
                sb.Append(ch);
            }
        }
        return sb.ToString();
    }
}
