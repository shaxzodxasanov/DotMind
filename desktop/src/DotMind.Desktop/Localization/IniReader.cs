// Minimal INI parser for the language files.
//
// Format:
//   ; comment
//   # comment
//   [section]
//   key=value with \n for newline and \\ for backslash
//
// We split each line on the FIRST '=' so values may contain '=' verbatim.
// Comment markers are only honoured at the start of a line (after leading
// whitespace) — '#' inside a value is treated literally. Unicode BOM at the
// start of the file is stripped; LF / CRLF are both accepted.

namespace DotMind.Desktop.Localization;

public static class IniReader
{
    public sealed class IniFile
    {
        public string Path { get; }
        public Dictionary<string, Dictionary<string, string>> Sections { get; }
            = new(StringComparer.OrdinalIgnoreCase);

        public IniFile(string path) { Path = path; }

        public string? Get(string section, string key)
        {
            if (Sections.TryGetValue(section, out var s) && s.TryGetValue(key, out var v))
                return v;
            return null;
        }
    }

    public static IniFile Parse(string path)
    {
        var ini = new IniFile(path);
        var lines = File.ReadAllLines(path);
        string current = "";
        foreach (var rawLine in lines)
        {
            var line = rawLine.TrimStart('﻿').TrimEnd();
            var trimmed = line.TrimStart();
            if (trimmed.Length == 0) continue;
            if (trimmed[0] == ';' || trimmed[0] == '#') continue;
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                current = trimmed.Substring(1, trimmed.Length - 2).Trim();
                if (!ini.Sections.ContainsKey(current))
                    ini.Sections[current] = new(StringComparer.Ordinal);
                continue;
            }

            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line.Substring(0, eq).Trim();
            var value = Unescape(line.Substring(eq + 1));
            if (!ini.Sections.TryGetValue(current, out var dict))
            {
                dict = new(StringComparer.Ordinal);
                ini.Sections[current] = dict;
            }
            dict[key] = value;
        }
        return ini;
    }

    /// <summary>
    /// Convert escape sequences: <c>\n</c> → newline, <c>\t</c> → tab,
    /// <c>\\</c> → backslash, <c>\;</c> / <c>\#</c> → literal punctuation.
    /// Unknown sequences pass through unchanged.
    /// </summary>
    private static string Unescape(string s)
    {
        if (s.IndexOf('\\') < 0) return s;
        var sb = new System.Text.StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c != '\\' || i + 1 >= s.Length) { sb.Append(c); continue; }
            var next = s[++i];
            switch (next)
            {
                case 'n': sb.Append('\n'); break;
                case 'r': sb.Append('\r'); break;
                case 't': sb.Append('\t'); break;
                case '\\': sb.Append('\\'); break;
                case ';': sb.Append(';'); break;
                case '#': sb.Append('#'); break;
                case '=': sb.Append('='); break;
                default: sb.Append('\\').Append(next); break;
            }
        }
        return sb.ToString();
    }
}
