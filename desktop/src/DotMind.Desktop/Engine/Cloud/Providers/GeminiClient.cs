// Google AI Studio (Gemini) client.
//
// Hits generativelanguage.googleapis.com/v1beta/models/{model}:generateContent
// with an inline-data payload — PDFs and images are base64-encoded into the
// same "parts" array as the text prompt. The system prompt becomes the
// systemInstruction. Free-tier (Gemini 2.5 Flash, 250 req/day) is enough to
// process the whole 9-th grade Informatika textbook in a single day at zero
// cost — see LOYIHA_XULOSASI.md.
//
// We surface non-2xx responses as AiApiException with the raw body so the UI
// can show Google's actual error reason (often "API_KEY_INVALID" or quota).

using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DotMind.Desktop.Engine.Cloud.Providers;

public sealed class GeminiClient : IAiClient
{
    public const string Id = "gemini";

    private const string BaseUrl = "https://generativelanguage.googleapis.com/v1beta/models";

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private readonly SecretStore _secrets;
    private readonly AiTask _task;
    private readonly AiTraceLog? _trace;
    private readonly AiUsageMonitor? _usage;
    private readonly Func<UsageWarning, Task<bool>>? _warningPrompt;
    private readonly HttpClient _http;

    public GeminiClient(
        SecretStore secrets, AiTask task,
        AiTraceLog? trace = null,
        AiUsageMonitor? usage = null,
        Func<UsageWarning, Task<bool>>? warningPrompt = null,
        HttpClient? http = null)
    {
        _secrets = secrets;
        _task = task;
        _trace = trace;
        _usage = usage;
        _warningPrompt = warningPrompt;
        _http = http ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
    }

    public string ProviderId => Id;
    public string DisplayName => "Google Gemini";
    public AiCapabilities Capabilities => AiCapabilities.Text | AiCapabilities.Image | AiCapabilities.Pdf;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_secrets.Get().GetOrAddProvider(Id).ApiKey);

    public string ModelFor(AiTier tier)
    {
        var p = _secrets.Get().GetOrAddProvider(Id);
        return tier == AiTier.Smart ? p.ModelSmart : p.ModelFast;
    }

    public async Task<string> CompleteAsync(
        IReadOnlyList<AiContent> content,
        AiTier tier,
        string? system = null,
        int maxTokens = 4096,
        CancellationToken ct = default)
    {
        var providerSecrets = _secrets.Get().GetOrAddProvider(Id);
        var apiKey = providerSecrets.ApiKey;
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new AiApiException(Id, 0, "Gemini API kaliti kiritilmagan. Sozlamalar → AI → Gemini.");

        var model = tier == AiTier.Smart ? providerSecrets.ModelSmart : providerSecrets.ModelFast;
        var url = $"{BaseUrl}/{Uri.EscapeDataString(model)}:generateContent?key={Uri.EscapeDataString(apiKey)}";

        if (_usage is not null && _warningPrompt is not null)
        {
            var estimate = _usage.EstimateInputTokens(content);
            if (_usage.ShouldWarn(Id, estimate, providerSecrets) is { } warning)
            {
                var keepGoing = await _warningPrompt(warning);
                if (!keepGoing) throw new OperationCanceledException("Foydalanuvchi kvota ogohlantirishida bekor qildi.");
            }
        }

        using var trace = _trace?.Begin(_task, Id, DisplayName, model, tier, content, system);
        try
        {
            var parts = content.Select(ToPart).ToList();
            var request = new GenerateContentRequest
            {
                SystemInstruction = string.IsNullOrEmpty(system)
                    ? null
                    : new SystemInstruction { Parts = [new Part { Text = system }] },
                Contents = [new ContentItem { Role = "user", Parts = parts }],
                GenerationConfig = new GenerationConfig { MaxOutputTokens = maxTokens },
            };

            using var http = new HttpRequestMessage(HttpMethod.Post, url);
            http.Content = JsonContent.Create(request, options: Json);

            using var resp = await _http.SendAsync(http, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
                throw new AiApiException(Id, (int)resp.StatusCode, body);

            var parsed = JsonSerializer.Deserialize<GenerateContentResponse>(body, Json)
                ?? throw new AiApiException(Id, (int)resp.StatusCode, "empty response body");

            var sb = new StringBuilder();
            foreach (var candidate in parsed.Candidates ?? Array.Empty<Candidate>())
            {
                var responseParts = candidate.Content?.Parts;
                if (responseParts is null) continue;
                foreach (var p in responseParts)
                {
                    if (!string.IsNullOrEmpty(p.Text)) sb.Append(p.Text);
                }
            }
            var text = sb.ToString();
            var inTok = parsed.UsageMetadata?.PromptTokenCount;
            var outTok = parsed.UsageMetadata?.CandidatesTokenCount;
            trace?.Complete(text, inputTokens: inTok, outputTokens: outTok);
            _usage?.RecordCall(Id, inputTokens: inTok ?? 0, outputTokens: outTok ?? 0);
            return text;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            trace?.Fail(ex);
            throw;
        }
    }

    private static Part ToPart(AiContent c) => c.Kind switch
    {
        AiContentKind.Text => new Part { Text = c.Text },
        AiContentKind.Pdf or AiContentKind.Image => new Part
        {
            InlineData = new InlineData
            {
                MimeType = c.MediaType ?? (c.Kind == AiContentKind.Pdf ? "application/pdf" : "image/png"),
                Data = Convert.ToBase64String(c.Bytes ?? Array.Empty<byte>()),
            },
        },
        _ => throw new InvalidOperationException("Noma'lum AiContent turi: " + c.Kind),
    };

    // -- Wire types -----------------------------------------------------------

    private sealed class GenerateContentRequest
    {
        [JsonPropertyName("system_instruction")] public SystemInstruction? SystemInstruction { get; set; }
        [JsonPropertyName("contents")] public List<ContentItem> Contents { get; set; } = new();
        [JsonPropertyName("generation_config")] public GenerationConfig? GenerationConfig { get; set; }
    }

    private sealed class SystemInstruction
    {
        [JsonPropertyName("parts")] public List<Part> Parts { get; set; } = new();
    }

    private sealed class ContentItem
    {
        [JsonPropertyName("role")] public string Role { get; set; } = "user";
        [JsonPropertyName("parts")] public List<Part> Parts { get; set; } = new();
    }

    private sealed class Part
    {
        [JsonPropertyName("text")] public string? Text { get; set; }
        [JsonPropertyName("inline_data")] public InlineData? InlineData { get; set; }
    }

    private sealed class InlineData
    {
        [JsonPropertyName("mime_type")] public string MimeType { get; set; } = "";
        [JsonPropertyName("data")] public string Data { get; set; } = "";
    }

    private sealed class GenerationConfig
    {
        [JsonPropertyName("max_output_tokens")] public int MaxOutputTokens { get; set; }
    }

    private sealed class GenerateContentResponse
    {
        [JsonPropertyName("candidates")] public Candidate[]? Candidates { get; set; }
        [JsonPropertyName("usage_metadata")] public UsageMetadata? UsageMetadata { get; set; }
    }

    private sealed class Candidate
    {
        [JsonPropertyName("content")] public ContentItem? Content { get; set; }
        [JsonPropertyName("finish_reason")] public string? FinishReason { get; set; }
    }

    private sealed class UsageMetadata
    {
        [JsonPropertyName("prompt_token_count")] public int? PromptTokenCount { get; set; }
        [JsonPropertyName("candidates_token_count")] public int? CandidatesTokenCount { get; set; }
    }
}
