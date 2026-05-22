// Local-engine smoke tests. The desktop runs without any backend; these
// exercise the pure-C# pipeline end-to-end so a regression in the Engine/
// services or the LocalEngine facade fails CI before it reaches a user.
using DotMind.Core;
using DotMind.Desktop.Services;
using Xunit;

namespace DotMind.Tests;

public sealed class LocalEngineTests
{
    [Fact]
    public async Task TranslateAsync_Produces_Unicode_Braille()
    {
        var engine = new LocalEngine();
        var resp = await engine.TranslateAsync(new BrailleTranslateRequest("salom", "uz-latn"));
        Assert.NotNull(resp);
        Assert.Equal(5, resp!.CellCount);
        Assert.Contains("pure-C#", resp.TableUsed);
        Assert.All(resp.Unicode, c => Assert.InRange(c, '⠀', '⣿'));
    }

    [Fact]
    public async Task GetHealthAsync_Reports_Local_Engine()
    {
        var engine = new LocalEngine();
        var health = await engine.GetHealthAsync();
        Assert.NotNull(health);
        Assert.Equal("ok", health!.Status);
        Assert.Equal("desktop-local", health.Env);
        Assert.True(health.Integrations.Braille.Live);
    }

    [Fact]
    public async Task UploadDocument_Then_RunPipeline_Completes_End_To_End()
    {
        var engine = new LocalEngine();
        var tmp = Path.Combine(Path.GetTempPath(), $"dotmind-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(tmp, "Salom Dunyo");
        try
        {
            var upload = await engine.UploadDocumentAsync(tmp);
            Assert.NotNull(upload);
            var job = await engine.RunPipelineAsync(
                upload!.Id,
                new PipelineRunRequest("uz-latn", 1, true, true, true));
            Assert.NotNull(job);
            Assert.Equal("done", job!.Status);
            Assert.False(string.IsNullOrEmpty(job.ResultUnicode));
        }
        finally
        {
            try { File.Delete(tmp); } catch { /* ignore */ }
        }
    }
}
