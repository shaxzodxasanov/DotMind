// Stand-alone source-code extractor.
//
// Walks every Code block in a LayoutDocument and writes each one to
// {outDir}/{n}.{ext}. The file extension is derived from CodeLang
// (html → .html, javascript → .js, python → .py, …); when CodeLang is
// missing we fall back to .txt. CodeFile, if the textbook provided one, wins
// over the synthetic name.
//
// Every code file is **prefixed** with a comment block in its own language
// containing the source metadata (Kitob / Bob / Mavzu / Sahifa). HTML gets
// <!-- ... -->, Python / shell get # ..., CSS gets /* ... */, SQL gets -- ...,
// and JS / TS / C-family get // ...  JSON is the one format we skip — its
// parser is unforgiving and there's no standard comment syntax.
//
// This drives the "Kodlarni ajratish" quick-action — for the
// 9-th grade Informatika textbook (~31 code-bearing pages) this pulls every
// HTML / JS / Python snippet into its own runnable file so a teacher can hand
// them to a student verbatim — and the file remembers where it came from.

using System.Text;
using DotMind.Core;
using DotMind.Desktop.Engine.Cloud;
using DotMind.Desktop.Services.Progress;

namespace DotMind.Desktop.Engine;

public sealed record ExtractedCodeFile(
    string SourcePath,
    string? CodeLang,
    int? ChapterNumber);

public sealed class CodeExtractor
{
    public async Task<List<ExtractedCodeFile>> ExtractAsync(
        LayoutDocument layout,
        string outDir,
        string? bookTitle = null,
        CodeService? codeService = null,
        IProgress<ProgressReport>? progress = null,
        int progressStepIndex = 0,
        CancellationToken ct = default)
    {
        Directory.CreateDirectory(outDir);

        var codes = layout.Blocks.Where(b => b.Type == BlockType.Code).ToList();
        var result = new List<ExtractedCodeFile>();
        if (codes.Count == 0)
        {
            progress?.Report(new ProgressReport(progressStepIndex, 1));
            return result;
        }

        var blocksList = layout.Blocks.ToList();
        for (int i = 0; i < codes.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var block = codes[i];
            var idx = i + 1;
            var chapter = block.ChapterNumber ?? 0;
            var ext = LangToExt(block.CodeLang);
            var baseName = ChooseName(block, idx, chapter, ext);

            progress?.Report(new ProgressReport(
                progressStepIndex,
                (double)i / codes.Count,
                ItemIndex: idx,
                ItemCount: codes.Count,
                DetailKey: "progress.detail.code",
                DetailArg: baseName));

            var blockIndex = blocksList.IndexOf(block);
            var topic = LayoutContext.FindNearestHeading(blocksList, blockIndex);
            var headerBase = LayoutContext.BuildSourceHeader(
                bookTitle ?? layout.Title,
                block.ChapterNumber,
                block.ChapterTitle,
                topic,
                block.Page);

            var body = string.Concat(block.Spans.Select(s => s.Text));

            // Ixtiyoriy AI izohchi — kod nima qilishini metadata header'i ostida
            // yozadi. Tilning komment sintaksisida o'raladi (ComposeFile).
            CodeExplanation? aiExplanation = null;
            if (codeService is not null)
            {
                try
                {
                    aiExplanation = await codeService.ExplainAsync(
                        body, block.CodeLang, bookTitle ?? layout.Title,
                        block.ChapterTitle, topic, ct);
                }
                catch (OperationCanceledException) { throw; }
                catch { /* AI fail — metadata baribir yoziladi */ }
            }

            var header = AppendAiExplanation(headerBase, aiExplanation);
            var path = Path.Combine(outDir, baseName);
            var content = ComposeFile(block.CodeLang, header, body);
            await File.WriteAllTextAsync(path, content, new UTF8Encoding(false), ct);

            result.Add(new ExtractedCodeFile(path, block.CodeLang, block.ChapterNumber));
        }

        progress?.Report(new ProgressReport(progressStepIndex, 1));
        return result;
    }

    /// <summary>
    /// AI'dan kelgan tushuntirishni metadata header'iga qo'shadi. Header bo'sh
    /// bo'lsa va AI yo'q bo'lsa, bo'sh string qaytaradi (ComposeFile keyin uni
    /// shunchaki kodning o'zi sifatida qoldiradi).
    /// </summary>
    private static string AppendAiExplanation(string baseHeader, CodeExplanation? ai)
    {
        if (ai is null || string.IsNullOrWhiteSpace(ai.Summary)) return baseHeader;
        var sb = new StringBuilder(baseHeader);
        if (baseHeader.Length > 0) sb.Append('\n');
        sb.Append('\n').Append("Izoh: ").Append(ai.Summary);
        if (ai.KeyConcepts.Count > 0)
        {
            sb.Append('\n').Append("Kalit tushunchalar: ").Append(string.Join(", ", ai.KeyConcepts));
        }
        return sb.ToString();
    }

    /// <summary>
    /// Wrap <paramref name="header"/> in the language's comment syntax and
    /// glue the code body underneath. Returns just the body when the header
    /// is empty OR when the language has no safe comment syntax (JSON).
    /// </summary>
    internal static string ComposeFile(string? lang, string header, string body)
    {
        if (string.IsNullOrEmpty(header)) return body;
        var (open, linePrefix, close) = CommentSyntax(lang);
        // No-comment languages (JSON): no header at all, leave parser happy.
        if (open is null && string.IsNullOrEmpty(linePrefix)) return body;

        var sb = new StringBuilder();
        if (open is not null) sb.Append(open).Append('\n');
        foreach (var line in header.Replace("\r\n", "\n").Split('\n'))
        {
            sb.Append(linePrefix).Append(line).Append('\n');
        }
        if (close is not null) sb.Append(close).Append('\n');
        sb.Append('\n').Append(body);
        return sb.ToString();
    }

    /// <summary>
    /// Per-language comment style. <c>Open</c>/<c>Close</c> are the block
    /// delimiters when the language has them; <c>LinePrefix</c> is what each
    /// header line starts with. JSON returns an empty prefix as the signal to
    /// skip the header entirely.
    /// </summary>
    internal static (string? Open, string LinePrefix, string? Close) CommentSyntax(string? codeLang) =>
        (codeLang ?? "").Trim().ToLowerInvariant() switch
        {
            "html" or "htm" or "xml" or "svg"            => ("<!--", "  ", "-->"),
            "css"                                        => ("/*",   "  ", "*/"),
            "python" or "py" or "shell" or "bash" or "sh"
                or "yaml" or "yml" or "ini" or "toml"
                or "ruby" or "rb"                        => (null,   "# ",  null),
            "sql"                                        => (null,   "-- ", null),
            "json"                                       => (null,   "",    null), // skip header — JSON has no standard comment
            _                                            => (null,   "// ", null), // js/ts/c/cpp/cs/java/default
        };

    private static string ChooseName(LayoutBlock block, int idx, int chapter, string ext)
    {
        if (!string.IsNullOrWhiteSpace(block.CodeFile))
            return Sanitise(block.CodeFile!);
        return Sanitise($"{chapter:D2}.{idx:D2}-kod") + ext;
    }

    internal static string LangToExt(string? lang) => (lang ?? "").Trim().ToLowerInvariant() switch
    {
        "html" or "htm" => ".html",
        "javascript" or "js" => ".js",
        "typescript" or "ts" => ".ts",
        "python" or "py" => ".py",
        "css" => ".css",
        "sql" => ".sql",
        "shell" or "bash" or "sh" => ".sh",
        "json" => ".json",
        "xml" => ".xml",
        "csharp" or "cs" or "c#" => ".cs",
        "cpp" or "c++" => ".cpp",
        "c" => ".c",
        "java" => ".java",
        _ => ".txt",
    };

    private static string Sanitise(string name)
    {
        var trimmed = (name ?? "").Trim();
        foreach (var c in Path.GetInvalidFileNameChars())
            trimmed = trimmed.Replace(c, '_');
        if (trimmed.Length > 80) trimmed = trimmed[..80];
        return trimmed.Length == 0 ? "untitled" : trimmed;
    }
}
