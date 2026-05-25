// Disk-driven i18n lookup.
//
// At startup Program.cs calls Strings.Load(languagesDir) which scans
// "<exe-dir>/languages/*.ini". Each file has the shape:
//
//   [meta]
//   code=uz
//   display=O'zbek
//
//   [strings]
//   app.title=DotMind — Brayl yordamchi
//   ...
//
// Adding a new language is a matter of dropping a new .ini file into that
// folder; Settings → Umumiy → "Interfeys tili" enumerates whatever Strings
// found at startup and lets the user pick.
//
// Lookup falls back to "uz" first, then to any available language, then to
// the raw key (so a missing string is loud but doesn't crash the page).
//
// The class is **not** thread-safe by design: load happens once on the UI
// thread at startup, SetFromCode runs on UI events, and T(key) is read-only
// thereafter.

namespace DotMind.Desktop.Localization;

public static class Strings
{
    private static readonly Dictionary<string, LanguageEntry> _languages = new(StringComparer.OrdinalIgnoreCase);
    private static string _currentCode = "uz";

    public static string CurrentCode => _currentCode;

    public static IReadOnlyList<(string Code, string Display)> Available =>
        _languages
            .Select(kv => (kv.Key, kv.Value.Display))
            .OrderBy(t => t.Item1, StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static string T(string key)
    {
        if (_languages.TryGetValue(_currentCode, out var current) && current.Strings.TryGetValue(key, out var v))
            return v;
        // Fallback: explicit "uz" first (the source language for this app),
        // then any other language we have, finally the raw key.
        if (_languages.TryGetValue("uz", out var uz) && uz.Strings.TryGetValue(key, out var uzv))
            return uzv;
        foreach (var lang in _languages.Values)
            if (lang.Strings.TryGetValue(key, out var any)) return any;
        return key;
    }

    public static void SetFromCode(string? code)
    {
        var normalized = (code ?? "uz").Trim().ToLowerInvariant();
        if (_languages.ContainsKey(normalized))
        {
            _currentCode = normalized;
            return;
        }
        // Unknown code — pick the first available language (alphabetical) or
        // leave it as the existing value if we have nothing.
        if (_languages.Count > 0)
            _currentCode = _languages.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).First();
    }

    /// <summary>
    /// Discover and load every <c>*.ini</c> file under <paramref name="languagesDir"/>.
    /// Throws <see cref="InvalidOperationException"/> when the folder is
    /// missing or contains no valid language files — the app refuses to start
    /// in that state so the user sees a clear error instead of an English
    /// fallback or raw keys.
    /// </summary>
    public static void Load(string languagesDir)
    {
        _languages.Clear();
        if (!Directory.Exists(languagesDir))
            throw new InvalidOperationException(
                $"languages/ papkasi topilmadi: {languagesDir}. Ilova bilan keladigan .ini fayllarni tiklang.");

        foreach (var path in Directory.GetFiles(languagesDir, "*.ini"))
        {
            try
            {
                var ini = IniReader.Parse(path);
                var code = ini.Get("meta", "code")?.Trim().ToLowerInvariant();
                var display = ini.Get("meta", "display")?.Trim();
                if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(display)) continue;
                if (!ini.Sections.TryGetValue("strings", out var strings)) continue;
                _languages[code] = new LanguageEntry(display, new Dictionary<string, string>(strings, StringComparer.Ordinal));
            }
            catch
            {
                // Skip malformed files rather than abort the whole startup —
                // a syntax bug in one file shouldn't take down every language.
            }
        }
        if (_languages.Count == 0)
            throw new InvalidOperationException(
                $"languages/ papkasida ishlatib bo'ladigan .ini topilmadi: {languagesDir}.");
    }

    /// <summary>Test-only: clear all loaded languages. Pair with <see cref="Load"/>.</summary>
    internal static void ResetForTests() => _languages.Clear();

    /// <summary>Test-only: inject a language without touching disk.</summary>
    internal static void RegisterForTests(string code, string display, IDictionary<string, string> strings)
    {
        _languages[code] = new LanguageEntry(display, new Dictionary<string, string>(strings, StringComparer.Ordinal));
    }

    private sealed record LanguageEntry(string Display, Dictionary<string, string> Strings);
}
