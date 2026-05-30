// Covers the two resilience features added on top of the provider clients:
//
//   1) RetryingAiClient retries transient failures (429 / 5xx) with backoff,
//      honours the server Retry-After, and gives up on non-transient errors.
//   2) AiClientFactory.For(task, capability) falls back to a configured,
//      capable provider when the user-routed one can't handle the content.
//
// Both run fully offline: the retry test uses a fake IAiClient, and the
// fallback test only inspects which provider the factory resolves (no HTTP).

using DotMind.Desktop.Engine.Cloud;
using Xunit;

namespace DotMind.Tests.Engine;

public sealed class AiRetryAndFallbackTests
{
    // -- A fake client that fails a configurable number of times -------------

    private sealed class FlakyClient : IAiClient
    {
        private readonly int _failCount;
        private readonly int _status;
        private readonly TimeSpan? _retryAfter;
        private readonly string _providerId;
        public int Calls { get; private set; }

        public FlakyClient(int failCount, int status, TimeSpan? retryAfter = null, string providerId = "flaky")
        {
            _failCount = failCount;
            _status = status;
            _retryAfter = retryAfter;
            _providerId = providerId;
        }

        public string ProviderId => _providerId;
        public string DisplayName => "Flaky";
        public bool IsConfigured => true;
        public AiCapabilities Capabilities => AiCapabilities.Text;
        public string ModelFor(AiTier tier) => "flaky-1";

        public Task<string> CompleteAsync(
            IReadOnlyList<AiContent> content, AiTier tier,
            string? system = null, int maxTokens = 4096, CancellationToken ct = default)
        {
            Calls++;
            if (Calls <= _failCount)
                throw new AiApiException(ProviderId, _status, "boom", _retryAfter);
            return Task.FromResult("ok");
        }
    }

    private static readonly IReadOnlyList<AiContent> Hi = new[] { AiContent.ForText("hi") };

    // No real waiting in tests.
    private static RetryingAiClient NoWait(IAiClient inner, int maxRetries = 3) =>
        new(inner, maxRetries, baseDelay: TimeSpan.Zero, delay: (_, _) => Task.CompletedTask);

    [Fact]
    public async Task Retries_Transient_429_Then_Succeeds()
    {
        var fake = new FlakyClient(failCount: 2, status: 429);
        var client = NoWait(fake);

        var result = await client.CompleteAsync(Hi, AiTier.Fast);

        Assert.Equal("ok", result);
        Assert.Equal(3, fake.Calls); // 2 failures + 1 success
    }

    [Fact]
    public async Task Retries_Transient_503_Server_Error()
    {
        var fake = new FlakyClient(failCount: 1, status: 503);
        var client = NoWait(fake);

        Assert.Equal("ok", await client.CompleteAsync(Hi, AiTier.Fast));
        Assert.Equal(2, fake.Calls);
    }

    [Fact]
    public async Task Does_Not_Retry_NonTransient_400()
    {
        var fake = new FlakyClient(failCount: 5, status: 400);
        var client = NoWait(fake);

        var ex = await Assert.ThrowsAsync<AiApiException>(
            () => client.CompleteAsync(Hi, AiTier.Fast));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal(1, fake.Calls); // gave up immediately
    }

    [Fact]
    public async Task Gives_Up_After_Max_Retries()
    {
        var fake = new FlakyClient(failCount: 10, status: 429);
        var client = NoWait(fake, maxRetries: 2);

        await Assert.ThrowsAsync<AiApiException>(
            () => client.CompleteAsync(Hi, AiTier.Fast));

        Assert.Equal(3, fake.Calls); // initial + 2 retries
    }

    [Fact]
    public async Task Honours_RetryAfter_Hint()
    {
        var fake = new FlakyClient(failCount: 1, status: 429, retryAfter: TimeSpan.FromSeconds(2));
        TimeSpan? observed = null;
        var client = new RetryingAiClient(
            fake, maxRetries: 3, baseDelay: TimeSpan.FromMilliseconds(10),
            delay: (d, _) => { observed = d; return Task.CompletedTask; });

        await client.CompleteAsync(Hi, AiTier.Fast);

        Assert.Equal(TimeSpan.FromSeconds(2), observed); // server hint, not backoff
    }

    // -- Capability fallback -------------------------------------------------

    private static SecretStore FreshStore(out string dir)
    {
        dir = Path.Combine(Path.GetTempPath(), $"dotmind-factory-{Guid.NewGuid():N}");
        return new SecretStore(dir);
    }

    [Fact]
    public void Falls_Back_To_Configured_Capable_Provider_For_Pdf()
    {
        var store = FreshStore(out var dir);
        try
        {
            // User routes Layout to OpenAI (no PDF) but configures Gemini too.
            var s = store.Get();
            s.TaskRoutes.Layout = "openai";
            s.GetOrAddProvider("openai").ApiKey = "sk-openai";
            s.GetOrAddProvider("gemini").ApiKey = "sk-gemini";
            store.Save(s);

            var factory = new AiClientFactory(store);
            var client = factory.For(AiTask.Layout, AiCapabilities.Pdf);

            Assert.Equal("gemini", client.ProviderId);
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }

    [Fact]
    public void Keeps_Routed_Provider_When_Nothing_Capable_Is_Configured()
    {
        var store = FreshStore(out var dir);
        try
        {
            // Only OpenAI configured; it can't do PDF and there's no fallback.
            var s = store.Get();
            s.TaskRoutes.Layout = "openai";
            s.GetOrAddProvider("openai").ApiKey = "sk-openai";
            store.Save(s);

            var factory = new AiClientFactory(store);
            var client = factory.For(AiTask.Layout, AiCapabilities.Pdf);

            // Routed client is returned unchanged so the caller's guard can
            // raise a clear "OpenAI doesn't support PDF" error.
            Assert.Equal("openai", client.ProviderId);
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }

    [Fact]
    public void Uses_Routed_Provider_When_It_Is_Capable()
    {
        var store = FreshStore(out var dir);
        try
        {
            var s = store.Get();
            s.TaskRoutes.Layout = "gemini";
            s.GetOrAddProvider("gemini").ApiKey = "sk-gemini";
            s.GetOrAddProvider("anthropic").ApiKey = "sk-ant";
            store.Save(s);

            var factory = new AiClientFactory(store);
            var client = factory.For(AiTask.Layout, AiCapabilities.Pdf);

            // Routed gemini already satisfies PDF — no fallback to anthropic.
            Assert.Equal("gemini", client.ProviderId);
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }

    // -- Quota guard sits OUTSIDE retry: warn once, not once per attempt -----

    [Fact]
    public async Task Quota_Warning_Fires_Once_Even_When_Inner_Retries()
    {
        var store = FreshStore(out var dir);
        var usageDir = Path.Combine(Path.GetTempPath(), $"dotmind-usage-{Guid.NewGuid():N}");
        try
        {
            // Saturate gemini's built-in free-tier cap so ShouldWarn fires.
            var usage = new AiUsageMonitor(usageDir);
            for (int i = 0; i < 250; i++)
                usage.RecordCall("gemini", inputTokens: 1, outputTokens: 1);

            int prompts = 0;
            Func<UsageWarning, Task<bool>> prompt = _ => { prompts++; return Task.FromResult(true); };

            // gemini provider that 429s once, then succeeds. Retry is INNER,
            // QuotaGuard is OUTER — the stack the factory builds.
            var flaky = new FlakyClient(failCount: 1, status: 429, providerId: "gemini");
            var retrying = NoWait(flaky);
            var guarded = new QuotaGuardAiClient(retrying, store, usage, prompt);

            var result = await guarded.CompleteAsync(Hi, AiTier.Fast);

            Assert.Equal("ok", result);
            Assert.Equal(2, flaky.Calls); // inner retried the 429
            Assert.Equal(1, prompts);     // but the user was asked only once
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
            try { Directory.Delete(usageDir, recursive: true); } catch { }
        }
    }
}
