// Local-engine smoke tests. The desktop runs without any backend; these
// exercise the public LocalEngine surface end-to-end so a regression in
// the Engine/* services fails CI before it reaches a user.
using DotMind.Desktop.Services;
using Xunit;

namespace DotMind.Tests;

public sealed class LocalEngineTests
{
    [Fact]
    public async Task GetHealthAsync_Reports_Local_Engine()
    {
        using var sandbox = new IsolatedEngine();
        var engine = sandbox.Engine;
        var health = await engine.GetHealthAsync();
        Assert.NotNull(health);
        Assert.Equal("ok", health!.Status);
        Assert.Equal("desktop-local", health.Env);
        Assert.True(health.Integrations.Braille.Live);
    }

    [Fact]
    public async Task UploadDocument_Then_ExtractText_Returns_Source_Content()
    {
        using var sandbox = new IsolatedEngine();
        var engine = sandbox.Engine;
        var tmp = Path.Combine(Path.GetTempPath(), $"dotmind-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(tmp, "Salom Dunyo");
        try
        {
            var upload = await engine.UploadDocumentAsync(tmp);
            Assert.NotNull(upload);

            var extracted = await engine.ExtractTextAsync(upload!.Id);
            Assert.NotNull(extracted);
            Assert.Contains("Salom", extracted!.Text);
        }
        finally
        {
            try { File.Delete(tmp); } catch { /* ignore */ }
        }
    }
}
