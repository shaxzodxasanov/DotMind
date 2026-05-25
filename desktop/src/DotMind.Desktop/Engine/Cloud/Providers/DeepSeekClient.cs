// DeepSeek Chat Completions client.
//
// Wire-compatible with OpenAI's chat completions schema — same Bearer auth,
// same request/response shape — but no vision or PDF support. Routing the
// Layout or Image tasks to DeepSeek will fail capability pre-flight; only
// the Proofread task makes sense.
//
// Default models: deepseek-chat (Fast tier, conversational) and
// deepseek-reasoner (Smart tier, longer thinking budget).

using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DotMind.Desktop.Engine.Cloud.Providers;

public sealed class DeepSeekClient : IAiClient
{
    public const string Id = "deepseek";

    private const string Endpoint = "https://api.deepseek.com/v1/chat/completions";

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

    public DeepSeekClient(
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
    public string DisplayName => "DeepSeek";
    public AiCapabilities Capabilities => AiCapabilities.Text;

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
            throw new AiApiException(Id, 0, "DeepSeek API kaliti kiritilmagan. Sozlamalar → AI → DeepSeek.");

        if (content.Any(c => c.Kind != AiContentKind.Text))
            throw new AiApiException(Id, 0,
                "DeepSeek faqat matn qabul qiladi. Layout/Image vazifalarini Anthropic yoki Gemini'ga marshrutlang.");

        var model = tier == AiTier.Smart ? providerSecrets.ModelSmart : providerSecrets.ModelFast;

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
            var messages = new List<MessageRequest>();
            if (!string.IsNullOrEmpty(system))
                messages.Add(new MessageRequest("system", system));
            var userText = string.Concat(content.Select(c => c.Text ?? ""));
            messages.Add(new MessageRequest("user", userText));

            var request = new ChatCompletionsRequest
            {
                Model = model,
                MaxTokens = maxTokens,
                Messages = messages,
            };

            using var http = new HttpRequestMessage(HttpMethod.Post, Endpoint);
            http.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            http.Content = JsonContent.Create(request, options: Json);

            using var resp = await _http.SendAsync(http, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
                throw new AiApiException(Id, (int)resp.StatusCode, body);

            var parsed = JsonSerializer.Deserialize<ChatCompletionsResponse>(body, Json)
                ?? throw new AiApiException(Id, (int)resp.StatusCode, "empty response body");

            var sb = new StringBuilder();
            foreach (var choice in parsed.Choices ?? Array.Empty<Choice>())
            {
                if (choice.Message?.Content is string s) sb.Append(s);
            }
            var text = sb.ToString();
            var inTok = parsed.Usage?.PromptTokens;
            var outTok = parsed.Usage?.CompletionTokens;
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

    // -- Wire types -----------------------------------------------------------

    private sealed class ChatCompletionsRequest
    {
        [JsonPropertyName("model")] public string Model { get; set; } = "";
        [JsonPropertyName("messages")] public List<MessageRequest> Messages { get; set; } = new();
        [JsonPropertyName("max_tokens")] public int MaxTokens { get; set; }
    }

    private sealed record MessageRequest(
        [property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("content")] string Content);

    private sealed class ChatCompletionsResponse
    {
        [JsonPropertyName("choices")] public Choice[]? Choices { get; set; }
        [JsonPropertyName("usage")] public TokenUsage? Usage { get; set; }
    }

    private sealed class Choice
    {
        [JsonPropertyName("message")] public ResponseMessage? Message { get; set; }
    }

    private sealed class ResponseMessage
    {
        [JsonPropertyName("role")] public string Role { get; set; } = "";
        [JsonPropertyName("content")] public string? Content { get; set; }
    }

    private sealed class TokenUsage
    {
        [JsonPropertyName("prompt_tokens")] public int? PromptTokens { get; set; }
        [JsonPropertyName("completion_tokens")] public int? CompletionTokens { get; set; }
    }
}
