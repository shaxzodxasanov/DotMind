// Image-description service backed by Claude vision.
//
// The model receives the image bytes and is asked to return a structured
// JSON description: a short caption (used for the figure label and the
// braille short-form), a long description (used for the .docx description
// file), the prominent objects/colors, and an overall mood tag. The output
// always uses the Smart tier — image-heavy calls benefit most from Opus's
// vision quality, and there is usually a small number of figures per book
// so cost stays bounded.

using System.Text.Json;
using DotMind.Core;

namespace DotMind.Desktop.Engine.Cloud;

public sealed class ClaudeImageService
{
    private const string SystemPrompt = """
        You describe an image for a Uzbek-language document. Return a strict
        JSON object:
        {
          "short_caption": "...",     // one short sentence in Uzbek (Latin)
          "long_description": "...",  // 2–4 sentences in Uzbek (Latin),
                                      // describing scene, layout, important
                                      // objects, and any text shown
          "objects": ["...","..."],   // up to 8 prominent object names in Uzbek
          "colors": ["..."],          // dominant colors in Uzbek
          "mood": "..." | null        // overall mood (optional, Uzbek)
        }
        Rules:
        - Preserve Uzbek-Latin orthography (oʻ, gʻ, ʼ).
        - Be concrete: name positions ("yuqori chap burchakda"), not vibes.
        - If the image contains text, transcribe it inside long_description.
        - Output ONLY the JSON object. No commentary, no markdown fences.
        """;

    private readonly ClaudeClient _client;

    public ClaudeImageService(ClaudeClient client)
    {
        _client = client;
    }

    public async Task<ImageDescription> DescribeAsync(
        byte[] imageBytes, string mediaType, CancellationToken ct = default)
    {
        var content = new[]
        {
            ClaudeClient.Image(imageBytes, mediaType),
            ClaudeClient.Text("Describe this image as the system prompt requires."),
        };
        var json = await _client.CompleteAsync(content, ClaudeTier.Smart, SystemPrompt, maxTokens: 1500, ct);
        return Parse(json);
    }

    private static ImageDescription Parse(string raw)
    {
        var trimmed = StripCodeFence(raw.Trim());
        using var doc = JsonDocument.Parse(trimmed);
        var root = doc.RootElement;

        return new ImageDescription(
            ShortCaption: GetString(root, "short_caption") ?? "",
            LongDescription: GetString(root, "long_description") ?? "",
            Objects: GetStringArray(root, "objects"),
            Colors: GetStringArray(root, "colors"),
            Mood: GetString(root, "mood"));
    }

    private static string? GetString(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static IReadOnlyList<string> GetStringArray(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.Array)
            return Array.Empty<string>();
        var list = new List<string>();
        foreach (var item in v.EnumerateArray())
            if (item.ValueKind == JsonValueKind.String)
                list.Add(item.GetString() ?? "");
        return list;
    }

    private static string StripCodeFence(string s)
    {
        if (s.StartsWith("```"))
        {
            var nl = s.IndexOf('\n');
            if (nl > 0) s = s[(nl + 1)..];
            if (s.EndsWith("```")) s = s[..^3];
            return s.Trim();
        }
        return s;
    }
}
