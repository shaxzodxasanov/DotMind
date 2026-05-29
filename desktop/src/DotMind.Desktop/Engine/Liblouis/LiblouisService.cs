// High-level Braille engine. Wraps native liblouis when its DLL + tables are
// available; otherwise transparently falls back to the in-process C# engine
// (BrailleService) so the app remains usable on machines where the user has
// not yet pointed Settings at a liblouis install.
//
// Language → table-list mapping (per project decision: letters come from UZ
// tables, everything else — math, punctuation, formulas — is sourced from the
// Russian tables):
//   uz-latn G1  →  uz-latn-g1.utb       (built locally; includes ru-litbrl.uti for non-letter cells)
//   uz-cyrl     →  uz-cyrl.utb          (built locally; includes ru-litbrl.uti)
//   en-us-g1    →  en-us-g1.ctb         (ships with liblouis)
//   en-us-g2    →  en-us-g2.ctb         (ships with liblouis)
//   math        →  ru-math.ctb          (Russian math, used for all formula cells)

using System.Text;

namespace DotMind.Desktop.Engine.Liblouis;

public sealed record BrailleTranslation(
    string Unicode,
    string Brf,
    string TableUsed,
    int CellCount,
    bool UsedLiblouis);

public sealed class LiblouisService
{
    private readonly BrailleService _fallback = new();
    private bool _configured;
    private string? _libraryDir;
    private string? _tablesDir;
    private string? _version;

    public bool IsAvailable => _version is not null;
    public string? Version => _version;
    public string? TablesDir => _tablesDir;

    /// <summary>
    /// Point the service at a liblouis install. <paramref name="root"/> should
    /// contain liblouis.dll (or be a folder where Windows can resolve it) and a
    /// "tables" subfolder. Safe to call repeatedly — re-probes on each call.
    /// </summary>
    public void Configure(string? root)
    {
        _version = null;
        _libraryDir = null;
        _tablesDir = null;
        _configured = false;

        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            return;

        var libDir = FindFirst(root, "liblouis.dll", "liblouis-19.dll", "liblouis-20.dll");
        var tablesDir = FindTablesDir(root);
        if (libDir is null || tablesDir is null)
            return;

        try
        {
            LiblouisNative.Configure(libDir, tablesDir);
            _version = LiblouisNative.GetVersion();
            _libraryDir = libDir;
            _tablesDir = tablesDir;
            _configured = true;
        }
        catch
        {
            // Configuration failed — fallback will be used.
            _version = null;
        }
    }

    public BrailleTranslation Translate(string text, string language = "uz-latn", int grade = 1)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new BrailleTranslation("", "", "(empty)", 0, false);

        if (_configured)
        {
            var table = ResolveTable(language, grade);
            try
            {
                var unicode = LiblouisNative.Translate(table, text);
                var brf = BrailleService.UnicodeBrailleToBrf(unicode);
                var cells = CountCells(unicode);
                return new BrailleTranslation(unicode, brf, $"{table} (liblouis {_version})", cells, true);
            }
            catch (Exception)
            {
                // Per-call failure (bad table file, etc.) — fall through to C#.
            }
        }

        var fb = _fallback.Translate(text, language, grade);
        return new BrailleTranslation(fb.Unicode, fb.Brf, fb.TableUsed, fb.CellCount, false);
    }

    public string BackTranslate(string braille, string language = "uz-latn", int grade = 1)
    {
        if (!_configured) return braille; // No reliable C# back-translator.
        try
        {
            return LiblouisNative.BackTranslate(ResolveTable(language, grade), braille);
        }
        catch
        {
            return braille;
        }
    }

    public static readonly string[] SupportedLanguages =
        ["uz-latn", "uz-cyrl", "en-us-g1", "en-us-g2", "math"];

    /// <summary>
    /// SettingsPage dropdown'i shu ro'yxatdan to'ldiriladi. <c>Display</c> —
    /// foydalanuvchiga ko'rinadigan matn (lokalga moslab tarjima qilinmagan
    /// — bularning aksariyati til kodlari va daraja raqamlari).
    /// Yangi <c>.utb</c> / <c>.ctb</c> qo'shilsa, shu yerga 1 qator
    /// qo'shilsa kifoya — UI o'z-o'zidan yangilanadi.
    /// </summary>
    public static readonly IReadOnlyList<(string Code, int Grade, string Display)> AvailableTables = new[]
    {
        ("uz-latn",  1, "O'zbek (Lotin) — 1-daraja"),
        ("uz-cyrl",  1, "O'zbek (Kirill) — 1-daraja"),
        ("en-us-g1", 1, "Inglizcha — 1-daraja"),
        ("en-us-g2", 2, "Inglizcha — 2-daraja (qisqartmali)"),
        ("math",     1, "Matematika"),
    };

    /// <summary>
    /// Ilova bilan keladigan jadvallar papkasi — <c>&lt;exe&gt;/braille-tables</c>.
    /// .csproj fayllarni shu nom ostida nusxalaydi (qarang: <c>DotMind.Desktop.csproj</c>).
    /// </summary>
    public static string BundledTablesDir { get; } =
        Path.Combine(AppContext.BaseDirectory, "braille-tables");

    /// <summary>
    /// Curated 5 ta jadval (foydalanuvchiga tanish nomlar bilan) + topilgan
    /// barcha <c>*.utb</c>/<c>*.ctb</c> fayllar. Curated yuqorida, qolganlari
    /// alifbo tartibida pastda. <paramref name="extraLiblouisRoot"/> — Sozlamalar
    /// → Brayl tabidagi Liblouis o'rnatma papkasi (root); haqiqiy tablitsalar
    /// joyini topish uchun <see cref="FindTablesDir"/> ishlatiladi.
    /// </summary>
    public static IReadOnlyList<(string Code, int Grade, string Display)> GetAllTables(
        string? extraLiblouisRoot)
    {
        // Curated jadvallarning Code qiymatlari aliaslar ("uz-latn", "math") —
        // hech qachon haqiqiy fayl nomi ("uz-latn-g1.utb") bilan to'qnashmaydi,
        // shuning uchun bitta dedup HashSet kifoya.
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var combined = new List<(string Code, int Grade, string Display)>(
            AvailableTables.Count + 512);
        foreach (var t in AvailableTables)
        {
            if (seen.Add(t.Code)) combined.Add(t);
        }
        var extraTablesDir = string.IsNullOrWhiteSpace(extraLiblouisRoot)
            ? null
            : FindTablesDir(extraLiblouisRoot!);
        foreach (var t in DiscoverTables(BundledTablesDir, extraTablesDir))
        {
            if (seen.Add(t.Code)) combined.Add(t);
        }
        return combined;
    }

    /// <summary>
    /// Berilgan papkalardan <c>*.utb</c> va <c>*.ctb</c> tarjima jadvallarini
    /// topib, alifbo tartibida qaytaradi. Yordamchi <c>.uti</c>/<c>.cti</c>/
    /// <c>.tbl</c> fayllar olinmaydi — ular faqat <c>include</c> qilinadi.
    /// </summary>
    public static IReadOnlyList<(string Code, int Grade, string Display)> DiscoverTables(
        params string?[] searchDirs)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<(string Code, int Grade, string Display)>();
        foreach (var dir in searchDirs)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) continue;
            // OS pattern-filter ishlatamiz — har fayl uchun ext.Equals chaqirig'i kerak emas.
            EnumerateInto(dir, "*.utb", seen, result);
            EnumerateInto(dir, "*.ctb", seen, result);
        }
        result.Sort(static (a, b) => string.Compare(a.Display, b.Display, StringComparison.OrdinalIgnoreCase));
        return result;
    }

    private static void EnumerateInto(
        string dir, string pattern,
        HashSet<string> seen,
        List<(string Code, int Grade, string Display)> result)
    {
        IEnumerable<string> files;
        try { files = Directory.EnumerateFiles(dir, pattern); }
        catch { return; }
        foreach (var file in files)
        {
            var name = Path.GetFileName(file);
            if (!seen.Add(name)) continue;
            var stem = name[..^4]; // ".utb"/".ctb" — 4 belgi
            result.Add((name, ParseGradeFromName(stem), stem));
        }
    }

    private static int ParseGradeFromName(string stem)
    {
        // Fayl nomidagi "-g0", "-g1", "-g2", "-G3" ko'rinishidagi daraja
        // belgisini topib raqamini qaytaradi. Yo'q bo'lsa — 1.
        var idx = stem.LastIndexOf("-g", StringComparison.OrdinalIgnoreCase);
        if (idx >= 0 && idx + 2 < stem.Length && char.IsDigit(stem[idx + 2]))
            return stem[idx + 2] - '0';
        return 1;
    }

    private static string ResolveTable(string language, int grade)
    {
        // Foydalanuvchi to'g'ridan-to'g'ri liblouis fayl nomini tanlasa
        // (masalan, BrailleTablePickerDialog'dagi discovered ro'yxatdan),
        // uni o'zgartirishsiz qaytaramiz.
        if (language.EndsWith(".utb", StringComparison.OrdinalIgnoreCase)
            || language.EndsWith(".ctb", StringComparison.OrdinalIgnoreCase))
        {
            return language;
        }
        return language switch
        {
            "uz-latn" => "uz-latn-g1.utb",
            "uz-cyrl" => "uz-cyrl.utb",
            "en-us-g1" => "en-us-g1.ctb",
            "en-us-g2" => "en-us-g2.ctb",
            "math" => "ru-math.ctb",
            _ => "uz-latn-g1.utb",
        };
    }

    private static int CountCells(string s)
    {
        int n = 0;
        foreach (var c in s)
            if (c >= 0x2800 && c <= 0x28FF) n++;
        return n;
    }

    private static string? FindFirst(string root, params string[] names)
    {
        foreach (var name in names)
        {
            if (File.Exists(Path.Combine(root, name))) return root;
            var hit = Directory.EnumerateFiles(root, name, SearchOption.AllDirectories).FirstOrDefault();
            if (hit is not null) return Path.GetDirectoryName(hit);
        }
        return null;
    }

    private static string? FindTablesDir(string root)
    {
        // Order: explicit "tables" subfolder, then anywhere a *.utb lives.
        var direct = Path.Combine(root, "tables");
        if (Directory.Exists(direct) && Directory.EnumerateFiles(direct, "*.utb").Any())
            return direct;
        var any = Directory.EnumerateFiles(root, "*.utb", SearchOption.AllDirectories).FirstOrDefault();
        return any is null ? null : Path.GetDirectoryName(any);
    }
}
