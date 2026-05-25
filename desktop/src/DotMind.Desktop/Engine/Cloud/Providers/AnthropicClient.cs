// Anthropic Messages API client.
//
// We hit the v1/messages endpoint with either text-only or multimodal content
// (PDFs as `document` blocks, images as `image` blocks). The fast/smart model
// names come from the secret store (providers["anthropic"].ModelFast/Smart).
//
// On HTTP failure we surface an AiApiException with the upstream error text
// so the caller can decide whether to retry, downgrade, or fall back to the
// offline stub. There is no client-side retry loop on purpose — silent retries
// of expensive API calls have a way of producing surprise bills.

using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DotMind.Desktop.Engine.Cloud.Providers;

public sealed class AnthropicClient : IAiClient
{
    public const string Id = "anthropic";

    private const string Endpoint = "https://api.anthropic.com/v1/messages";
    private const string ApiVersion = "2023-06-01";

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

    public AnthropicClient(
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
        // No per-request timeout: a multi-page PDF through Claude vision can
        // legitimately take 5-10+ minutes, and the old 5-minute cap was
        // hitting users on the first real document. Cancellation is driven
        // by the CancellationToken (the UI's Cancel button) instead.
        _http = http ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
    }

    public string ProviderId => Id;
    public string DisplayName => "Anthropic Claude";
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
            throw new AiApiException(Id, 0, "Anthropic API kaliti kiritilmagan. Sozlamalar → AI → Anthropic.");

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

        var wireBlocks = content.Select(ToWire).ToList();

        using var trace = _trace?.Begin(_task, Id, DisplayName, model, tier, content, system);
        try
        {
            var request = new MessagesRequest
            {
                Model = model,
                MaxTokens = maxTokens,
                System = system,
                Messages = [new MessageRequest("user", wireBlocks)],
            };

            using var http = new HttpRequestMessage(HttpMethod.Post, Endpoint);
            http.Headers.Add("x-api-key", apiKey);
            http.Headers.Add("anthropic-version", ApiVersion);
            http.Content = JsonContent.Create(request, options: Json);

            using var resp = await _http.SendAsync(http, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
                throw new AiApiException(Id, (int)resp.StatusCode, body);

            var parsed = JsonSerializer.Deserialize<MessagesResponse>(body, Json)
                ?? throw new AiApiException(Id, (int)resp.StatusCode, "empty response body");

            var sb = new StringBuilder();
            foreach (var block in parsed.Content ?? Array.Empty<ResponseBlock>())
            {
                if (block.Type == "text" && block.Text is not null)
                    sb.Append(block.Text);
            }
            var text = sb.ToString();
            var inTok = parsed.Usage?.InputTokens;
            var outTok = parsed.Usage?.OutputTokens;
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

    private static ContentBlock ToWire(AiContent c) => c.Kind switch
    {
        AiContentKind.Text => new ContentBlock { Type = "text", Text = c.Text },
        AiContentKind.Pdf => new ContentBlock
        {
            Type = "document",
            Source = new ContentSource
            {
                Type = "base64",
                MediaType = c.MediaType ?? "application/pdf",
                Data = Convert.ToBase64String(c.Bytes ?? Array.Empty<byte>()),
            },
        },
        AiContentKind.Image => new ContentBlock
        {
            Type = "image",
            Source = new ContentSource
            {
                Type = "base64",
                MediaType = c.MediaType ?? "image/png",
                Data = Convert.ToBase64String(c.Bytes ?? Array.Empty<byte>()),
            },
        },
        _ => throw new InvalidOperationException("Noma'lum AiContent turi: " + c.Kind),
    };

    // -- Wire types -----------------------------------------------------------

    private sealed class ContentBlock
    {
        [JsonPropertyName("type")] public string Type { get; set; } = "text";
        [JsonPropertyName("text")] public string? Text { get; set; }
        [JsonPropertyName("source")] public ContentSource? Source { get; set; }
    }

    private sealed class ContentSource
    {
        [JsonPropertyName("type")] public string Type { get; set; } = "base64";
        [JsonPropertyName("media_type")] public string MediaType { get; set; } = "";
        [JsonPropertyName("data")] public string Data { get; set; } = "";
    }

    private sealed class MessagesRequest
    {
        [JsonPropertyName("model")] public string Model { get; set; } = "";
        [JsonPropertyName("max_tokens")] public int MaxTokens { get; set; }
        [JsonPropertyName("system")] public string? System { get; set; }
        [JsonPropertyName("messages")] public List<MessageRequest> Messages { get; set; } = new();
    }

    private sealed record MessageRequest(
        [property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("content")] IReadOnlyList<ContentBlock> Content);

    private sealed class MessagesResponse
    {
        [JsonPropertyName("content")] public ResponseBlock[]? Content { get; set; }
        [JsonPropertyName("stop_reason")] public string? StopReason { get; set; }
        [JsonPropertyName("usage")] public TokenUsage? Usage { get; set; }
    }

    private sealed class ResponseBlock
    {
        [JsonPropertyName("type")] public string Type { get; set; } = "";
        [JsonPropertyName("text")] public string? Text { get; set; }
    }

    private sealed class TokenUsage
    {
        [JsonPropertyName("input_tokens")] public int? InputTokens { get; set; }
        [JsonPropertyName("output_tokens")] public int? OutputTokens { get; set; }
    }
}
