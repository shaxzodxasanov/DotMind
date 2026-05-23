// Local, self-contained replacement for the old HTTP-backed DotMindApiClient.
// Every operation runs inside the desktop process via the Engine/* services —
// no backend required. State (documents, jobs, settings) is held in-memory and
// persisted to %LOCALAPPDATA%/DotMind so it survives restarts.

using System.IO;
using System.Text.Json;
using DotMind.Core;
using DotMind.Desktop.Engine;
using DotMind.Desktop.Engine.Cloud;
using DotMind.Desktop.Engine.Liblouis;
using DotMind.Desktop.Engine.Logging;
using DotMind.Desktop.Localization;

namespace DotMind.Desktop.Services;

public sealed class LocalEngine
{
    private static readonly JsonSerializerOptions Json = JsonContext.Default;

    private readonly string _dataDir;
    private readonly string _uploadsDir;
    private readonly string _exportsDir;
    private readonly string _audioDir;
    private readonly string _statePath;

    private readonly LiblouisService _braille = new();
    private readonly AiService _ai = new();
    private readonly OcrService _ocr = new();
    private readonly FormulaService _formula = new();
    private readonly TableService _tables = new();
    private readonly ExportService _export;
    private readonly TtsService _tts;
    private readonly SecretStore _secrets;
    private readonly ClaudeClient _claude;
    private readonly ClaudeLayoutService _layout;
    private readonly ClaudeProofreadService _proofread;
    private readonly ClaudeImageService _imageService;
    private readonly BookPackager _packager = new();
    private readonly DocxReader _docxReader = new();
    private readonly DocxBuilder _docxBuilder = new();
    private readonly PrintService _print = new();
    private readonly FileLogger _logger;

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
        _secrets = new SecretStore(_dataDir);
        _claude = new ClaudeClient(_secrets);
        _layout = new ClaudeLayoutService(_claude);
        _proofread = new ClaudeProofreadService(_claude);
        _imageService = new ClaudeImageService(_claude);
        _logger = new FileLogger(_dataDir);
        _logger.Info("startup", $"DotMind engine started; data dir = {_dataDir}");

        // Push the saved UI language into the i18n lookup before any form is
        // constructed — otherwise the first paint shows the default (uz).
        Strings.SetFromCode(_secrets.Get().InterfaceLanguage);

        // If the user has previously pointed Settings → Liblouis at a real DLL,
        // hot-load it now. Failure is silent — falls back to the C# engine.
        _braille.Configure(_secrets.Get().LiblouisDir);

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
        var brailleEngine = _braille.IsAvailable
            ? $"liblouis {_braille.Version}"
            : "pure-csharp";
        var integrations = new HealthIntegrations(
            new HealthIntegration("offline-stub", _ai.IsLive),
            new HealthIntegration(_ocr.EngineName, _ocr.IsLive),
            new HealthBraille(brailleEngine, true, new[] { "uz-latn", "uz-cyrl", "en-us-g1", "en-us-g2", "math" }));
        var resp = new HealthResponse(
            Status: "ok",
            Version: "1.0.0-local",
            Env: "desktop-local",
            Integrations: integrations,
            Languages: LiblouisService.SupportedLanguages);
        return Task.FromResult<HealthResponse?>(resp);
    }

    /// <summary>
    /// Read-only access to the encrypted secret store, so Settings UI can
    /// surface API keys / liblouis path. Mutations go through UpdateSecrets.
    /// </summary>
    public AppSecrets GetSecrets() => _secrets.Get();

    public void UpdateSecrets(AppSecrets next)
    {
        _secrets.Save(next);
        _braille.Configure(next.LiblouisDir);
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

        // Async file copy on a buffered stream so even multi-megabyte uploads
        // never block the UI thread. The previous version then synchronously
        // ran OCR/PDF text extraction inside this call — on an 11 MB PDF that
        // hung the app for several minutes. Text extraction is now lazy:
        // ExtractText() runs it the first time the user actually needs it.
        await using (var src = File.OpenRead(filePath))
        await using (var dst = File.Create(storedPath))
            await src.CopyToAsync(dst, 81920, ct);

        var info = new FileInfo(storedPath);
        var mime = GuessMimeType(filePath);

        var meta = new DocumentRead(
            Id: id,
            Filename: fileName,
            MimeType: mime,
            SizeBytes: info.Length,
            Language: null,
            SourceText: null,
            UploadedAt: DateTime.UtcNow);

        _documents[id] = new DocumentRecord(meta, storedPath);
        SaveState();
        _logger.Info("upload", $"Uploaded {fileName} ({info.Length:N0} bytes, {mime})");
        return new DocumentUploadResponse(id, fileName, mime, info.Length);
    }

    // -- layout (PDF/DOCX → structured) --------------------------------------

    /// <summary>
    /// Convert the previously-uploaded document into a structured layout.
    /// DOCX inputs are parsed directly (no Claude call). PDFs and images are
    /// sent through Claude vision. Throws ClaudeApiException when the user
    /// has not configured an API key and the input is not a DOCX.
    /// </summary>
    public async Task<LayoutDocument?> ExtractLayoutAsync(
        Guid documentId, CancellationToken ct = default)
    {
        if (!_documents.TryGetValue(documentId, out var doc)) return null;

        return doc.Meta.MimeType switch
        {
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
                => _docxReader.Read(doc.StoredPath),

            "application/pdf" => await _layout.ExtractFromPdfAsync(
                await File.ReadAllBytesAsync(doc.StoredPath, ct),
                preExtractedImages: null,
                ct),

            "image/png" or "image/jpeg" or "image/gif" or "image/bmp" or "image/webp"
                or "image/tiff" => await _layout.ExtractFromImageAsync(
                    await File.ReadAllBytesAsync(doc.StoredPath, ct), doc.Meta.MimeType, ct),

            _ => throw new InvalidOperationException(
                $"Layout extraction is not supported for '{doc.Meta.MimeType}'. Upload a PDF, DOCX, or image."),
        };
    }

    /// <summary>
    /// Write a LayoutDocument out as a fully-formatted .docx. Returns the path
    /// of the written file under the exports/ directory.
    /// </summary>
    public string ExportLayoutDocx(LayoutDocument layout, string? baseFilename = null)
    {
        var name = string.IsNullOrWhiteSpace(baseFilename)
            ? $"{Guid.NewGuid():N}.docx"
            : SanitiseFileName(baseFilename) + ".docx";
        var path = Path.Combine(_exportsDir, name);
        _docxBuilder.Write(path, layout);
        return path;
    }

    /// <summary>
    /// Parse an existing DOCX file straight from disk into a LayoutDocument
    /// — no Claude call. Used by the braille bundle flow to re-use the DOCX
    /// produced earlier by "Convert to DOCX" instead of running the (paid,
    /// slow) vision pass again on the original PDF.
    /// </summary>
    public Task<LayoutDocument> ReadDocxAsLayoutAsync(string docxPath, CancellationToken ct = default)
        => Task.Run(() => _docxReader.Read(docxPath), ct);

    private static string SanitiseFileName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name;
    }

    // -- proofread (etap 3) --------------------------------------------------

    /// <summary>
    /// Run a Claude-backed proofread pass over the layout. When <paramref name="autoApply"/>
    /// is true the suggestions are folded into the returned LayoutDocument; the
    /// caller still gets the full report so it can show what changed.
    /// </summary>
    public Task<(LayoutDocument Layout, ProofreadReport Report)> ProofreadAsync(
        LayoutDocument layout, bool? autoApply = null, CancellationToken ct = default)
    {
        var effective = autoApply ?? _secrets.Get().AutoProofread;
        return _proofread.ProofreadAsync(layout, effective, ct);
    }

    // -- packaging (etap 4) --------------------------------------------------

    /// <summary>
    /// Drop the layout into a chapter / section / figure folder tree under
    /// the exports directory: the whole-book DOCX + BRL at the root, and for
    /// every image its original + AI text description (DOCX + BRL) +
    /// tactile artefacts (PEF, BRF, PNG). When <paramref name="describeImages"/>
    /// is false (or no API key), images get the original + tactile only.
    /// </summary>
    public async Task<BookPackageResult> PackageBookAsync(
        LayoutDocument layout,
        string bookTitle,
        bool describeImages = true,
        string language = "uz-latn",
        int grade = 1,
        CancellationToken ct = default)
    {
        var safeTitle = SanitiseFileName(bookTitle);
        var rootDir = Path.Combine(_exportsDir, safeTitle + "_package");
        Directory.CreateDirectory(rootDir);

        var imageService = describeImages && _claude.IsConfigured ? _imageService : null;
        _logger.Info("package", $"Packaging '{bookTitle}' ({layout.Blocks.Count} blocks, {layout.Images.Count} images, describeImages={imageService is not null})");
        var result = await _packager.PackageAsync(layout, rootDir, bookTitle, _braille, imageService, language, grade, ct);
        _logger.Info("package", $"Wrote {result.Images.Count} image bundle(s) under {result.RootDir}");
        return result;
    }

    /// <summary>
    /// Send a BRF (or any text) file to a Windows printer via the system
    /// print dialog. Returns the chosen printer name; null on cancel.
    /// </summary>
    public string? PrintBrfFile(string brfPath, IWin32Window? owner = null)
    {
        _logger.Info("print", $"Printing {brfPath}");
        var name = _print.PrintBrfFile(brfPath, owner);
        _logger.Info("print", name is null ? "User cancelled" : $"Sent to {name}");
        return name;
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
            string ocrText;
            string ocrEngine;
            int ocrPages;
            if (req.RunOcr)
            {
                // Fresh OCR pass — converts PDF / images / text to plain text.
                var ocr = _ocr.Extract(doc.StoredPath, doc.Meta.MimeType);
                ocrText = ocr.Text;
                ocrEngine = ocr.Engine;
                ocrPages = ocr.Pages;
            }
            else
            {
                // Reuse text captured at upload time, or extract once if missing.
                ocrText = doc.Meta.SourceText ?? "";
                ocrEngine = "skipped";
                ocrPages = 0;
            }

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
                FinishedAt: finishedAt,
                OcrEngine: ocrEngine,
                OcrPages: ocrPages,
                OcrText: ocrText);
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

    /// <summary>
    /// Run OCR on a previously-uploaded document and return the extracted text
    /// together with the engine that produced it. Returns null if the document
    /// id is unknown. Runs on the thread pool — large PDFs no longer freeze the
    /// UI thread while the text extractor crawls the file.
    /// </summary>
    public Task<OcrExtractResult?> ExtractTextAsync(Guid documentId, CancellationToken ct = default)
    {
        if (!_documents.TryGetValue(documentId, out var doc))
            return Task.FromResult<OcrExtractResult?>(null);
        return Task.Run(() =>
        {
            var r = _ocr.Extract(doc.StoredPath, doc.Meta.MimeType);
            return (OcrExtractResult?)new OcrExtractResult(r.Text, r.Pages, r.Engine);
        }, ct);
    }

    /// <summary>Synchronous helper kept for places that already block.</summary>
    public OcrExtractResult? ExtractText(Guid documentId)
        => ExtractTextAsync(documentId).GetAwaiter().GetResult();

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
        var rendered = detected.Select((t, idx) =>
        {
            var linearized = TableSemantics.Linearise(t.Headers, t.Rows, tableNumber: idx + 1);
            var braille = _braille.Translate(linearized).Unicode;
            return new DetectedTable(
                Headers: t.Headers.ToArray(),
                Rows: t.Rows.Select(r => r.ToArray()).ToArray(),
                Linearized: linearized,
                BrailleUnicode: braille);
        }).ToArray();

        return Task.FromResult<TableResponse?>(new TableResponse(rendered));
    }

    /// <summary>
    /// Walk a LayoutDocument and turn every Table block into a semantic
    /// paragraph + braille pair. This is the path used after the Claude
    /// vision pass, where tables come with a real row/column structure.
    /// </summary>
    public TableResponse LineariseLayoutTables(LayoutDocument layout, string language = "uz-latn", int grade = 1)
    {
        var tables = new List<DetectedTable>();
        int n = 0;
        foreach (var block in layout.Blocks)
        {
            if (block.Type != BlockType.Table || block.TableRows is null) continue;
            n++;
            var linearised = TableSemantics.Linearise(block, tableNumber: n);
            if (string.IsNullOrWhiteSpace(linearised)) continue;

            var braille = _braille.Translate(linearised, language, grade).Unicode;
            var rows = block.TableRows
                .Select(r => r.Select(c => string.Concat(c.Select(s => s.Text))).ToArray())
                .ToArray();
            var headers = rows.Length > 0 ? rows[0] : Array.Empty<string>();
            var body = rows.Length > 1 ? rows.Skip(1).ToArray() : Array.Empty<string[]>();

            tables.Add(new DetectedTable(headers, body, linearised, braille));
        }
        return new TableResponse(tables.ToArray());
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
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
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
