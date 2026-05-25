// Picks an IAiClient for a given task (Layout / Proofread / Image).
//
// The user can route each task to a different provider in Settings → AI.
// Adding a new provider is one switch case here, one client implementation,
// and one entry in SecretStore.Defaults. The downstream services
// (LayoutService, ProofreadService, ImageService) never see provider-specific
// code.
//
// The factory also threads optional trace logging, usage tracking, and a
// "warning prompt" delegate down into each created client. The prompt is the
// async hook the UI registers (`MessageBox` on the main thread) so that
// before-call quota warnings can ask "Davom etamizmi?" without the engine
// layer reaching up into Windows Forms.

using DotMind.Desktop.Engine.Cloud.Providers;

namespace DotMind.Desktop.Engine.Cloud;

public sealed class AiClientFactory
{
    private readonly SecretStore _secrets;
    private readonly AiTraceLog? _trace;
    private readonly AiUsageMonitor? _usage;
    private readonly HttpClient? _http;

    public AiClientFactory(
        SecretStore secrets,
        AiTraceLog? trace = null,
        AiUsageMonitor? usage = null,
        HttpClient? http = null)
    {
        _secrets = secrets;
        _trace = trace;
        _usage = usage;
        _http = http;
    }

    /// <summary>
    /// UI-supplied callback. Called from the provider clients when a quota
    /// pre-flight detects the next call would breach a limit. The callback
    /// returns <c>true</c> to proceed, <c>false</c> to cancel the AI call.
    /// </summary>
    public Func<UsageWarning, Task<bool>>? WarningPrompt { get; set; }

    /// <summary>Client routed by the user's task → provider mapping.</summary>
    public IAiClient For(AiTask task)
    {
        var providerId = _secrets.Get().TaskRoutes.GetForTask(task);
        return Create(providerId, task);
    }

    /// <summary>
    /// Client for a specific provider id, regardless of task routing. Used by
    /// the Settings page when the user clicks "Test ulanish" on a single
    /// provider card.
    /// </summary>
    public IAiClient ForProvider(string providerId, AiTask task = AiTask.Layout) =>
        Create(providerId, task);

    private IAiClient Create(string providerId, AiTask task)
    {
        var prompt = WarningPrompt;
        return providerId switch
        {
            AnthropicClient.Id => new AnthropicClient(_secrets, task, _trace, _usage, prompt, _http),
            GeminiClient.Id    => new GeminiClient(_secrets, task, _trace, _usage, prompt, _http),
            OpenAiClient.Id    => new OpenAiClient(_secrets, task, _trace, _usage, prompt, _http),
            DeepSeekClient.Id  => new DeepSeekClient(_secrets, task, _trace, _usage, prompt, _http),
            _ => throw new InvalidOperationException($"Noma'lum AI provayder: '{providerId}'. Sozlamalardan tekshiring."),
        };
    }
}
