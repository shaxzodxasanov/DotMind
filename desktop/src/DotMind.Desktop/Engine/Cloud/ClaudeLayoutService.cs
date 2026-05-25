// PDF / image → structured LayoutDocument via Claude vision.
//
// We send the file as a single `document` block (PDFs) or `image` block (single
// images) and instruct Claude to return a JSON layout that maps cleanly onto
// LayoutDocument. The schema lives in the system prompt below — keep it tight,
// otherwise the model invents fields and the parser drifts.
//
// Images embedded inside the PDF cannot come back through Claude (the API
// returns text, not the source bytes), so for now the layout records ImageRefs
// only — actual image extraction is done by a separate PDF pass before this
// service runs. That pass lives in PdfImageExtractor (see #4).

using System.Text;
using System.Text.Json;
using DotMind.Core;

namespace DotMind.Desktop.Engine.Cloud;

public sealed class ClaudeLayoutService
{
    // The full prompt is documented in PdfPromt.md. The short version: produce
    // a DBT-ready (Duxbury Braille Translator) document, not a visual PDF
    // recreation. Reading order matters; visual layout does not. Tables are
    // semantic; images are catalogued with their original names from the PDF;
    // footnotes are preserved as a distinct block type so DocxBuilder can
    // emit native Word footnotes rather than inline text.
    private const string SystemPrompt = """
        You are a document layout analyser preparing a textbook for
        DBT (Duxbury Braille Translator). The output must be braille-ready,
        not a visual recreation of the PDF. Multi-column layouts must be
        flattened into a single logical reading order: title, body, keywords,
        questions, image references, table references. Do not invent text.

        Return a strict JSON object:
        {
          "title": string | null,
          "page_count": integer,
          "blocks": [
            {
              "type": "paragraph" | "h1" | "h2" | "h3" | "bullet" | "numbered"
                      | "table" | "image" | "formula" | "caption" | "footnote"
                      | "page_break",
              "page": integer (1-based),
              "spans": [ { "text": string, "bold": bool, "italic": bool, "underline": bool } ],
              "table_rows": [[[ {span} ]]],           // tables only
              "table_name": string | null,            // e.g. "1.01-jadval" — for tables
              "table_purpose": string | null,         // one-sentence purpose for the meaning file
              "latex": string | null,                 // formulas only — keep terse, used for math braille
              "image_ref": string | null,             // image blocks — id like "p3_fig1"
              "image_original_name": string | null,   // e.g. "1.06-rasm Grafik interfeys"
              "chapter_number": integer | null,       // 1-based chapter
              "chapter_title": string | null,         // e.g. "Kompyuter tizimlari"
              "section_number": integer | null,
              "figure_number": integer | null
            }
          ]
        }

        Rules:
        - Preserve correct reading order — flatten multi-column flows.
        - Style mapping for DOCX: chapter → h1, section → h2, subsection → h3,
          body → paragraph. Use bullet/numbered for lists; never fake lists with
          spacing or tabs.
        - Footnotes go in their own "footnote" blocks (one block per footnote).
        - Tables: keep meaning + row/column structure. Always set `table_name`
          using the source labelling pattern, e.g. "1.01-jadval", "2.03-jadval".
        - Images: copy the source caption number into `image_original_name`,
          e.g. "1.06-rasm Grafik interfeys". When the caption is missing, use
          "<chapter>.<figure>-rasm".
        - Formulas: keep `latex` minimal and unambiguous (the host app converts
          it to Russian-braille via liblouis ru-math.ctb).
        - Carry the latest chapter/section number/title forward onto each block.
        - Output ONLY the JSON object. No markdown fences, no commentary.
        """;

    private readonly ClaudeClient _client;

    public ClaudeLayoutService(ClaudeClient client)
    {
        _client = client;
    }

    /// <summary>
    /// Convert a PDF byte stream to a structured layout. The Smart tier (Opus)
    /// is used by default because layout extraction quality matters more than
    /// per-call cost — a misread heading cascades through the whole pipeline.
    /// </summary>
    public async Task<LayoutDocument> ExtractFromPdfAsync(
        byte[] pdfBytes,
        IReadOnlyList<ExtractedImage>? preExtractedImages = null,
        CancellationToken ct = default)
    {
        var blocks = new[]
        {
            ClaudeClient.Pdf(pdfBytes),
            ClaudeClient.Text("Analyse this document and return the JSON layout described in the system prompt."),
        };

        var json = await _client.CompleteAsync(blocks, ClaudeTier.Smart, SystemPrompt, maxTokens: 32000, ct);
        return ParseLayout(json, preExtractedImages ?? Array.Empty<ExtractedImage>(), "claude-vision");
    }

    /// <summary>
    /// Convert a single image (PNG/JPG) to a structured layout. Less common —
    /// most use the PDF path — but useful when the user uploads a scanned page
    /// as a standalone image.
    /// </summary>
    public async Task<LayoutDocument> ExtractFromImageAsync(
        byte[] imageBytes, string mediaType, CancellationToken ct = default)
    {
        var blocks = new[]
        {
            ClaudeClient.Image(imageBytes, mediaType),
            ClaudeClient.Text("Analyse this scanned page and return the JSON layout described in the system prompt."),
        };

        var json = await _client.CompleteAsync(blocks, ClaudeTier.Smart, SystemPrompt, maxTokens: 16000, ct);
        return ParseLayout(json, Array.Empty<ExtractedImage>(), "claude-vision");
    }

    // -- Parsing -------------------------------------------------------------

    private static LayoutDocument ParseLayout(
        string raw, IReadOnlyList<ExtractedImage> images, string extractedBy)
    {
        // Claude sometimes wraps the JSON in ```json fences despite instructions.
        var trimmed = StripCodeFence(raw.Trim());

        using var doc = JsonDocument.Parse(trimmed);
        var root = doc.RootElement;

        var title = root.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String
            ? t.GetString() : null;
        var pageCount = root.TryGetProperty("page_count", out var pc) ? pc.GetInt32() : 0;

        var blocks = new List<LayoutBlock>();
        if (root.TryGetProperty("blocks", out var blocksEl) && blocksEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var b in blocksEl.EnumerateArray())
                blocks.Add(ParseBlock(b));
        }

        return new LayoutDocument(title, blocks, images, pageCount, extractedBy);
    }

    private static LayoutBlock ParseBlock(JsonElement el)
    {
        var type = ParseType(GetString(el, "type") ?? "paragraph");
        var page = el.TryGetProperty("page", out var p) ? p.GetInt32() : 0;
        var spans = ParseSpans(el);

        IReadOnlyList<IReadOnlyList<IReadOnlyList<TextSpan>>>? rows = null;
        if (type == BlockType.Table && el.TryGetProperty("table_rows", out var rowsEl) && rowsEl.ValueKind == JsonValueKind.Array)
            rows = ParseTable(rowsEl);

        return new LayoutBlock(
            Type: type,
            Spans: spans,
            TableRows: rows,
            ImageRef: GetString(el, "image_ref"),
            ImageOriginalName: GetString(el, "image_original_name"),
            TableName: GetString(el, "table_name"),
            TablePurpose: GetString(el, "table_purpose"),
            ChapterTitle: GetString(el, "chapter_title"),
            Latex: GetString(el, "latex"),
            Page: page,
            ChapterNumber: GetNullableInt(el, "chapter_number"),
            SectionNumber: GetNullableInt(el, "section_number"),
            FigureNumber: GetNullableInt(el, "figure_number"));
    }

    private static IReadOnlyList<TextSpan> ParseSpans(JsonElement parent)
    {
        if (!parent.TryGetProperty("spans", out var spansEl) || spansEl.ValueKind != JsonValueKind.Array)
            return Array.Empty<TextSpan>();
        var list = new List<TextSpan>();
        foreach (var s in spansEl.EnumerateArray())
        {
            var text = GetString(s, "text") ?? "";
            var bold = s.TryGetProperty("bold", out var b) && b.ValueKind == JsonValueKind.True;
            var italic = s.TryGetProperty("italic", out var i) && i.ValueKind == JsonValueKind.True;
            var underline = s.TryGetProperty("underline", out var u) && u.ValueKind == JsonValueKind.True;
            list.Add(new TextSpan(text, bold, italic, underline));
        }
        return list;
    }

    private static IReadOnlyList<IReadOnlyList<IReadOnlyList<TextSpan>>> ParseTable(JsonElement rowsEl)
    {
        var rows = new List<IReadOnlyList<IReadOnlyList<TextSpan>>>();
        foreach (var row in rowsEl.EnumerateArray())
        {
            var cells = new List<IReadOnlyList<TextSpan>>();
            foreach (var cell in row.EnumerateArray())
            {
                var spans = new List<TextSpan>();
                foreach (var span in cell.EnumerateArray())
                {
                    var text = GetString(span, "text") ?? "";
                    var bold = span.TryGetProperty("bold", out var b) && b.ValueKind == JsonValueKind.True;
                    var italic = span.TryGetProperty("italic", out var i) && i.ValueKind == JsonValueKind.True;
                    spans.Add(new TextSpan(text, bold, italic));
                }
                cells.Add(spans);
            }
            rows.Add(cells);
        }
        return rows;
    }

    private static BlockType ParseType(string s) => s.ToLowerInvariant() switch
    {
        "h1" or "heading1" => BlockType.Heading1,
        "h2" or "heading2" => BlockType.Heading2,
        "h3" or "heading3" => BlockType.Heading3,
        "bullet" or "bullet_item" => BlockType.BulletItem,
        "numbered" or "numbered_item" => BlockType.NumberedItem,
        "table" => BlockType.Table,
        "image" or "figure" => BlockType.Image,
        "formula" or "equation" => BlockType.Formula,
        "caption" => BlockType.Caption,
        "footnote" or "snoska" => BlockType.Footnote,
        "page_break" or "pagebreak" => BlockType.PageBreak,
        _ => BlockType.Paragraph,
    };

    private static string? GetString(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? GetNullableInt(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;

    private static string StripCodeFence(string s)
    {
        if (s.StartsWith("```"))
        {
            // ```json\n...\n```
            var firstNl = s.IndexOf('\n');
            if (firstNl > 0) s = s[(firstNl + 1)..];
            if (s.EndsWith("```")) s = s[..^3];
            return s.Trim();
        }
        return s;
    }
}
