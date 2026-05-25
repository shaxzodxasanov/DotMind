// Append-only markdown trace for every AI call.
//
// Each request opens a TraceHandle that captures the timestamp, provider id,
// model, tier, content metadata (filename / size / sha256 for binary blobs,
// raw text for prompts), and the full system prompt. When the call finishes
// the handle records the response body verbatim plus token usage and wall
// time. Files land under {dataDir}/ai-trace/{yyyy-MM-dd}_{task}.md so a
// debugging session lives in a single file per topic.
//
// PDF / image bytes are NOT inlined — only metadata. Otherwise a 5 MB PDF
// would balloon the trace into something nobody reads.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace DotMind.Desktop.Engine.Cloud;

public sealed class AiTraceLog
{
    private readonly string _root;
    private readonly object _writeLock = new();

    public AiTraceLog(string dataDir)
    {
        _root = Path.Combine(dataDir, "ai-trace");
        Directory.CreateDirectory(_root);
    }

    public string TraceDir => _root;

    public TraceHandle Begin(
        AiTask task,
        string providerId,
        string providerDisplayName,
        string model,
        AiTier tier,
        IReadOnlyList<AiContent> content,
        string? systemPrompt)
    {
        var startedAt = DateTime.Now;
        var file = Path.Combine(_root, $"{startedAt:yyyy-MM-dd}_{task.ToString().ToLowerInvariant()}.md");
        return new TraceHandle(this, file, task, providerId, providerDisplayName, model, tier, content, systemPrompt, startedAt);
    }

    internal void Append(string filePath, string entry)
    {
        lock (_writeLock)
        {
            File.AppendAllText(filePath, entry, new UTF8Encoding(false));
        }
    }
}

public sealed class TraceHandle : IDisposable
{
    private readonly AiTraceLog _owner;
    private readonly string _file;
    private readonly AiTask _task;
    private readonly string _providerId;
    private readonly string _providerName;
    private readonly string _model;
    private readonly AiTier _tier;
    private readonly IReadOnlyList<AiContent> _content;
    private readonly string? _system;
    private readonly DateTime _startedAt;
    private int _finalised;

    internal TraceHandle(
        AiTraceLog owner, string file, AiTask task,
        string providerId, string providerName, string model, AiTier tier,
        IReadOnlyList<AiContent> content, string? system, DateTime startedAt)
    {
        _owner = owner;
        _file = file;
        _task = task;
        _providerId = providerId;
        _providerName = providerName;
        _model = model;
        _tier = tier;
        _content = content;
        _system = system;
        _startedAt = startedAt;
    }

    public void Complete(string responseText, int? inputTokens = null, int? outputTokens = null)
    {
        if (Interlocked.Exchange(ref _finalised, 1) != 0) return;
        var elapsed = DateTime.Now - _startedAt;
        _owner.Append(_file, BuildEntry(
            statusLine: "✓ muvaffaqiyatli",
            response: responseText,
            elapsed: elapsed,
            inputTokens: inputTokens,
            outputTokens: outputTokens,
            errorBody: null));
    }

    public void Fail(Exception ex)
    {
        if (Interlocked.Exchange(ref _finalised, 1) != 0) return;
        var elapsed = DateTime.Now - _startedAt;
        var status = ex is AiApiException api
            ? $"✗ {api.ProviderId} {api.StatusCode}"
            : $"✗ {ex.GetType().Name}";
        _owner.Append(_file, BuildEntry(
            statusLine: status,
            response: null,
            elapsed: elapsed,
            inputTokens: null,
            outputTokens: null,
            errorBody: ex.Message));
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _finalised, 1) != 0) return;
        var elapsed = DateTime.Now - _startedAt;
        _owner.Append(_file, BuildEntry(
            statusLine: "⚠ tashlandiq (Complete/Fail chaqirilmagan)",
            response: null,
            elapsed: elapsed,
            inputTokens: null,
            outputTokens: null,
            errorBody: null));
    }

    private string BuildEntry(
        string statusLine, string? response, TimeSpan elapsed,
        int? inputTokens, int? outputTokens, string? errorBody)
    {
        var sb = new StringBuilder();
        sb.Append("## ").Append(_startedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        sb.Append(" — ").Append(_task).Append(" · ").Append(_providerName);
        sb.Append(" · ").Append(_model).Append(" (").Append(_tier).Append(")\n\n");

        sb.Append("**Vazifa:** ").Append(_task).Append("  \n");
        sb.Append("**Provayder:** ").Append(_providerId).Append("  \n");
        sb.Append("**Model:** ").Append(_model).Append("  \n");
        sb.Append("**Tier:** ").Append(_tier).Append("\n\n");

        sb.Append("### Yuborilgan kontent\n\n");
        for (int i = 0; i < _content.Count; i++)
        {
            var c = _content[i];
            sb.Append("- `[").Append(i + 1).Append("] ").Append(c.Kind).Append("` — ");
            switch (c.Kind)
            {
                case AiContentKind.Text:
                    var text = c.Text ?? "";
                    var preview = text.Length > 280 ? text[..280] + "…" : text;
                    sb.Append(text.Length).Append(" belgi").AppendLine();
                    sb.Append("  ```").AppendLine();
                    sb.Append("  ").AppendLine(preview.Replace("\n", "\n  "));
                    sb.Append("  ```").AppendLine();
                    break;
                case AiContentKind.Pdf:
                case AiContentKind.Image:
                    sb.Append(c.FileName ?? "(noma'lum)").Append(", ");
                    sb.Append(FormatBytes(c.Bytes?.Length ?? 0)).Append(", ");
                    sb.Append(c.MediaType ?? "?").Append(", sha256=`");
                    sb.Append(Sha256ShortHex(c.Bytes)).AppendLine("`");
                    break;
            }
        }
        sb.AppendLine();

        if (!string.IsNullOrEmpty(_system))
        {
            sb.Append("### System prompt\n\n```\n").Append(_system).Append("\n```\n\n");
        }

        if (response is not null)
        {
            sb.Append("### Javob\n\n```\n").Append(response).Append("\n```\n\n");
        }
        if (errorBody is not null)
        {
            sb.Append("### Xato\n\n```\n").Append(errorBody).Append("\n```\n\n");
        }

        sb.Append("**Vaqt:** ").Append(elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)).Append(" s  \n");
        if (inputTokens.HasValue || outputTokens.HasValue)
        {
            sb.Append("**Tokenlar:** ");
            sb.Append(inputTokens.HasValue ? inputTokens.Value.ToString("N0", CultureInfo.InvariantCulture) : "?");
            sb.Append(" in / ");
            sb.Append(outputTokens.HasValue ? outputTokens.Value.ToString("N0", CultureInfo.InvariantCulture) : "?");
            sb.Append(" out  \n");
        }
        sb.Append("**Holat:** ").Append(statusLine).Append("\n\n---\n\n");
        return sb.ToString();
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return bytes + " B";
        if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " KB";
        if (bytes < 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024)).ToString("0.##", CultureInfo.InvariantCulture) + " MB";
        return (bytes / (1024.0 * 1024 * 1024)).ToString("0.##", CultureInfo.InvariantCulture) + " GB";
    }

    private static string Sha256ShortHex(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0) return "—";
        var hash = SHA256.HashData(bytes);
        var sb = new StringBuilder(16);
        for (int i = 0; i < 8; i++) sb.Append(hash[i].ToString("x2"));
        return sb.ToString();
    }
}
