// Single facade over every service the UI consumes. Keeps everything in
// process — no backend, no jobs queue, no HTTP. State (documents + settings)
// is persisted to %LOCALAPPDATA%/DotMind so it survives restarts.
//
// What this engine exposes:
//   - Document upload / list                    (UploadDocumentAsync, ListDocumentsAsync)
//   - Lazy text extraction                      (ExtractTextAsync)
//   - Layout extraction via Claude vision       (ExtractLayoutAsync)
//   - DBT-ready DOCX export from a layout       (ExportLayoutDocx)
//   - DOCX → LayoutDocument                     (ReadDocxAsLayoutAsync)
//   - Proofread pass via Claude                 (ProofreadAsync)
//   - Book packaging (DBT folder tree)          (PackageBookAsync)
//   - Embosser printing                         (PrintBrfFile)
//   - Settings + DPAPI secret vault             (Get/Update Settings / Secrets)
//
// The earlier job queue (RunPipelineAsync / DetectTablesAsync / DescribeImage
// /Async / SynthesizeAsync / ExportAsync) was removed when the UI collapsed
// onto the three workflow buttons. The semantic table + image description
// paths live inside BookPackager now.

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
    private readonly string _statePath;

    private readonly LiblouisService _braille = new();
    private readonly OcrService _ocr = new();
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
    private UserSettingsRead _settings;

    public LocalEngine()
    {
        var baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DotMind");
        _dataDir = baseDir;
        _uploadsDir = Path.Combine(baseDir, "uploads");
        _exportsDir = Path.Combine(baseDir, "exports");
        _statePath = Path.Combine(baseDir, "state.json");
        Directory.CreateDirectory(_uploadsDir);
        Directory.CreateDirectory(_exportsDir);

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
        var brailleEngine = _braille.IsAvailable ? $"liblouis {_braille.Version}" : "pure-csharp";
        var aiEngine = _claude.IsConfigured ? "claude-api" : "offline";
        var integrations = new HealthIntegrations(
            new HealthIntegration(aiEngine, _claude.IsConfigured),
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

    // -- secrets -------------------------------------------------------------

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

        // Async file copy — no synchronous OCR / layout pass on the upload
        // path. Pre-extraction used to hang the UI on multi-megabyte PDFs.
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

    /// <summary>
    /// Extract plain text from a previously uploaded document, on the thread
    /// pool. Returns null for an unknown document id.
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

    // -- layout --------------------------------------------------------------

    /// <summary>
    /// Convert the previously-uploaded document into a structured layout.
    /// DOCX inputs are parsed locally; PDFs and standalone images go through
    /// Claude vision. Throws ClaudeApiException for non-DOCX inputs when the
    /// user has not configured an API key.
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
                preExtractedImages: null, ct),

            "image/png" or "image/jpeg" or "image/gif" or "image/bmp" or "image/webp"
                or "image/tiff" => await _layout.ExtractFromImageAsync(
                    await File.ReadAllBytesAsync(doc.StoredPath, ct), doc.Meta.MimeType, ct),

            _ => throw new InvalidOperationException(
                $"Layout extraction is not supported for '{doc.Meta.MimeType}'. Upload a PDF, DOCX, or image."),
        };
    }

    /// <summary>Write a LayoutDocument out as a fully-formatted .docx under exports/.</summary>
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
    /// Parse an existing DOCX straight from disk into a LayoutDocument with
    /// no Claude call. Used by the braille bundle flow to reuse the DOCX from
    /// an earlier "Convert to DOCX" run rather than paying for vision twice.
    /// </summary>
    public Task<LayoutDocument> ReadDocxAsLayoutAsync(string docxPath, CancellationToken ct = default)
        => Task.Run(() => _docxReader.Read(docxPath), ct);

    private static string SanitiseFileName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name;
    }

    // -- proofread + package -------------------------------------------------

    public Task<(LayoutDocument Layout, ProofreadReport Report)> ProofreadAsync(
        LayoutDocument layout, bool? autoApply = null, CancellationToken ct = default)
    {
        var effective = autoApply ?? _secrets.Get().AutoProofread;
        return _proofread.ProofreadAsync(layout, effective, ct);
    }

    /// <summary>
    /// Produce the DBT-ready folder tree under exports/&lt;bookTitle&gt;_package/:
    /// DBT_Ready_Document.docx + chapter folders containing original images,
    /// image_description.txt files, .xlsx tables, and table_meaning.txt files.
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

    // -- printing ------------------------------------------------------------

    public string? PrintBrfFile(string brfPath, IWin32Window? owner = null)
    {
        _logger.Info("print", $"Printing {brfPath}");
        var name = _print.PrintBrfFile(brfPath, owner);
        _logger.Info("print", name is null ? "User cancelled" : $"Sent to {name}");
        return name;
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

    // -- persistence ---------------------------------------------------------

    private void SaveState()
    {
        try
        {
            var snapshot = new StateSnapshot(
                Documents: _documents.Values.Select(d => d.ToDto()).ToList(),
                Settings: _settings);
            File.WriteAllText(_statePath, JsonSerializer.Serialize(snapshot, Json));
        }
        catch { /* Best-effort persistence; ignore IO errors. */ }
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
            if (snapshot.Settings is not null) _settings = snapshot.Settings;
        }
        catch { /* Corrupt state file is non-fatal; we start fresh. */ }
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
        UserSettingsRead? Settings);
}
