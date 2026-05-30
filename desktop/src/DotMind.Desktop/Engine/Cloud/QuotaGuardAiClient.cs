// Pre-flight quota-warning decorator.
//
// Before delegating a call, this checks the daily usage monitor and — if the
// next request would breach a known limit — asks the UI-supplied prompt
// "Davom etamizmi?". Declining throws OperationCanceledException; the engine
// layer never reaches into Windows Forms itself.
//
// This MUST sit OUTSIDE RetryingAiClient in the decorator stack:
//
//     QuotaGuardAiClient( RetryingAiClient( concrete ) )
//
// so the warning fires exactly once per logical call. If the order were
// reversed, every transient-error retry would re-evaluate the quota and pop
// the dialog again — which is exactly what users hitting a free-tier 429 would
// trigger. The actual usage counters are still incremented inside the concrete
// client (it has the real token counts from the response).

namespace DotMind.Desktop.Engine.Cloud;

public sealed class QuotaGuardAiClient : IAiClient
{
    private readonly IAiClient _inner;
    private readonly SecretStore _secrets;
    private readonly AiUsageMonitor? _usage;
    private readonly Func<UsageWarning, Task<bool>>? _warningPrompt;

    public QuotaGuardAiClient(
        IAiClient inner,
        SecretStore secrets,
        AiUsageMonitor? usage,
        Func<UsageWarning, Task<bool>>? warningPrompt)
    {
        _inner = inner;
        _secrets = secrets;
        _usage = usage;
        _warningPrompt = warningPrompt;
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
        if (_usage is not null && _warningPrompt is not null)
        {
            var providerSecrets = _secrets.Get().GetOrAddProvider(_inner.ProviderId);
            var estimate = _usage.EstimateInputTokens(content);
            if (_usage.ShouldWarn(_inner.ProviderId, estimate, providerSecrets) is { } warning)
            {
                var keepGoing = await _warningPrompt(warning);
                if (!keepGoing)
                    throw new OperationCanceledException("Foydalanuvchi kvota ogohlantirishida bekor qildi.");
            }
        }

        return await _inner.CompleteAsync(content, tier, system, maxTokens, ct);
    }
}
