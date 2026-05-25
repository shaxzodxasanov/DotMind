// End-to-end smoke test that runs every AI-free path through the public
// LocalEngine API in one shot — the same sequence the UI follows.
//
// Flow:
//   upload .txt  → ExtractTextAsync → settings round-trip → secrets vault
//
// AI-backed flows (ExtractLayoutAsync on PDFs, ProofreadAsync,
// PackageBookAsync with image descriptions) are not exercised here because
// they require a live API key. BookPackager itself is covered separately in
// LayoutPipelineTests against a hand-built LayoutDocument.

using DotMind.Core;
using DotMind.Desktop.Engine.Cloud;
using DotMind.Desktop.Services;
using Xunit;

namespace DotMind.Tests;

public sealed class EndToEndTests
{
    [Fact]
    public async Task Full_Offline_Flow_From_Upload_To_Settings()
    {
        using var sandbox = new IsolatedEngine();
        var engine = sandbox.Engine;

        // 1) Upload a small text file
        var src = Path.Combine(Path.GetTempPath(), $"dotmind-e2e-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(src,
            "Salom Dunyo.\n\nIkkinchi qator. Math: 2 + 2 = 4.");
        try
        {
            var upload = await engine.UploadDocumentAsync(src);
            Assert.NotNull(upload);

            // 2) ExtractTextAsync (lazy — not done at upload time anymore)
            var extract = await engine.ExtractTextAsync(upload!.Id);
            Assert.NotNull(extract);
            Assert.Contains("Salom", extract!.Text);

            // 3) Round-trip through the settings store
            var settings = await engine.GetSettingsAsync();
            Assert.NotNull(settings);
            await engine.UpdateSettingsAsync(new UserSettingsUpdate(
                OfflineMode: true, DefaultLanguage: "uz-cyrl", DefaultGrade: 1));
            var settings2 = await engine.GetSettingsAsync();
            Assert.Equal("uz-cyrl", settings2!.DefaultLanguage);
            Assert.True(settings2.OfflineMode);

            // 4) DPAPI secret vault round-trip (uses isolated sandbox, so no
            // chance of touching the user's real vault).
            var nextSecrets = new AppSecrets { InterfaceLanguage = "ru" };
            nextSecrets.Providers["anthropic"] = new ProviderSecrets
            {
                ApiKey = "sk-ant-test-only",
                ModelFast = "claude-sonnet-4-6",
                ModelSmart = "claude-opus-4-7",
            };
            engine.UpdateSecrets(nextSecrets);
            var roundTripped = engine.GetSecrets();
            Assert.Equal("sk-ant-test-only", roundTripped.Providers["anthropic"].ApiKey);
            Assert.Equal("ru", roundTripped.InterfaceLanguage);
        }
        finally
        {
            try { File.Delete(src); } catch { /* ignore */ }
        }
    }
}
