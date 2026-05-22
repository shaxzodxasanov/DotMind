// Local, self-contained replacement for the old HTTP-backed DotMindApiClient.
// Every operation runs inside the desktop process via the Engine/* services —
// no backend required. State (documents, jobs, settings) is held in-memory and
// persisted to %LOCALAPPDATA%/DotMind so it survives restarts.

using System.IO;
using System.Text.Json;
using DotMind.Core;
using DotMind.Desktop.Engine;

namespace DotMind.Desktop.Services;

public sealed class LocalEngine
{
    private static readonly JsonSerializerOptions Json = JsonContext.Default;

    private readonly string _dataDir;
    private readonly string _uploadsDir;
    private readonly string _exportsDir;
    private readonly string _audioDir;
    private readonly string _statePath;

    private readonly BrailleService _braille = new();
    private readonly AiService _ai = new();
    private readonly OcrService _ocr = new();
    private readonly FormulaService _formula = new();
    private readonly TableService _tables = new();
    private readonly ExportService _export;
    private readonly TtsService _tts;

    private readonly Dictionary<Guid, DocumentRecord> _documents = new();
    private readonly Dictionary<Guid, BrailleJobRead> _jobs = new();
    private UserSettingsRead _settings;

    public LocalEngine()
    {
        var baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DotMind");
        _dataDir = baseDir;
        _uploadsDir = Path.Combine(baseDir, "uploads");
        _exportsDir = Path.Combine(baseDir, "exports");
        _audioDir = Path.Combine(baseDir, "audio");
        _statePath = Path.Combine(baseDir, "state.json");
        Directory.CreateDirectory(_uploadsDir);
        Directory.CreateDirectory(_exportsDir);
        Directory.CreateDirectory(_audioDir);

        _export = new ExportService(_exportsDir);
        _tts = new TtsService(_audioDir);

        _settings = new UserSettingsRead(
            Id: Guid.NewGuid(),
            VoiceSpeed: 1.0,
            VoiceName: "default",
            ContrastMode: "Normal",
            FontScale: 1.0,
            DefaultLanguage: "uz-latn",
            DefaultGrade: 1,
            OfflineMode: true,
            CloudSync: false);

        LoadState();
    }

    public string DataDir => _dataDir;

    // -- health --------------------------------------------------------------

    public Task<HealthResponse?> GetHealthAsync(CancellationToken ct = default)
    {
        var integrations = new HealthIntegrations(
            new HealthIntegration("offline-stub", _ai.IsLive),
            new HealthIntegration(_ocr.EngineName, _ocr.IsLive),
            new HealthBraille("pure-csharp", true, new[] { "uz-latn", "uz-cyrl", "en-us-g1", "en-us-g2", "math" }));
        var resp = new HealthResponse(
            Status: "ok",
            Version: "1.0.0-local",
            Env: "desktop-local",
            Integrations: integrations,
            Languages: BrailleService.SupportedLanguages);
        return Task.FromResult<HealthResponse?>(resp);
    }

    // -- documents -----------------------------------------------------------

    public Task<List<DocumentRead>> ListDocumentsAsync(CancellationToken ct = default)
    {
        var list = _documents.Values
            .OrderByDescending(d => d.Meta.UploadedAt)
            .Select(d => d.Meta)
            .ToList();
        return Task.FromResult(list);
    }

    public async Task<DocumentUploadResponse?> UploadDocumentAsync(
        string filePath, CancellationToken ct = default)
    {
        var id = Guid.NewGuid();
        var fileName = Path.GetFileName(filePath);
        var storedPath = Path.Combine(_uploadsDir, $"{id:N}_{fileName}");
        await using (var src = File.OpenRead(filePath))
        await using (var dst = File.Create(storedPath))
            await src.CopyToAsync(dst, ct);

        var info = new FileInfo(storedPath);
        var mime = GuessMimeType(filePath);

        // Pre-extract text so later operations can act on a known string without
        // re-running OCR. Failures here are non-fatal — extraction happens again
        // during the pipeline if needed.
        string? sourceText = null;
        try { sourceText = _ocr.Extract(storedPath, mime).Text; } catch { /* ignored */ }

        var meta = new DocumentRead(
            Id: id,
            Filename: fileName,
            MimeType: mime,
            SizeBytes: info.Length,
            Language: null,
            SourceText: sourceText,
            UploadedAt: DateTime.UtcNow);

        _documents[id] = new DocumentRecord(meta, storedPath);
        SaveState();
        return new DocumentUploadResponse(id, fileName, mime, info.Length);
    }

    // -- braille -------------------------------------------------------------

    public Task<BrailleTranslateResponse?> TranslateAsync(
        BrailleTranslateRequest req, CancellationToken ct = default)
    {
        var r = _braille.Translate(req.Text, req.Language, req.Grade);
        var resp = new BrailleTranslateResponse(
            Unicode: r.Unicode,
            Brf: r.Brf,
            Language: req.Language,
            Grade: req.Grade,
            TableUsed: r.TableUsed,
            CellCount: r.CellCount);
        return Task.FromResult<BrailleTranslateResponse?>(resp);
    }

    // -- pipeline ------------------------------------------------------------

    public Task<BrailleJobRead?> RunPipelineAsync(
        Guid documentId, PipelineRunRequest req, CancellationToken ct = default)
    {
        if (!_documents.TryGetValue(documentId, out var doc))
            return Task.FromResult<BrailleJobRead?>(null);

        var jobId = Guid.NewGuid();
        var startedAt = DateTime.UtcNow;

        try
        {
            var ocrText = doc.Meta.SourceText
                ?? _ocr.Extract(doc.StoredPath, doc.Meta.MimeType).Text;

            var cleanedText = ocrText;
            if (req.RunAiClean)
                cleanedText = _ai.CleanText(ocrText, req.Language).Text;

            if (req.DetectFormulas)
                cleanedText = _formula.PrepareForBraille(cleanedText);

            // Table detection is informational — runs but doesn't rewrite text here.
            if (req.DetectTables)
                _ = _tables.Detect(cleanedText);

            var result = _braille.Translate(cleanedText, req.Language, req.Grade);

            var finishedAt = DateTime.UtcNow;
            var job = new BrailleJobRead(
                Id: jobId,
                DocumentId: documentId,
                Status: "done",
                Stage: "completed",
                Language: req.Language,
                Grade: req.Grade,
                CleanedText: cleanedText,
                ResultUnicode: result.Unicode,
                ResultBrf: result.Brf,
                Error: null,
                StartedAt: startedAt,
                FinishedAt: finishedAt);
            _jobs[jobId] = job;
            SaveState();
            return Task.FromResult<BrailleJobRead?>(job);
        }
        catch (Exception ex)
        {
            var job = new BrailleJobRead(
                Id: jobId,
                DocumentId: documentId,
                Status: "failed",
                Stage: "error",
                Language: req.Language,
                Grade: req.Grade,
                CleanedText: null,
                ResultUnicode: null,
                ResultBrf: null,
                Error: ex.Message,
                StartedAt: startedAt,
                FinishedAt: DateTime.UtcNow);
            _jobs[jobId] = job;
            SaveState();
            return Task.FromResult<BrailleJobRead?>(job);
        }
    }

    public Task<BrailleJobRead?> GetJobAsync(Guid jobId, CancellationToken ct = default)
        => Task.FromResult(_jobs.TryGetValue(jobId, out var j) ? j : null);

    public Task<List<BrailleJobRead>> ListJobsAsync(CancellationToken ct = default)
        => Task.FromResult(_jobs.Values.OrderByDescending(j => j.StartedAt).ToList());

    // -- image describe ------------------------------------------------------

    public async Task<ImageDescriptionResponse?> DescribeImageAsync(
        string filePath, CancellationToken ct = default)
    {
        var bytes = await File.ReadAllBytesAsync(filePath, ct);
        var mime = GuessMimeType(filePath);
        var insight = _ai.DescribeImage(bytes, mime);
        var brailleSummary = _braille.Translate(insight.Summary).Unicode;

        var objects = insight.Objects
            .Select(o => new DetectedObject(o.Label, o.Confidence, o.Position))
            .ToArray();

        return new ImageDescriptionResponse(
            Summary: insight.Summary,
            LongDescription: insight.LongDescription,
            Objects: objects,
            TextInImage: null,
            Colors: insight.Colors.ToArray(),
            Mood: insight.Mood,
            BrailleUnicode: brailleSummary,
            AudioUrl: null);
    }

    // -- tables --------------------------------------------------------------

    public Task<TableResponse?> DetectTablesAsync(
        Guid documentId, CancellationToken ct = default)
    {
        if (!_documents.TryGetValue(documentId, out var doc))
            return Task.FromResult<TableResponse?>(new TableResponse(Array.Empty<DetectedTable>()));

        var text = doc.Meta.SourceText ?? "";
        var detected = _tables.Detect(text);
        var rendered = detected.Select(t =>
        {
            var linearized = t.Linearise();
            var braille = _braille.Translate(linearized).Unicode;
            return new DetectedTable(
                Headers: t.Headers.ToArray(),
                Rows: t.Rows.Select(r => r.ToArray()).ToArray(),
                Linearized: linearized,
                BrailleUnicode: braille);
        }).ToArray();

        return Task.FromResult<TableResponse?>(new TableResponse(rendered));
    }

    // -- settings ------------------------------------------------------------

    public Task<UserSettingsRead?> GetSettingsAsync(CancellationToken ct = default)
        => Task.FromResult<UserSettingsRead?>(_settings);

    public Task<UserSettingsRead?> UpdateSettingsAsync(
        UserSettingsUpdate patch, CancellationToken ct = default)
    {
        _settings = _settings with
        {
            VoiceSpeed = patch.VoiceSpeed ?? _settings.VoiceSpeed,
            VoiceName = patch.VoiceName ?? _settings.VoiceName,
            ContrastMode = patch.ContrastMode ?? _settings.ContrastMode,
            FontScale = patch.FontScale ?? _settings.FontScale,
            DefaultLanguage = patch.DefaultLanguage ?? _settings.DefaultLanguage,
            DefaultGrade = patch.DefaultGrade ?? _settings.DefaultGrade,
            OfflineMode = patch.OfflineMode ?? _settings.OfflineMode,
            CloudSync = patch.CloudSync ?? _settings.CloudSync,
        };
        SaveState();
        return Task.FromResult<UserSettingsRead?>(_settings);
    }

    // -- export --------------------------------------------------------------

    public Task<Stream> ExportAsync(Guid jobId, string format, CancellationToken ct = default)
    {
        if (!_jobs.TryGetValue(jobId, out var job))
            throw new InvalidOperationException($"Job {jobId} not found");

        var unicode = job.ResultUnicode ?? "";
        var brf = job.ResultBrf ?? "";
        var source = job.CleanedText ?? "";

        var result = format.ToLowerInvariant() switch
        {
            "brf"  => _export.ExportBrf(brf),
            "brl"  => _export.ExportUnicodeBrl(unicode),
            "txt"  => _export.ExportTxt(unicode),
            "docx" => _export.ExportDocx(source, unicode),
            "pdf"  => _export.ExportPdf(source, unicode),
            "mp3"  => ExportAudio(source.Length > 0 ? source : unicode),
            _ => throw new InvalidOperationException($"Unknown format '{format}'"),
        };

        // Return as a stream the caller can copy out and dispose. We hand them
        // a file stream over the freshly-written export.
        Stream s = File.OpenRead(result.Path);
        return Task.FromResult(s);
    }

    private ExportResult ExportAudio(string text)
    {
        var tts = _tts.Synthesize(text);
        return new ExportResult(tts.Path, tts.MimeType, "mp3");
    }

    public Task<Stream?> SynthesizeAsync(
        string text, string voice = "default", double speed = 1.0,
        CancellationToken ct = default)
    {
        var tts = _tts.Synthesize(text, voice, speed);
        Stream? s = File.OpenRead(tts.Path);
        return Task.FromResult(s);
    }

    // -- persistence ---------------------------------------------------------

    private void SaveState()
    {
        try
        {
            var snapshot = new StateSnapshot(
                Documents: _documents.Values.Select(d => d.ToDto()).ToList(),
                Jobs: _jobs.Values.ToList(),
                Settings: _settings);
            File.WriteAllText(_statePath, JsonSerializer.Serialize(snapshot, Json));
        }
        catch
        {
            // Best-effort persistence; ignore IO errors.
        }
    }

    private void LoadState()
    {
        if (!File.Exists(_statePath)) return;
        try
        {
            var snapshot = JsonSerializer.Deserialize<StateSnapshot>(
                File.ReadAllText(_statePath), Json);
            if (snapshot is null) return;

            foreach (var d in snapshot.Documents ?? new())
            {
                if (!File.Exists(d.StoredPath)) continue;
                _documents[d.Meta.Id] = new DocumentRecord(d.Meta, d.StoredPath);
            }
            foreach (var j in snapshot.Jobs ?? new())
                _jobs[j.Id] = j;
            if (snapshot.Settings is not null)
                _settings = snapshot.Settings;
        }
        catch
        {
            // Corrupt state file is non-fatal; we start fresh.
        }
    }

    // -- helpers -------------------------------------------------------------

    private static string GuessMimeType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".pdf"  => "application/pdf",
        ".png"  => "image/png",
        ".jpg"  => "image/jpeg",
        ".jpeg" => "image/jpeg",
        ".gif"  => "image/gif",
        ".webp" => "image/webp",
        ".bmp"  => "image/bmp",
        ".tif"  => "image/tiff",
        ".tiff" => "image/tiff",
        ".txt"  => "text/plain",
        ".md"   => "text/markdown",
        _       => "application/octet-stream",
    };

    private sealed record DocumentRecord(DocumentRead Meta, string StoredPath)
    {
        public DocumentSnapshot ToDto() => new(Meta, StoredPath);
    }

    private sealed record DocumentSnapshot(DocumentRead Meta, string StoredPath);

    private sealed record StateSnapshot(
        List<DocumentSnapshot> Documents,
        List<BrailleJobRead> Jobs,
        UserSettingsRead? Settings);
}
