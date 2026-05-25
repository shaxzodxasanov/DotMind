// Smoke tests for the disk-driven i18n facility.
//
// The current implementation lives in Strings.Load(dir) — we point it at a
// temp folder with hand-rolled .ini files so the tests don't depend on the
// production languages/ folder that ships with the build.

using DotMind.Desktop.Localization;
using Xunit;

namespace DotMind.Tests;

public sealed class LocalizationTests
{
    private const string UzIni = """
        [meta]
        code=uz
        display=O'zbek

        [strings]
        nav.dashboard=Bosh sahifa
        app.title=DotMind
        """;

    private const string EnIni = """
        [meta]
        code=en
        display=English

        [strings]
        nav.dashboard=Dashboard
        """;

    private const string RuIni = """
        [meta]
        code=ru
        display=Русский

        [strings]
        nav.dashboard=Главная
        """;

    private static string PrepareLangDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"dotmind-i18n-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "uz.ini"), UzIni);
        File.WriteAllText(Path.Combine(dir, "en.ini"), EnIni);
        File.WriteAllText(Path.Combine(dir, "ru.ini"), RuIni);
        return dir;
    }

    [Fact]
    public void Translations_Differ_Across_Languages()
    {
        var dir = PrepareLangDir();
        try
        {
            Strings.Load(dir);
            Strings.SetFromCode("uz"); var uz = Strings.T("nav.dashboard");
            Strings.SetFromCode("en"); var en = Strings.T("nav.dashboard");
            Strings.SetFromCode("ru"); var ru = Strings.T("nav.dashboard");

            Assert.False(string.IsNullOrEmpty(uz));
            Assert.NotEqual(uz, en);
            Assert.NotEqual(uz, ru);
            Assert.NotEqual(en, ru);
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }

    [Fact]
    public void Unknown_Key_Falls_Back_To_Uzbek_Or_Key()
    {
        var dir = PrepareLangDir();
        try
        {
            Strings.Load(dir);
            Strings.SetFromCode("en");
            // English file knows nav.dashboard but not app.title — falls back to Uzbek.
            Assert.Equal("DotMind", Strings.T("app.title"));
            // Nothing knows this key — returns it raw.
            Assert.Equal("totally.unknown.key", Strings.T("totally.unknown.key"));
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }

    [Theory]
    [InlineData("uz", "uz")]
    [InlineData("en", "en")]
    [InlineData("ru", "ru")]
    [InlineData("EN", "en")]   // case-insensitive
    [InlineData("xx", "en")]   // unknown → first alphabetical
    [InlineData(null, "uz")]   // null is normalised to "uz" which is loaded
    public void SetFromCode_Maps_Codes_To_Languages(string? code, string expectedCode)
    {
        var dir = PrepareLangDir();
        try
        {
            Strings.Load(dir);
            Strings.SetFromCode(code);
            Assert.Equal(expectedCode, Strings.CurrentCode);
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }

    [Fact]
    public void Load_Throws_When_Directory_Missing()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"dotmind-missing-{Guid.NewGuid():N}");
        Assert.Throws<InvalidOperationException>(() => Strings.Load(missing));
    }

    [Fact]
    public void Load_Throws_When_Directory_Has_No_Valid_Ini()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"dotmind-empty-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            Assert.Throws<InvalidOperationException>(() => Strings.Load(dir));
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }

    [Fact]
    public void Available_Lists_Discovered_Languages()
    {
        var dir = PrepareLangDir();
        // Drop a Turkish file in to show "new language = new file" works.
        File.WriteAllText(Path.Combine(dir, "tr.ini"),
            "[meta]\ncode=tr\ndisplay=Türkçe\n[strings]\nnav.dashboard=Anasayfa\n");
        try
        {
            Strings.Load(dir);
            var codes = Strings.Available.Select(t => t.Code).ToList();
            Assert.Contains("tr", codes);
            Assert.Contains("uz", codes);
            Assert.Contains(Strings.Available, t => t.Display == "Türkçe");
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }

    [Fact]
    public void Escape_Sequences_Are_Honoured()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"dotmind-escape-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "uz.ini"),
            "[meta]\ncode=uz\ndisplay=O'zbek\n[strings]\nbody=line1\\nline2\\\\done\n");
        try
        {
            Strings.Load(dir);
            Strings.SetFromCode("uz");
            Assert.Equal("line1\nline2\\done", Strings.T("body"));
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }
}
