// Transparent retry decorator around any IAiClient.
//
// Wraps a concrete provider client and retries CompleteAsync on transient
// failures — HTTP 429 (rate limit) and 5xx server errors, plus network-level
// HttpRequestException. The wait between attempts honours the server's
// Retry-After hint when present (see AiApiException.RetryAfter); otherwise it
// uses exponential backoff with jitter. Non-transient failures (400 bad
// request, 401 bad key, capability errors with StatusCode 0) and user
// cancellation propagate immediately — retrying them would be pointless.
//
// Because the inner CompleteAsync rebuilds its HttpRequestMessage on every
// call, the decorator is the natural retry seam: an HttpRequestMessage can be
// sent only once, so re-issuing the whole call is what we want. The trade-off
// is that a quota pre-flight warning (if configured) re-evaluates on each
// attempt; that only matters when the user is already over a known limit, in
// which case re-confirming a retry is reasonable.

namespace DotMind.Desktop.Engine.Cloud;

public sealed class RetryingAiClient : IAiClient
{
    // 429 = rate limit; 500/502/503/504 = transient server-side faults.
    private static readonly int[] TransientStatus = { 429, 500, 502, 503, 504 };

    private readonly IAiClient _inner;
    private readonly int _maxRetries;
    private readonly TimeSpan _baseDelay;
    private readonly TimeSpan _maxDelay;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public RetryingAiClient(
        IAiClient inner,
        int maxRetries = 3,
        TimeSpan? baseDelay = null,
        TimeSpan? maxDelay = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _inner = inner;
        _maxRetries = Math.Max(0, maxRetries);
        _baseDelay = baseDelay ?? TimeSpan.FromSeconds(1);
        _maxDelay = maxDelay ?? TimeSpan.FromSeconds(30);
        _delay = delay ?? Task.Delay;
    }

    public string ProviderId => _inner.ProviderId;
    public string DisplayName => _inner.DisplayName;
    public bool IsConfigured => _inner.IsConfigured;
    public AiCapabilities Capabilities => _inner.Capabilities;
    public string ModelFor(AiTier tier) => _inner.ModelFor(tier);

    public async Task<string> CompleteAsync(
        IReadOnlyList<AiContent> content,
        AiTier tier,
        string? system = null,
        int maxTokens = 4096,
        CancellationToken ct = default)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return await _inner.CompleteAsync(content, tier, system, maxTokens, ct);
            }
            catch (AiApiException ex) when (attempt < _maxRetries && IsTransient(ex.StatusCode))
            {
                await _delay(BackoffFor(attempt, ex.RetryAfter), ct);
            }
            catch (HttpRequestException) when (attempt < _maxRetries)
            {
                // DNS / connection reset / TLS hiccup — worth one more try.
                await _delay(BackoffFor(attempt, null), ct);
            }
        }
    }

    private static bool IsTransient(int statusCode) => Array.IndexOf(TransientStatus, statusCode) >= 0;

    private TimeSpan BackoffFor(int attempt, TimeSpan? retryAfter)
    {
        // The server's explicit Retry-After wins — never poll faster than asked.
        if (retryAfter is { } ra && ra > TimeSpan.Zero)
            return ra < _maxDelay ? ra : _maxDelay;

        // Exponential backoff with full jitter: base * 2^attempt + [0, base).
        var exp = _baseDelay.TotalMilliseconds * Math.Pow(2, attempt);
        var jitter = Random.Shared.NextDouble() * _baseDelay.TotalMilliseconds;
        var ms = Math.Min(exp + jitter, _maxDelay.TotalMilliseconds);
        return TimeSpan.FromMilliseconds(ms);
    }
}
