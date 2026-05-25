// Common exception type for provider HTTP failures. Carries the provider id
// so callers (UI error toast, trace log) can report which backend failed.

namespace DotMind.Desktop.Engine.Cloud;

public sealed class AiApiException : Exception
{
    public string ProviderId { get; }
    public int StatusCode { get; }

    public AiApiException(string providerId, int statusCode, string message)
        : base(message)
    {
        ProviderId = providerId;
        StatusCode = statusCode;
    }
}
