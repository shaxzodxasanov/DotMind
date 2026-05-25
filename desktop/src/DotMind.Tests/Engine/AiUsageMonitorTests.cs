// Tests for the daily quota tracker. Covers the three things the rest of the
// app expects:
//
//   1) RecordCall increments the today bucket and persists the counters.
//   2) Built-in limits (Gemini free-tier 250 req/day) trigger ShouldWarn.
//   3) User-supplied DailyRequestLimit overrides the built-in limit.

using DotMind.Desktop.Engine.Cloud;
using Xunit;

namespace DotMind.Tests.Engine;

public sealed class AiUsageMonitorTests
{
    private static (AiUsageMonitor mon, string dir) NewMonitor()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"dotmind-usage-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return (new AiUsageMonitor(dir), dir);
    }

    [Fact]
    public void RecordCall_Increments_Today_Counters()
    {
        var (mon, dir) = NewMonitor();
        try
        {
            mon.RecordCall("gemini", inputTokens: 100, outputTokens: 50);
            mon.RecordCall("gemini", inputTokens: 200, outputTokens: 80);

            var today = mon.ProviderUsageToday;
            Assert.True(today.TryGetValue("gemini", out var g));
            Assert.Equal(2, g.Requests);
            Assert.Equal(300, g.InputTokens);
            Assert.Equal(130, g.OutputTokens);
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }

    [Fact]
    public void EstimateInputTokens_Sizes_Each_Content_Kind()
    {
        var (mon, dir) = NewMonitor();
        try
        {
            var text = new string('a', 400); // 400 chars / 4 = 100 tokens
            var content = new[]
            {
                AiContent.ForText(text),
                AiContent.ForImage(new byte[10], "image/png"),
                AiContent.ForPdf(new byte[5000]),  // 5000 / 2500 = 2 tokens
            };
            var estimate = mon.EstimateInputTokens(content);
            // 100 (text) + 1500 (image flat) + 2 (pdf) = 1602
            Assert.Equal(1602, estimate);
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }

    [Fact]
    public void ShouldWarn_Fires_When_Builtin_Request_Limit_Reached()
    {
        var (mon, dir) = NewMonitor();
        try
        {
            // Saturate the Gemini free-tier daily budget (250 req).
            for (int i = 0; i < 250; i++)
                mon.RecordCall("gemini", inputTokens: 1, outputTokens: 1);
            var w = mon.ShouldWarn("gemini", estimatedTokens: 100, new ProviderSecrets());
            Assert.NotNull(w);
            Assert.Equal("gemini", w!.ProviderId);
            Assert.Equal(0, w.RemainingRequests);
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }

    [Fact]
    public void ShouldWarn_Is_Null_Below_Limit()
    {
        var (mon, dir) = NewMonitor();
        try
        {
            mon.RecordCall("gemini", inputTokens: 1, outputTokens: 1);
            var w = mon.ShouldWarn("gemini", estimatedTokens: 100, new ProviderSecrets());
            Assert.Null(w);
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }

    [Fact]
    public void User_DailyRequestLimit_Overrides_Builtin()
    {
        var (mon, dir) = NewMonitor();
        try
        {
            mon.RecordCall("anthropic", inputTokens: 1, outputTokens: 1);
            // Anthropic has no built-in limit; user caps at 1.
            var w = mon.ShouldWarn("anthropic", estimatedTokens: 100,
                new ProviderSecrets { DailyRequestLimit = 1 });
            Assert.NotNull(w);
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }

    [Fact]
    public void Counters_Persist_Across_Instances()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"dotmind-usage-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var first = new AiUsageMonitor(dir);
            first.RecordCall("gemini", inputTokens: 99, outputTokens: 11);

            var second = new AiUsageMonitor(dir);
            Assert.True(second.ProviderUsageToday.TryGetValue("gemini", out var g));
            Assert.Equal(1, g.Requests);
            Assert.Equal(99, g.InputTokens);
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }
}
