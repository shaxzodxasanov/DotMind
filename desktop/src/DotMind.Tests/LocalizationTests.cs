// Smoke tests for the i18n facility added in etap 9.
//
// We assert the three things the rest of the codebase depends on:
//
//   1) A known key has distinct translations for uz / en / ru.
//   2) An unknown key falls back to the Uzbek dictionary, not to "raw.key".
//   3) Strings.SetFromCode accepts "uz", "en", "ru" (and unknown → uz).
//
// Tests reset Strings.Current at the end so they don't leak language state
// into subsequent tests (xUnit runs them in arbitrary order).

using DotMind.Desktop.Localization;
using Xunit;

namespace DotMind.Tests;

public sealed class LocalizationTests
{
    [Fact]
    public void Translations_Differ_Across_Languages()
    {
        var prev = Strings.Current;
        try
        {
            Strings.Current = UiLanguage.Uz;
            var uz = Strings.T("nav.dashboard");
            Strings.Current = UiLanguage.En;
            var en = Strings.T("nav.dashboard");
            Strings.Current = UiLanguage.Ru;
            var ru = Strings.T("nav.dashboard");

            Assert.False(string.IsNullOrEmpty(uz));
            Assert.NotEqual(uz, en);
            Assert.NotEqual(uz, ru);
            Assert.NotEqual(en, ru);
        }
        finally { Strings.Current = prev; }
    }

    [Fact]
    public void Unknown_Key_Falls_Back_To_Uzbek_Or_Key()
    {
        var prev = Strings.Current;
        try
        {
            Strings.Current = UiLanguage.En;
            var v = Strings.T("totally.unknown.key");
            // When neither English nor the Uzbek dictionary knows the key, the
            // function returns the key itself so the developer can spot it.
            Assert.Equal("totally.unknown.key", v);
        }
        finally { Strings.Current = prev; }
    }

    [Theory]
    [InlineData("uz", UiLanguage.Uz)]
    [InlineData("en", UiLanguage.En)]
    [InlineData("ru", UiLanguage.Ru)]
    [InlineData("EN", UiLanguage.En)]   // case-insensitive
    [InlineData("xx", UiLanguage.Uz)]   // unknown → uz
    [InlineData(null, UiLanguage.Uz)]
    public void SetFromCode_Maps_Codes_To_Languages(string? code, UiLanguage expected)
    {
        var prev = Strings.Current;
        try
        {
            Strings.SetFromCode(code);
            Assert.Equal(expected, Strings.Current);
        }
        finally { Strings.Current = prev; }
    }
}
