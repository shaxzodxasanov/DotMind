// Daily per-provider usage tracker with pre-flight quota warnings.
//
// Persists to {dataDir}/usage.json with the shape:
//   { "date": "2026-05-25", "providers": { "<id>": { requests, in_tokens, out_tokens } } }
//
// When the calendar date rolls over the counters reset on the next call.
//
// Limits come from two sources, in priority order:
//   1) ProviderSecrets.DailyRequestLimit / DailyTokenLimit  (user-supplied)
//   2) BuiltInLimits below                                  (well-known free-tier caps)
// If neither is set the monitor won't warn for that provider — it still
// records usage so the user can see "Bugun: 23 so'rov" in Settings.
//
// EstimateInputTokens is heuristic: 1 token ≈ 4 chars for text, ~1500 tokens
// per inline image, ~1 token per 2.5 KB for PDFs. It's an upper-bound-ish
// number so the user is asked to confirm before they cross a real limit.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DotMind.Desktop.Engine.Cloud;

public sealed record UsageWarning(
    string ProviderId,
    string Message,
    int EstimatedTokens,
    int? RemainingRequests,
    int? RemainingTokens);

public sealed class AiUsageMonitor
{
    /// <summary>
    /// Well-known free-tier caps. We can't know paid-plan limits ahead of time,
    /// so we only encode the obvious "0 so'm" caps from LOYIHA_XULOSASI.md.
    /// </summary>
    private static readonly Dictionary<string, (int? Requests, int? InputTokens)> BuiltInLimits = new()
    {
        ["gemini"]    = (Requests: 250, InputTokens: null), // Gemini Flash free-tier daily request cap
        ["anthropic"] = (null, null),
        ["openai"]    = (null, null),
        ["deepseek"]  = (null, null),
        ["grok"]      = (null, null),
    };

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _path;
    private readonly object _lock = new();
    private UsageSnapshot _state;

    public AiUsageMonitor(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        _path = Path.Combine(dataDir, "usage.json");
        _state = Load();
    }

    public IReadOnlyDictionary<string, ProviderUsage> ProviderUsageToday
    {
        get
        {
            lock (_lock)
            {
                EnsureToday();
                return _state.Providers.ToDictionary(p => p.Key, p => p.Value);
            }
        }
    }

    /// <summary>
    /// Increment the provider's counters with the actual token counts returned
    /// by the API. Called from the provider client on a successful completion.
    /// </summary>
    public void RecordCall(string providerId, int inputTokens, int outputTokens)
    {
        lock (_lock)
        {
            EnsureToday();
            if (!_state.Providers.TryGetValue(providerId, out var pu))
            {
                pu = new ProviderUsage();
                _state.Providers[providerId] = pu;
            }
            pu.Requests++;
            pu.InputTokens += Math.Max(0, inputTokens);
            pu.OutputTokens += Math.Max(0, outputTokens);
            Save();
        }
    }

    /// <summary>
    /// Heuristic upper-bound estimate of how many tokens the next request will
    /// consume. We pass this through `ShouldWarn` so the UI can ask before we
    /// commit to a paid call.
    /// </summary>
    public int EstimateInputTokens(IReadOnlyList<AiContent> content)
    {
        int total = 0;
        foreach (var c in content)
        {
            switch (c.Kind)
            {
                case AiContentKind.Text:
                    total += Math.Max(1, (c.Text?.Length ?? 0) / 4);
                    break;
                case AiContentKind.Image:
                    // Vision models charge a flat ~1500 tokens for an inline
                    // image on average across the providers we target.
                    total += 1500;
                    break;
                case AiContentKind.Pdf:
                    // ~1 token / 2.5 KB is what Anthropic's vision PDF pricing
                    // works out to in practice.
                    total += Math.Max(1, (c.Bytes?.Length ?? 0) / 2500);
                    break;
            }
        }
        return total;
    }

    /// <summary>
    /// Returns a populated <see cref="UsageWarning"/> when the next call would
    /// breach either the user-supplied limit or the built-in free-tier cap;
    /// otherwise returns null.
    /// </summary>
    public UsageWarning? ShouldWarn(string providerId, int estimatedTokens, ProviderSecrets providerSecrets)
    {
        lock (_lock)
        {
            EnsureToday();
            _state.Providers.TryGetValue(providerId, out var pu);
            pu ??= new ProviderUsage();
            var (builtInReq, builtInTok) = BuiltInLimits.TryGetValue(providerId, out var bi) ? bi : (null, null);

            int? reqLimit = providerSecrets.DailyRequestLimit ?? builtInReq;
            int? tokLimit = providerSecrets.DailyTokenLimit ?? builtInTok;

            int? remainingReq = reqLimit.HasValue ? Math.Max(0, reqLimit.Value - pu.Requests) : null;
            int? remainingTok = tokLimit.HasValue ? Math.Max(0, tokLimit.Value - (int)Math.Min(pu.InputTokens, int.MaxValue)) : null;

            bool reqOver  = remainingReq.HasValue && remainingReq.Value <= 0;
            bool tokOver  = remainingTok.HasValue && remainingTok.Value < estimatedTokens;

            if (!reqOver && !tokOver) return null;

            var parts = new List<string>();
            if (reqOver) parts.Add($"bugun {pu.Requests}/{reqLimit} so'rov ishlatildi");
            if (tokOver) parts.Add($"taxminiy ~{estimatedTokens:N0} token kerak, {remainingTok:N0} qolgan");
            var detail = string.Join("; ", parts);
            return new UsageWarning(
                ProviderId: providerId,
                Message: $"{providerId}: kunlik limit yetmasligi mumkin. {detail}. Davom etamizmi?",
                EstimatedTokens: estimatedTokens,
                RemainingRequests: remainingReq,
                RemainingTokens: remainingTok);
        }
    }

    // -- persistence --------------------------------------------------------

    private void EnsureToday()
    {
        var today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (_state.Date != today)
        {
            _state = new UsageSnapshot { Date = today, Providers = new() };
            Save();
        }
    }

    private UsageSnapshot Load()
    {
        if (!File.Exists(_path))
        {
            return new UsageSnapshot
            {
                Date = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Providers = new(),
            };
        }
        try
        {
            var json = File.ReadAllText(_path);
            return JsonSerializer.Deserialize<UsageSnapshot>(json, Json) ?? new UsageSnapshot
            {
                Date = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Providers = new(),
            };
        }
        catch
        {
            return new UsageSnapshot
            {
                Date = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Providers = new(),
            };
        }
    }

    private void Save()
    {
        try { File.WriteAllText(_path, JsonSerializer.Serialize(_state, Json)); }
        catch { /* best-effort persistence; not worth crashing the run for. */ }
    }

    // -- wire types ---------------------------------------------------------

    internal sealed class UsageSnapshot
    {
        [JsonPropertyName("date")] public string Date { get; set; } = "";
        [JsonPropertyName("providers")] public Dictionary<string, ProviderUsage> Providers { get; set; } = new();
    }
}

public sealed class ProviderUsage
{
    [JsonPropertyName("requests")] public int Requests { get; set; }
    [JsonPropertyName("input_tokens")] public long InputTokens { get; set; }
    [JsonPropertyName("output_tokens")] public long OutputTokens { get; set; }
}
