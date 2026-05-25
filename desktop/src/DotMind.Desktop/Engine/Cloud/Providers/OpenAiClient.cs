// OpenAI Chat Completions client.
//
// Hits api.openai.com/v1/chat/completions with Bearer auth. Supports text +
// image input (image goes inline as a data: URI inside an `image_url` part).
// PDF is NOT supported via this endpoint — the Files API + Responses API is
// a separate path and not worth the complexity for this app. Layout PDF
// extraction routed to OpenAI will fail capability pre-flight upstream.
//
// Tier routing maps to whichever model the user has configured in
// providers["openai"].ModelFast / ModelSmart. Defaults: gpt-4o-mini and
// gpt-4o respectively.

using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DotMind.Desktop.Engine.Cloud.Providers;

public sealed class OpenAiClient : IAiClient
{
    public const string Id = "openai";

    private const string Endpoint = "https://api.openai.com/v1/chat/completions";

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

    public OpenAiClient(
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
    public string DisplayName => "OpenAI ChatGPT";
    public AiCapabilities Capabilities => AiCapabilities.Text | AiCapabilities.Image;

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
            throw new AiApiException(Id, 0, "OpenAI API kaliti kiritilmagan. Sozlamalar → AI → OpenAI.");

        var model = tier == AiTier.Smart ? providerSecrets.ModelSmart : providerSecrets.ModelFast;

        // Pre-flight quota check — if the request is estimated to break the
        // user's known limits, ask before sending.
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
                messages.Add(new MessageRequest("system", new[] { TextPart(system) }));
            messages.Add(new MessageRequest("user", content.Select(ToPart).ToArray()));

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

    private static MessageContentPart TextPart(string text) =>
        new() { Type = "text", Text = text };

    private static MessageContentPart ToPart(AiContent c) => c.Kind switch
    {
        AiContentKind.Text => new MessageContentPart { Type = "text", Text = c.Text },
        AiContentKind.Image => new MessageContentPart
        {
            Type = "image_url",
            ImageUrl = new ImageUrl
            {
                // OpenAI accepts data: URIs inline; no separate upload needed for
                // images at this size class.
                Url = $"data:{c.MediaType ?? "image/png"};base64,{Convert.ToBase64String(c.Bytes ?? Array.Empty<byte>())}",
            },
        },
        AiContentKind.Pdf => throw new AiApiException(Id, 0,
            "OpenAI Chat Completions endpoint PDF qabul qilmaydi. Sozlamalardan Layout vazifasini Anthropic yoki Gemini'ga marshrutlang."),
        _ => throw new InvalidOperationException("Noma'lum AiContent turi: " + c.Kind),
    };

    // -- Wire types -----------------------------------------------------------

    private sealed class ChatCompletionsRequest
    {
        [JsonPropertyName("model")] public string Model { get; set; } = "";
        [JsonPropertyName("messages")] public List<MessageRequest> Messages { get; set; } = new();
        [JsonPropertyName("max_tokens")] public int MaxTokens { get; set; }
    }

    private sealed record MessageRequest(
        [property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("content")] IReadOnlyList<MessageContentPart> Content);

    private sealed class MessageContentPart
    {
        [JsonPropertyName("type")] public string Type { get; set; } = "text";
        [JsonPropertyName("text")] public string? Text { get; set; }
        [JsonPropertyName("image_url")] public ImageUrl? ImageUrl { get; set; }
    }

    private sealed class ImageUrl
    {
        [JsonPropertyName("url")] public string Url { get; set; } = "";
    }

    private sealed class ChatCompletionsResponse
    {
        [JsonPropertyName("choices")] public Choice[]? Choices { get; set; }
        [JsonPropertyName("usage")] public TokenUsage? Usage { get; set; }
    }

    private sealed class Choice
    {
        [JsonPropertyName("message")] public ResponseMessage? Message { get; set; }
        [JsonPropertyName("finish_reason")] public string? FinishReason { get; set; }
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
        [JsonPropertyName("total_tokens")] public int? TotalTokens { get; set; }
    }
}
