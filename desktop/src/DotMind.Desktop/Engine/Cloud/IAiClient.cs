// Provider-neutral text-generation interface.
//
// Each provider (Anthropic, Google Gemini, ...) implements this with its own
// wire format and authentication. Callers stay ignorant of which model is on
// the other end — they hand a list of AiContent blocks and a tier, get text
// back. The factory routes Layout / Proofread / Image to whichever provider
// the user picked in Settings.

namespace DotMind.Desktop.Engine.Cloud;

public enum AiTier
{
    /// <summary>Cheaper / faster model — proofreading, table linearisation.</summary>
    Fast,
    /// <summary>Stronger model — vision, formulas, scientific terminology.</summary>
    Smart,
}

/// <summary>
/// Content kinds a provider client can accept. Used by services to fail fast
/// with a clear error message instead of letting the provider return a 400 for
/// an unsupported attachment.
/// </summary>
[Flags]
public enum AiCapabilities
{
    None = 0,
    Text = 1,
    Image = 2,
    Pdf = 4,
}

public interface IAiClient
{
    /// <summary>Stable identifier used in secret keys, task routes, and trace logs.</summary>
    string ProviderId { get; }

    /// <summary>Human-readable name shown in Settings and the integration log.</summary>
    string DisplayName { get; }

    /// <summary>True when the user has saved an API key for this provider.</summary>
    bool IsConfigured { get; }

    /// <summary>Content kinds this provider can receive.</summary>
    AiCapabilities Capabilities { get; }

    /// <summary>Concrete model id this client will pick for the given tier (for health/log).</summary>
    string ModelFor(AiTier tier);

    /// <summary>
    /// Send a multi-block message and return the assistant's text reply
    /// (concatenated across all returned text blocks).
    /// </summary>
    Task<string> CompleteAsync(
        IReadOnlyList<AiContent> content,
        AiTier tier,
        string? system = null,
        int maxTokens = 4096,
        CancellationToken ct = default);
}
