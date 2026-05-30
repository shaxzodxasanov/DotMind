// Common exception type for provider HTTP failures. Carries the provider id
// so callers (UI error toast, trace log) can report which backend failed.
//
// When the failure is a transient rate-limit / server error, RetryAfter holds
// the server-supplied wait hint (HTTP Retry-After header) so RetryingAiClient
// can back off for exactly as long as the provider asked.

namespace DotMind.Desktop.Engine.Cloud;

public sealed class AiApiException : Exception
{
    public string ProviderId { get; }
    public int StatusCode { get; }

    /// <summary>
    /// Server-requested wait before retrying (from the Retry-After header on a
    /// 429/503). Null when the response carried no hint.
    /// </summary>
    public TimeSpan? RetryAfter { get; }

    public AiApiException(string providerId, int statusCode, string message, TimeSpan? retryAfter = null)
        : base(message)
    {
        ProviderId = providerId;
        StatusCode = statusCode;
        RetryAfter = retryAfter;
    }

    /// <summary>
    /// Build an exception from a non-success HTTP response, reading the
    /// Retry-After header (delta seconds or an absolute date) when present.
    /// All provider clients funnel their failures through this so the retry
    /// policy gets a consistent wait hint.
    /// </summary>
    public static AiApiException FromResponse(string providerId, HttpResponseMessage resp, string body)
    {
        TimeSpan? retryAfter = null;
        var ra = resp.Headers.RetryAfter;
        if (ra is not null)
        {
            if (ra.Delta is { } delta && delta > TimeSpan.Zero)
                retryAfter = delta;
            else if (ra.Date is { } when)
            {
                var diff = when - DateTimeOffset.UtcNow;
                if (diff > TimeSpan.Zero) retryAfter = diff;
            }
        }
        return new AiApiException(providerId, (int)resp.StatusCode, body, retryAfter);
    }
}
