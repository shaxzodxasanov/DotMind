// Minimal Anthropic Messages API client.
//
// We hit the v1/messages endpoint with either text-only or multimodal content
// (PDFs as `document` blocks, images as `image` blocks). Two model tiers are
// supported and routed automatically:
//
//   "fast"  — claude-sonnet-4-6  → proofreading, table linearisation, etc.
//   "smart" — claude-opus-4-7    → formulas, scientific terms, vision-heavy.
//
// On HTTP failure we surface a ClaudeApiException with the upstream error text
// so the caller can decide whether to retry, downgrade, or fall back to the
// offline stub. There is no client-side retry loop on purpose — silent retries
// of expensive API calls have a way of producing surprise bills.

using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DotMind.Desktop.Engine.Cloud;

public enum ClaudeTier
{
    /// <summary>Sonnet — cheaper, fast enough for proofreading.</summary>
    Fast,
    /// <summary>Opus — used for formulas, scientific terms, and vision-heavy work.</summary>
    Smart,
}

public sealed class ClaudeApiException : Exception
{
    public int StatusCode { get; }
    public ClaudeApiException(int statusCode, string message) : base(message)
    {
        StatusCode = statusCode;
    }
}

public sealed class ClaudeClient
{
    private const string Endpoint = "https://api.anthropic.com/v1/messages";
    private const string ApiVersion = "2023-06-01";

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private readonly SecretStore _secrets;
    private readonly HttpClient _http;

    public ClaudeClient(SecretStore secrets, HttpClient? http = null)
    {
        _secrets = secrets;
        // No per-request timeout: a multi-page PDF through Claude vision can
        // legitimately take 5-10+ minutes, and the old 5-minute cap was
        // hitting users on the first real document. Cancellation is driven
        // by the CancellationToken (the UI's Cancel button) instead.
        _http = http ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
    }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_secrets.Get().ClaudeApiKey);

    /// <summary>
    /// Send a multi-block message and return the assistant's text reply
    /// (concatenated across all returned text blocks).
    /// </summary>
    public async Task<string> CompleteAsync(
        IReadOnlyList<ContentBlock> content,
        ClaudeTier tier = ClaudeTier.Fast,
        string? system = null,
        int maxTokens = 4096,
        CancellationToken ct = default)
    {
        var secrets = _secrets.Get();
        if (string.IsNullOrWhiteSpace(secrets.ClaudeApiKey))
            throw new ClaudeApiException(0, "Claude API key is not configured. Open Settings → Claude API key.");

        var model = tier == ClaudeTier.Smart
            ? secrets.ClaudeModelSmart
            : secrets.ClaudeModelFast;

        var request = new MessagesRequest
        {
            Model = model,
            MaxTokens = maxTokens,
            System = system,
            Messages = [new MessageRequest("user", content)],
        };

        using var http = new HttpRequestMessage(HttpMethod.Post, Endpoint);
        http.Headers.Add("x-api-key", secrets.ClaudeApiKey);
        http.Headers.Add("anthropic-version", ApiVersion);
        http.Content = JsonContent.Create(request, options: Json);

        using var resp = await _http.SendAsync(http, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            throw new ClaudeApiException((int)resp.StatusCode, body);

        var parsed = JsonSerializer.Deserialize<MessagesResponse>(body, Json)
            ?? throw new ClaudeApiException((int)resp.StatusCode, "empty response body");

        var sb = new StringBuilder();
        foreach (var block in parsed.Content ?? Array.Empty<ResponseBlock>())
        {
            if (block.Type == "text" && block.Text is not null)
                sb.Append(block.Text);
        }
        return sb.ToString();
    }

    // -- Content-block helpers ------------------------------------------------

    public static ContentBlock Text(string text) =>
        new() { Type = "text", Text = text };

    public static ContentBlock Pdf(byte[] bytes) =>
        new()
        {
            Type = "document",
            Source = new ContentSource
            {
                Type = "base64",
                MediaType = "application/pdf",
                Data = Convert.ToBase64String(bytes),
            },
        };

    public static ContentBlock Image(byte[] bytes, string mediaType) =>
        new()
        {
            Type = "image",
            Source = new ContentSource
            {
                Type = "base64",
                MediaType = mediaType,
                Data = Convert.ToBase64String(bytes),
            },
        };

    // -- Wire types -----------------------------------------------------------

    public sealed class ContentBlock
    {
        [JsonPropertyName("type")] public string Type { get; set; } = "text";
        [JsonPropertyName("text")] public string? Text { get; set; }
        [JsonPropertyName("source")] public ContentSource? Source { get; set; }
    }

    public sealed class ContentSource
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
    }

    private sealed class ResponseBlock
    {
        [JsonPropertyName("type")] public string Type { get; set; } = "";
        [JsonPropertyName("text")] public string? Text { get; set; }
    }
}
