// Per-kod bloki uchun AI tushuntirgich — Settings → AI → Vazifa marshrutlash
// → Code sozlamasi orqali tanlangan provayder bilan ishlaydi.
//
// AI ga kodning to'liq matnini + tilini + mavzu kontekstini jo'natamiz;
// natijada qisqa o'zbekcha tushuntirish — kod nima qiladi, qaysi muhim
// belgilar/funksiyalardan iborat. CodeExtractor bu matnni har kod faylining
// metadata header'ining ostida, tilning komment sintaksisida yozadi.
//
// Fast tier — kichik kontekst, tezroq javob.

using System.Text;
using System.Text.Json;

namespace DotMind.Desktop.Engine.Cloud;

public sealed record CodeExplanation(
    string Summary,
    IReadOnlyList<string> KeyConcepts);

public sealed class CodeService
{
    private const string SystemPrompt = """
        Sen o'zbek tilidagi darslikdan olingan dasturlash kod bloki uchun
        qisqa tushuntirish yozasan. Faqat JSON qaytar:
        {
          "summary": "...",                // 1-3 jumla — kod nima qiladi
          "key_concepts": ["...","..."]    // ko'pi bilan 4 ta kalit tushuncha
                                           // (operator, struktura, funksiya nomi)
        }
        Qoidalar:
        - O'zbek (Lotin) imlosini saqlang.
        - Tushuntirish sodda, o'rtacha o'quvchi tushunadigan darajada.
        - Faqat JSON, markdown yoki ortiqcha izohsiz.
        """;

    private readonly AiClientFactory _factory;

    public CodeService(AiClientFactory factory)
    {
        _factory = factory;
    }

    public bool IsConfigured => _factory.For(AiTask.Code).IsConfigured;

    public async Task<CodeExplanation> ExplainAsync(
        string codeBody,
        string? language,
        string? bookTitle,
        string? chapterTitle,
        string? topic,
        CancellationToken ct = default)
    {
        var client = _factory.For(AiTask.Code);
        if ((client.Capabilities & AiCapabilities.Text) != AiCapabilities.Text)
            throw new AiApiException(
                client.ProviderId, 0,
                $"{client.DisplayName} matnli vazifalarni qo'llab-quvvatlamaydi. Sozlamalardan Code vazifasini boshqa provayderga marshrutlang.");

        var userBuilder = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(bookTitle))    userBuilder.AppendLine($"Kitob: {bookTitle}");
        if (!string.IsNullOrWhiteSpace(chapterTitle)) userBuilder.AppendLine($"Bob: {chapterTitle}");
        if (!string.IsNullOrWhiteSpace(topic))        userBuilder.AppendLine($"Mavzu: {topic}");
        if (!string.IsNullOrWhiteSpace(language))     userBuilder.AppendLine($"Til: {language}");
        userBuilder.AppendLine();
        userBuilder.AppendLine("Kod:");
        userBuilder.AppendLine(codeBody);

        var content = new[] { AiContent.ForText(userBuilder.ToString()) };
        var json = await client.CompleteAsync(content, AiTier.Fast, SystemPrompt, maxTokens: 500, ct);
        return Parse(json);
    }

    private static CodeExplanation Parse(string raw)
    {
        var trimmed = StripCodeFence(raw.Trim());
        using var doc = JsonDocument.Parse(trimmed);
        var root = doc.RootElement;
        return new CodeExplanation(
            Summary: GetString(root, "summary") ?? "",
            KeyConcepts: GetStringArray(root, "key_concepts"));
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
