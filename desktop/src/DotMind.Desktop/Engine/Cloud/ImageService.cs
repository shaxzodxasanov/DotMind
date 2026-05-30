// Image-description service backed by the AI provider routed for the Image
// task (Settings → AI → Vazifa marshrutlash → Image).
//
// The model receives the image bytes and is asked to return a structured
// JSON description: a short caption (used for the figure label and the
// braille short-form), a long description (used for the .docx description
// file), the prominent objects/colors, and an overall mood tag. The output
// always uses the Smart tier — image-heavy calls benefit most from the
// stronger model, and there is usually a small number of figures per book
// so cost stays bounded.

using System.Text.Json;
using DotMind.Core;

namespace DotMind.Desktop.Engine.Cloud;

public sealed class ImageService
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

    private readonly AiClientFactory _factory;

    public ImageService(AiClientFactory factory)
    {
        _factory = factory;
    }

    public async Task<ImageDescription> DescribeAsync(
        byte[] imageBytes, string mediaType, string? fileName = null, CancellationToken ct = default)
    {
        // Prefer the routed Image provider; fall back to any configured
        // provider that can see images when the routed one can't.
        var client = _factory.For(AiTask.Image, AiCapabilities.Image);
        if ((client.Capabilities & AiCapabilities.Image) != AiCapabilities.Image)
            throw new AiApiException(
                client.ProviderId, 0,
                $"{client.DisplayName} rasmlarni tahlil qila olmaydi. Sozlamalardan Image vazifasini boshqa provayderga marshrutlang.");

        var content = new[]
        {
            AiContent.ForImage(imageBytes, mediaType, fileName),
            AiContent.ForText("Describe this image as the system prompt requires."),
        };
        var json = await client.CompleteAsync(content, AiTier.Smart, SystemPrompt, maxTokens: 1500, ct);
        return Parse(json);
    }

    /// <summary>True when the routed Image provider has an API key configured.</summary>
    public bool IsConfigured => _factory.For(AiTask.Image).IsConfigured;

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
