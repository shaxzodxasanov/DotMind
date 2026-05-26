// Per-jadval ta'lim maqsadi servisi — Settings → AI → Vazifa marshrutlash →
// Table sozlamasi orqali tanlangan provayder bilan ishlaydi.
//
// AI ga jadvalning matnli ko'rinishini (yarim chiziqlarga ajratilgan
// linearizatsiya) + atrofdagi mavzu/kontekstni jo'natamiz; javob — bitta JSON
// obyekt: maqsad, kalit tushunchalar va o'qituvchi uchun ta'kidlash kerakli
// nuqtalar. Fast tier — kichik, matnga oid vazifa, smart kerak emas.
//
// Bu servis ixtiyoriy: TableExtractor uni faqat berilganda chaqiradi va
// natijani _meaning.txt'ga qo'shadi.

using System.Text;
using System.Text.Json;

namespace DotMind.Desktop.Engine.Cloud;

public sealed record TableExplanation(
    string Purpose,
    IReadOnlyList<string> KeyConcepts,
    IReadOnlyList<string> TeacherNotes);

public sealed class TableService
{
    private const string SystemPrompt = """
        Sen o'zbek tilidagi darslikdan ajratib olingan jadvalga ta'lim
        maqsadini tushuntirib beruvchi yordamchisan. Faqat JSON qaytar:
        {
          "purpose": "...",                  // 1-2 jumla — jadval nimani
                                             // tushuntiradi va nima uchun.
          "key_concepts": ["...","..."],     // ko'pi bilan 5 ta tushuncha
          "teacher_notes": ["...","..."]     // ko'pi bilan 3 ta og'zaki izoh,
                                             // ko'r o'quvchi uchun nima muhim
        }
        Qoidalar:
        - O'zbek (Lotin) imlosini saqlang (oʻ, gʻ, ʼ).
        - Tushunchalar qisqa, taroziga olingan bo'lsin.
        - Faqat JSON, hech qanday markdown yoki sharhsiz.
        """;

    private readonly AiClientFactory _factory;

    public TableService(AiClientFactory factory)
    {
        _factory = factory;
    }

    public bool IsConfigured => _factory.For(AiTask.Table).IsConfigured;

    public async Task<TableExplanation> ExplainAsync(
        string tableName,
        string tableLinearised,
        string? bookTitle,
        string? chapterTitle,
        string? topic,
        string? surroundingProse,
        CancellationToken ct = default)
    {
        var client = _factory.For(AiTask.Table);
        if ((client.Capabilities & AiCapabilities.Text) != AiCapabilities.Text)
            throw new AiApiException(
                client.ProviderId, 0,
                $"{client.DisplayName} matnli vazifalarni qo'llab-quvvatlamaydi. Sozlamalardan Table vazifasini boshqa provayderga marshrutlang.");

        var userBuilder = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(bookTitle))    userBuilder.AppendLine($"Kitob: {bookTitle}");
        if (!string.IsNullOrWhiteSpace(chapterTitle)) userBuilder.AppendLine($"Bob: {chapterTitle}");
        if (!string.IsNullOrWhiteSpace(topic))        userBuilder.AppendLine($"Mavzu: {topic}");
        userBuilder.AppendLine($"Jadval: {tableName}");
        userBuilder.AppendLine();
        userBuilder.AppendLine("Jadval tuzilishi:");
        userBuilder.AppendLine(tableLinearised);
        if (!string.IsNullOrWhiteSpace(surroundingProse))
        {
            userBuilder.AppendLine();
            userBuilder.AppendLine("Atrofdagi matn:");
            userBuilder.AppendLine(surroundingProse);
        }

        var content = new[]
        {
            AiContent.ForText(userBuilder.ToString()),
        };

        var json = await client.CompleteAsync(content, AiTier.Fast, SystemPrompt, maxTokens: 600, ct);
        return Parse(json);
    }

    private static TableExplanation Parse(string raw)
    {
        var trimmed = StripCodeFence(raw.Trim());
        using var doc = JsonDocument.Parse(trimmed);
        var root = doc.RootElement;
        return new TableExplanation(
            Purpose: GetString(root, "purpose") ?? "",
            KeyConcepts: GetStringArray(root, "key_concepts"),
            TeacherNotes: GetStringArray(root, "teacher_notes"));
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
