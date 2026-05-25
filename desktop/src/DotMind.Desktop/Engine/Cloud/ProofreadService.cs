// Document proofreading via the AI provider routed for the Proofread task.
//
// We send the document's blocks (paragraphs + headings + tables linearised +
// formulas) as a numbered list and ask the model to return a JSON array of
// issues. Each issue includes the original text, the suggested replacement,
// a short explanation in Uzbek, and the index of the block it came from so
// the UI can highlight it in place.
//
// Tier routing: blocks containing formulas, math operators, or detected
// scientific notation route to Smart. Everything else routes to Fast. The
// decision happens on the client side rather than letting the model
// self-route — that way the bill is predictable.
//
// AutoApply mode replaces the original text inline; the report is returned
// regardless so the user can audit what changed.

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DotMind.Core;

namespace DotMind.Desktop.Engine.Cloud;

public sealed class ProofreadService
{
    private const string SystemPromptFast = """
        You are a copy-editor for Uzbek-language document content. The input
        is a numbered list of text blocks. Return a JSON array of issues you
        find. Each issue is:
        {
          "block_index": integer (matches the input numbering),
          "kind": "spelling" | "grammar" | "layout" | "other",
          "original": "...",
          "suggestion": "...",
          "explanation": "..."   // one short sentence in Uzbek (Latin script)
        }
        Rules:
        - Only flag genuine errors. Do not paraphrase good prose.
        - Preserve the writer's voice and Uzbek-Latin orthography (oʻ, gʻ, ʼ).
        - Output ONLY the JSON array. No commentary, no markdown fences.
        """;

    private const string SystemPromptSmart = """
        You are a technical copy-editor for Uzbek-language document content
        that may contain math formulas and scientific terms. The input is a
        numbered list of text blocks. Return a JSON array of issues. Each
        issue is:
        {
          "block_index": integer (matches the input numbering),
          "kind": "spelling" | "grammar" | "math" | "scientific_term" | "layout" | "other",
          "original": "...",
          "suggestion": "...",        // for math, include the corrected LaTeX
          "explanation": "..."        // one short sentence in Uzbek (Latin)
        }
        Rules:
        - Verify formulas for notation, operator placement, missing arguments.
        - Verify scientific terminology against accepted Uzbek/Russian usage.
        - Preserve Uzbek-Latin orthography (oʻ, gʻ, ʼ).
        - Output ONLY the JSON array. No commentary, no markdown fences.
        """;

    private static readonly Regex MathHint = new(
        @"[\\\$\^\_]|\b(integral|derivative|sin|cos|tan|log|sqrt|formula|equation|theorem|tenglama|integralni|hosila)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly AiClientFactory _factory;

    public ProofreadService(AiClientFactory factory)
    {
        _factory = factory;
    }

    /// <summary>
    /// Run the proofread pass over the given layout. When <paramref name="autoApply"/>
    /// is true the returned LayoutDocument has the suggestions applied; otherwise
    /// it equals the input and the caller is expected to apply selectively.
    /// </summary>
    public async Task<(LayoutDocument Layout, ProofreadReport Report)> ProofreadAsync(
        LayoutDocument layout, bool autoApply, CancellationToken ct = default)
    {
        var blockTexts = new List<(int Index, string Text)>();
        for (int i = 0; i < layout.Blocks.Count; i++)
        {
            var b = layout.Blocks[i];
            var text = SerialiseBlock(b);
            if (!string.IsNullOrWhiteSpace(text)) blockTexts.Add((i, text));
        }
        if (blockTexts.Count == 0)
            return (layout, new ProofreadReport(Array.Empty<ProofreadIssue>(), autoApply, "none"));

        // Split blocks into fast vs smart bins based on math heuristics. Each
        // bin is a separate AI call so the bill stays predictable.
        var smartBin = new List<(int Index, string Text)>();
        var fastBin = new List<(int Index, string Text)>();
        foreach (var bt in blockTexts)
        {
            if (LooksLikeMath(layout.Blocks[bt.Index], bt.Text))
                smartBin.Add(bt);
            else
                fastBin.Add(bt);
        }

        var client = _factory.For(AiTask.Proofread);
        var issues = new List<ProofreadIssue>();
        var modelTag = new StringBuilder();
        if (fastBin.Count > 0)
        {
            var part = await RunBinAsync(client, fastBin, AiTier.Fast, SystemPromptFast, layout, ct);
            issues.AddRange(part);
            modelTag.Append(client.ModelFor(AiTier.Fast)).Append(' ');
        }
        if (smartBin.Count > 0)
        {
            var part = await RunBinAsync(client, smartBin, AiTier.Smart, SystemPromptSmart, layout, ct);
            issues.AddRange(part);
            modelTag.Append(client.ModelFor(AiTier.Smart));
        }

        var nextLayout = autoApply ? ApplyAll(layout, issues) : layout;
        var report = new ProofreadReport(issues, autoApply, modelTag.ToString().Trim());
        return (nextLayout, report);
    }

    private static async Task<List<ProofreadIssue>> RunBinAsync(
        IAiClient client,
        List<(int Index, string Text)> bin,
        AiTier tier,
        string systemPrompt,
        LayoutDocument layout,
        CancellationToken ct)
    {
        var sb = new StringBuilder();
        foreach (var (idx, text) in bin)
        {
            sb.Append('[').Append(idx).Append("] ").Append(text).Append('\n');
        }

        var content = new[] { AiContent.ForText(sb.ToString()) };
        var json = await client.CompleteAsync(content, tier, systemPrompt, maxTokens: 8000, ct);
        return ParseIssues(json, layout);
    }

    private static List<ProofreadIssue> ParseIssues(string raw, LayoutDocument layout)
    {
        var trimmed = StripCodeFence(raw.Trim());
        var list = new List<ProofreadIssue>();
        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                var idx = el.TryGetProperty("block_index", out var bi) ? bi.GetInt32() : -1;
                var kind = ParseKind(GetString(el, "kind"));
                var original = GetString(el, "original") ?? "";
                var suggestion = GetString(el, "suggestion") ?? "";
                var explanation = GetString(el, "explanation") ?? "";
                var page = idx >= 0 && idx < layout.Blocks.Count ? layout.Blocks[idx].Page : 0;
                list.Add(new ProofreadIssue(kind, original, suggestion, explanation, idx, page));
            }
        }
        catch (JsonException)
        {
            // The model returned malformed JSON — surface as a single layout
            // note rather than failing the whole proofread.
            list.Add(new ProofreadIssue(
                IssueKind.Other,
                Original: "",
                Suggestion: "",
                Explanation: "AI'dan kelgan javob JSON sifatida o'qilmadi.",
                BlockIndex: -1,
                Page: 0));
        }
        return list;
    }

    public static LayoutDocument ApplyAll(LayoutDocument layout, IReadOnlyList<ProofreadIssue> issues)
        => ApplySelected(layout, issues, Enumerable.Range(0, issues.Count));

    public static LayoutDocument ApplySelected(
        LayoutDocument layout, IReadOnlyList<ProofreadIssue> issues, IEnumerable<int> indices)
    {
        var blocks = layout.Blocks.ToList();
        foreach (var i in indices)
        {
            if (i < 0 || i >= issues.Count) continue;
            var issue = issues[i];
            if (issue.BlockIndex < 0 || issue.BlockIndex >= blocks.Count) continue;
            if (string.IsNullOrEmpty(issue.Original) || string.IsNullOrEmpty(issue.Suggestion)) continue;

            var block = blocks[issue.BlockIndex];
            var newSpans = block.Spans
                .Select(s => s with { Text = s.Text.Replace(issue.Original, issue.Suggestion) })
                .ToList();
            blocks[issue.BlockIndex] = block with { Spans = newSpans };
        }
        return layout with { Blocks = blocks };
    }

    // -- helpers --------------------------------------------------------------

    private static string SerialiseBlock(LayoutBlock b)
    {
        if (b.Type == BlockType.Table) return ""; // tables are handled by their own pipeline
        if (b.Type == BlockType.Image) return "";
        if (b.Type == BlockType.PageBreak) return "";
        if (b.Type == BlockType.Code) return ""; // code is verbatim — proofreading would mangle it
        if (b.Type == BlockType.Formula) return string.IsNullOrEmpty(b.Latex) ? "" : "$" + b.Latex + "$";
        return string.Concat(b.Spans.Select(s => s.Text)).Trim();
    }

    private static bool LooksLikeMath(LayoutBlock block, string text)
        => block.Type == BlockType.Formula || MathHint.IsMatch(text);

    private static IssueKind ParseKind(string? s) => (s ?? "").ToLowerInvariant() switch
    {
        "spelling" => IssueKind.Spelling,
        "grammar" => IssueKind.Grammar,
        "math" => IssueKind.Math,
        "scientific_term" or "scientific" => IssueKind.ScientificTerm,
        "layout" => IssueKind.Layout,
        _ => IssueKind.Other,
    };

    private static string? GetString(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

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
