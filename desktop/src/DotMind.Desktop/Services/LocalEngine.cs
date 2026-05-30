// Single facade over every service the UI consumes. Keeps everything in
// process — no backend, no jobs queue, no HTTP. State (documents + settings)
// is persisted to <exe>/data so the whole install — including secrets,
// uploads, exports, traces, logs — moves as one folder. Drop the build onto
// a USB stick and run from anywhere.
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
using DotMind.Desktop.Engine.Emboss;
using DotMind.Desktop.Engine.Liblouis;
using DotMind.Desktop.Engine.Logging;
using DotMind.Desktop.Localization;
using DotMind.Desktop.Services.Progress;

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
    private readonly AiTraceLog _traceLog;
    private readonly AiUsageMonitor _usageMonitor;
    private readonly AiClientFactory _aiFactory;
    private readonly LayoutService _layout;
    private readonly ProofreadService _proofread;
    private readonly ImageService _imageService;
    private readonly TableService _tableService;
    private readonly CodeService _codeService;
    private readonly TableExtractor _tableExtractor = new();
    private readonly ImageExtractor _imageExtractor = new();
    private readonly CodeExtractor _codeExtractor = new();
    private readonly DocxBrailleConverter _docxBrailleConverter;
    private readonly BookPackager _packager = new();
    private readonly DocxReader _docxReader = new();
    private readonly DocxBuilder _docxBuilder = new();
    private readonly PrintService _print = new();
    private readonly EmbosserService _embosser = new();
    private readonly FileLogger _logger;

    private readonly Dictionary<Guid, DocumentRecord> _documents = new();
    private UserSettingsRead _settings;

    public LocalEngine() : this(DefaultDataDir()) { }

    /// <summary>
    /// Build a LocalEngine rooted at an explicit data directory. The default
    /// constructor uses %LOCALAPPDATA%/DotMind; tests should pass a temp path
    /// so they don't overwrite the user's real secrets and document state.
    /// </summary>
    public LocalEngine(string dataDir)
    {
        _dataDir = dataDir;
        _uploadsDir = Path.Combine(dataDir, "uploads");
        _exportsDir = Path.Combine(dataDir, "exports");
        _statePath = Path.Combine(dataDir, "state.json");
        Directory.CreateDirectory(_uploadsDir);
        Directory.CreateDirectory(_exportsDir);

        _secrets = new SecretStore(_dataDir);
        _traceLog = new AiTraceLog(_dataDir);
        _usageMonitor = new AiUsageMonitor(_dataDir);
        _aiFactory = new AiClientFactory(_secrets, _traceLog, _usageMonitor);
        _layout = new LayoutService(_aiFactory);
        _proofread = new ProofreadService(_aiFactory);
        _imageService = new ImageService(_aiFactory);
        _tableService = new TableService(_aiFactory);
        _codeService = new CodeService(_aiFactory);
        _docxBrailleConverter = new DocxBrailleConverter(_braille);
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
            DefaultGrade: 1);

        LoadState();
    }

    public string DataDir => _dataDir;

    /// <summary>
    /// Standart ma'lumotlar papkasi — <c>*.exe</c> yonidagi <c>data/</c>.
    /// Bu dasturni portativ qiladi: USB'ga butun papka ko'chirilsa, secrets
    /// + uploads + exports + ai-trace + logs hammasi birga ketadi.
    /// </summary>
    private static string DefaultDataDir()
    {
        var here = Path.Combine(AppContext.BaseDirectory, "data");
        // Eski (v1) joydan yumshoq migratsiya — agar foydalanuvchi
        // %LOCALAPPDATA%/DotMind'da ish boshlagan bo'lsa va portativ
        // joy hali bo'sh bo'lsa, butun mazmunni ko'chirib o'tkazamiz.
        var legacy = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DotMind");
        TryMigrateLegacyDataDir(legacy, here);
        return here;
    }

    /// <summary>
    /// Eski roaming-style ma'lumotlarni exe yonidagi <c>data/</c>ga ko'chiradi —
    /// faqat yangi papka bo'sh va eski papka ma'lum fayllarga ega bo'lsa.
    /// Xato bo'lsa jim — foydalanuvchi qo'l bilan ko'chirishi mumkin.
    /// </summary>
    private static void TryMigrateLegacyDataDir(string legacy, string portable)
    {
        try
        {
            if (!Directory.Exists(legacy)) return;
            if (Directory.Exists(portable)
                && (Directory.EnumerateFiles(portable).Any()
                    || Directory.EnumerateDirectories(portable).Any()))
            {
                return; // portable joy allaqachon to'lgan — tegmaymiz
            }
            Directory.CreateDirectory(portable);
            foreach (var src in Directory.EnumerateFileSystemEntries(legacy))
            {
                var dst = Path.Combine(portable, Path.GetFileName(src));
                if (Directory.Exists(src)) CopyDirectory(src, dst);
                else File.Copy(src, dst, overwrite: false);
            }
        }
        catch { /* Migratsiya — best-effort. */ }
    }

    private static void CopyDirectory(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.EnumerateFiles(src))
            File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), overwrite: false);
        foreach (var d in Directory.EnumerateDirectories(src))
            CopyDirectory(d, Path.Combine(dst, Path.GetFileName(d)));
    }

    // -- health --------------------------------------------------------------

    public Task<HealthResponse?> GetHealthAsync(CancellationToken ct = default)
    {
        var brailleEngine = _braille.IsAvailable ? $"liblouis {_braille.Version}" : "pure-csharp";

        // Health surface shows the Layout route's provider as the primary AI
        // engine label; per-task providers are visible in the Settings tab.
        var layoutClient = _aiFactory.For(AiTask.Layout);
        var aiEngine = layoutClient.IsConfigured
            ? $"{layoutClient.ProviderId} ({layoutClient.ModelFor(AiTier.Smart)})"
            : "offline";

        var integrations = new HealthIntegrations(
            new HealthIntegration(aiEngine, layoutClient.IsConfigured),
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

    // -- AI factory access (settings / health UI) ---------------------------

    public AiClientFactory AiFactory => _aiFactory;
    public AiTraceLog TraceLog => _traceLog;
    public AiUsageMonitor UsageMonitor => _usageMonitor;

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
        string filePath,
        IProgress<ProgressReport>? progress = null,
        CancellationToken ct = default)
    {
        var id = Guid.NewGuid();
        var fileName = Path.GetFileName(filePath);
        var storedPath = Path.Combine(_uploadsDir, $"{id:N}_{fileName}");

        // Manual byte loop so we can emit progress as we go. Large PDFs (50MB+)
        // used to give zero feedback during the copy; the per-chunk report
        // also lets the UI surface an ETA via ProgressTracker.
        await using (var src = File.OpenRead(filePath))
        await using (var dst = File.Create(storedPath))
        {
            var total = src.Length;
            var buffer = new byte[81920];
            long copied = 0;
            int read;
            while ((read = await src.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, read), ct);
                copied += read;
                var frac = total > 0 ? (double)copied / total : 0.5;
                progress?.Report(new ProgressReport(
                    StepIndex: 0,
                    StepFraction: frac,
                    DetailKey: "progress.detail.bytes",
                    DetailArg: FormatBytePair(copied, total)));
            }
        }

        progress?.Report(new ProgressReport(0, 1.0));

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
    public async Task<OcrExtractResult?> ExtractTextAsync(
        Guid documentId,
        IProgress<ProgressReport>? progress = null,
        CancellationToken ct = default)
    {
        if (!_documents.TryGetValue(documentId, out var doc))
            return null;

        var isDocx = string.Equals(
            doc.Meta.MimeType,
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            StringComparison.OrdinalIgnoreCase);

        // Step 0: open file
        progress?.Report(new ProgressReport(0, 0));
        var r = await Task.Run(() => _ocr.Extract(doc.StoredPath, doc.Meta.MimeType), ct);
        progress?.Report(new ProgressReport(0, 1));

        if (!isDocx)
        {
            // Step 1: extract — the OCR call above already did the work, but
            // the plan splits this into two steps so the UI doesn't sit on a
            // single bar for the whole duration.
            progress?.Report(new ProgressReport(1, 1));
        }

        return new OcrExtractResult(r.Text, r.Pages, r.Engine);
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
        Guid documentId,
        IProgress<ProgressReport>? progress = null,
        int progressStepIndex = 0,
        CancellationToken ct = default)
    {
        if (!_documents.TryGetValue(documentId, out var doc)) return null;

        progress?.Report(new ProgressReport(progressStepIndex, 0));

        // Claude vision is one opaque HTTP request that can take 2-15+ minutes
        // for a multi-page PDF. Without periodic synthetic reports the
        // progress bar sits at 0% the whole time. Wrap PDF / image paths in
        // CreepingProgress so the bar visibly advances from 0 → 90% over the
        // baseline window and the user gets honest "still working" feedback.
        LayoutDocument? layout = doc.Meta.MimeType switch
        {
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
                => await Task.Run(() => _docxReader.Read(doc.StoredPath), ct),

            "application/pdf" => await CreepingProgress.RunAsync(
                async innerCt => await _layout.ExtractFromPdfAsync(
                    await File.ReadAllBytesAsync(doc.StoredPath, innerCt),
                    preExtractedImages: null,
                    sourceFileName: doc.Meta.Filename,
                    ct: innerCt),
                progress, progressStepIndex, baselineSeconds: 180, ct),

            "image/png" or "image/jpeg" or "image/gif" or "image/bmp" or "image/webp"
                or "image/tiff" => await CreepingProgress.RunAsync(
                    async innerCt => await _layout.ExtractFromImageAsync(
                        await File.ReadAllBytesAsync(doc.StoredPath, innerCt),
                        doc.Meta.MimeType,
                        sourceFileName: doc.Meta.Filename,
                        ct: innerCt),
                    progress, progressStepIndex, baselineSeconds: 45, ct),

            _ => throw new InvalidOperationException(
                $"Layout extraction is not supported for '{doc.Meta.MimeType}'. Upload a PDF, DOCX, or image."),
        };
        progress?.Report(new ProgressReport(progressStepIndex, 1));
        return layout;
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
    public async Task<LayoutDocument> ReadDocxAsLayoutAsync(
        string docxPath,
        IProgress<ProgressReport>? progress = null,
        int progressStepIndex = 0,
        CancellationToken ct = default)
    {
        progress?.Report(new ProgressReport(progressStepIndex, 0));
        var layout = await Task.Run(() => _docxReader.Read(docxPath), ct);
        progress?.Report(new ProgressReport(progressStepIndex, 1));
        return layout;
    }

    private static string SanitiseFileName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name;
    }

    // -- proofread + package -------------------------------------------------

    public async Task<(LayoutDocument Layout, ProofreadReport Report)> ProofreadAsync(
        LayoutDocument layout,
        bool? autoApply = null,
        IProgress<ProgressReport>? progress = null,
        int progressStepIndex = 0,
        CancellationToken ct = default)
    {
        var effective = autoApply ?? _secrets.Get().AutoProofread;
        progress?.Report(new ProgressReport(progressStepIndex, 0));
        var result = await CreepingProgress.RunAsync(
            innerCt => _proofread.ProofreadAsync(layout, effective, innerCt),
            progress, progressStepIndex, baselineSeconds: 90, ct);
        progress?.Report(new ProgressReport(progressStepIndex, 1));
        return result;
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
        IProgress<ProgressReport>? progress = null,
        int progressBaseStepIndex = 0,
        CancellationToken ct = default)
    {
        var safeTitle = SanitiseFileName(bookTitle);
        var rootDir = Path.Combine(_exportsDir, safeTitle + "_package");
        Directory.CreateDirectory(rootDir);

        var imageService = describeImages && _imageService.IsConfigured ? _imageService : null;
        _logger.Info("package", $"Packaging '{bookTitle}' ({layout.Blocks.Count} blocks, {layout.Images.Count} images, describeImages={imageService is not null})");
        var result = await _packager.PackageAsync(
            layout, rootDir, bookTitle, _braille, imageService, language, grade,
            progress, progressBaseStepIndex, ct);
        _logger.Info("package", $"Wrote {result.Images.Count} image bundle(s) under {result.RootDir}");
        return result;
    }

    /// <summary>
    /// DOCX hujjatini ochib, har matn run'ini brayl unicode'ga aylantirib
    /// yangi DOCX faylga yozadi. Lokal, AI'siz, internet talab qilmaydi.
    /// Saqlanadi: paragraf, sarlavha, jadval, alignment, footnote. Olib
    /// tashlanadi: rang, qalin, kursiv, shrift, tasvirlar.
    /// </summary>
    public async Task<string> ConvertDocxToBrailleAsync(
        Guid docId,
        string language = "uz-latn",
        int grade = 1,
        IProgress<ProgressReport>? progress = null,
        int progressBaseStepIndex = 0,
        CancellationToken ct = default)
    {
        if (!_documents.TryGetValue(docId, out var doc))
            throw new InvalidOperationException($"Hujjat {docId} topilmadi.");

        if (!string.Equals(doc.Meta.MimeType,
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Brayl unicode konvertatsiyasi faqat DOCX hujjatlar uchun ishlaydi.");
        }

        // 1) DOCX'ni o'qish
        progress?.Report(new ProgressReport(progressBaseStepIndex, 0));
        var inputBytes = await File.ReadAllBytesAsync(doc.StoredPath, ct);
        progress?.Report(new ProgressReport(progressBaseStepIndex, 1));

        // 2) Brayl tarjima
        progress?.Report(new ProgressReport(progressBaseStepIndex + 1, 0));
        var outputBytes = await Task.Run(
            () => _docxBrailleConverter.Convert(inputBytes, language, grade), ct);
        progress?.Report(new ProgressReport(progressBaseStepIndex + 1, 1));

        // 3) Yangi DOCX'ni yozish — exports/{title}_brayl.docx
        progress?.Report(new ProgressReport(progressBaseStepIndex + 2, 0));
        var baseName = Path.GetFileNameWithoutExtension(doc.Meta.Filename);
        var outName = SanitiseFileName(baseName) + "_brayl.docx";
        var outPath = Path.Combine(_exportsDir, outName);
        await File.WriteAllBytesAsync(outPath, outputBytes, ct);
        progress?.Report(new ProgressReport(progressBaseStepIndex + 2, 1));

        _logger.Info("braille-unicode", $"Wrote {outPath} ({outputBytes.Length:N0} bayt, til={language}, daraja={grade})");
        return outPath;
    }

    // -- standalone extraction (Tezkor ajratish tugmalari) ------------------

    /// <summary>
    /// Walk every Table block in <paramref name="layout"/> and write one
    /// .xlsx + _meaning.txt pair per table under
    /// exports/&lt;bookTitle&gt;_tables/. Returns the directory path.
    /// </summary>
    public async Task<string> ExtractTablesAsync(
        LayoutDocument layout,
        string bookTitle,
        bool explain = true,
        IProgress<ProgressReport>? progress = null,
        int progressStepIndex = 0,
        CancellationToken ct = default)
    {
        var outDir = Path.Combine(_exportsDir, SanitiseFileName(bookTitle) + "_tables");
        var ai = explain && _tableService.IsConfigured ? _tableService : null;
        var files = await _tableExtractor.ExtractAsync(layout, outDir, bookTitle, ai, progress, progressStepIndex, ct);
        _logger.Info("extract", $"Tables: wrote {files.Count} jadval to {outDir} (AI={ai is not null})");
        return outDir;
    }

    /// <summary>
    /// Write every image in <paramref name="layout"/>.Images to
    /// exports/&lt;bookTitle&gt;_images/. When the routed Image provider has
    /// an API key, each image also gets a _description.txt sidecar.
    /// </summary>
    public async Task<string> ExtractImagesAsync(
        LayoutDocument layout,
        string bookTitle,
        bool describe = true,
        IProgress<ProgressReport>? progress = null,
        int progressStepIndex = 0,
        CancellationToken ct = default)
    {
        var outDir = Path.Combine(_exportsDir, SanitiseFileName(bookTitle) + "_images");
        var describer = describe && _imageService.IsConfigured ? _imageService : null;
        var files = await _imageExtractor.ExtractAsync(layout, outDir, describer, bookTitle, progress, progressStepIndex, ct);
        _logger.Info("extract", $"Images: wrote {files.Count} rasm to {outDir} (describe={describer is not null})");
        return outDir;
    }

    /// <summary>
    /// Write every Code block in <paramref name="layout"/> to
    /// exports/&lt;bookTitle&gt;_codes/&lt;name&gt;.&lt;ext&gt;.
    /// </summary>
    public async Task<string> ExtractCodesAsync(
        LayoutDocument layout,
        string bookTitle,
        bool explain = true,
        IProgress<ProgressReport>? progress = null,
        int progressStepIndex = 0,
        CancellationToken ct = default)
    {
        var outDir = Path.Combine(_exportsDir, SanitiseFileName(bookTitle) + "_codes");
        var ai = explain && _codeService.IsConfigured ? _codeService : null;
        var files = await _codeExtractor.ExtractAsync(layout, outDir, bookTitle, ai, progress, progressStepIndex, ct);
        _logger.Info("extract", $"Codes: wrote {files.Count} kod faylini {outDir} (AI={ai is not null})");
        return outDir;
    }

    // -- token estimate (har tugma yonida ko'rsatish uchun) ----------------

    /// <summary>
    /// Har sahifa tugmasi uchun taxminiy AI tokenlar sonini hisoblaydi. Lokal
    /// (Tesseract, DOCX→brayl) tugmalar uchun nol qaytaradi — bu UI'da "lokal"
    /// deb belgilanadi. Hujjat yo'q bo'lsa hammasi bo'sh keladi.
    /// </summary>
    public async Task<DocumentEstimates?> EstimateAsync(Guid docId, CancellationToken ct = default)
    {
        if (!_documents.TryGetValue(docId, out var doc)) return null;

        var isDocx = string.Equals(doc.Meta.MimeType,
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            StringComparison.OrdinalIgnoreCase);
        var isImage = doc.Meta.MimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
        var isPdf = string.Equals(doc.Meta.MimeType, "application/pdf", StringComparison.OrdinalIgnoreCase);

        int extractTokens = 0;       // Matn ajratish — OCR (lokal bo'lishi mumkin) yoki AI
        int layoutTokens  = 0;       // Word'ga aylantirish va boshqalar — AI Layout
        int proofreadTokens = 0;
        int imageTokens = 0;

        if (isPdf)
        {
            // PDF → AI vision: ~bytes/2500 + system prompt + qaytarish
            layoutTokens = doc.Meta.SizeBytes > 0 ? (int)(doc.Meta.SizeBytes / 2500) + 500 : 1000;
            extractTokens = layoutTokens; // PDF → matn ham AI vision orqali
        }
        else if (isImage)
        {
            // Rasm → vision ~1500
            layoutTokens  = 1500 + 300;
            extractTokens = _ocr.HasTesseract ? 0 : layoutTokens;
        }
        else if (isDocx)
        {
            // DOCX → lokal o'qish, AI'siz Layout
            extractTokens = 0;
            // Lekin Word'ga "qayta yozish" hali ham AI tahliliga muhtoj bo'lmasligi
            // mumkin (DocxReader bor) — biz 0 deb qo'yamiz, "lokal" deb ko'rsatamiz.
            layoutTokens = 0;
        }

        // Brayl kitob to'plami — Layout + proofread + image describe.
        proofreadTokens = isDocx ? 0 : (int)(layoutTokens * 0.6); // proofread ko'p matn → kichikroq
        // Layout'dan rasmlar soni allaqachon ma'lum emas — taxminiy: PDF/rasmlar
        // uchun 10 ta rasm → 15000 tokens.
        var ballparkImages = isPdf ? 10 : (isImage ? 1 : 0);
        imageTokens = ballparkImages * 1500;

        await Task.CompletedTask;
        return new DocumentEstimates(
            ExtractTokens:   extractTokens,
            ConvertTokens:   layoutTokens,
            PackageTokens:   layoutTokens + proofreadTokens + imageTokens,
            QuickTableTokens: layoutTokens + 400,       // jadval AI: kichik
            QuickImageTokens: layoutTokens + imageTokens,
            QuickCodeTokens:  layoutTokens + 300,
            BrailleDocxTokens: 0,                       // lokal
            IsLocalDocx: isDocx);
    }

    /// <summary>Har tugma uchun taxminiy token soni — UI label'ga moslashtirilgan.</summary>
    public sealed record DocumentEstimates(
        int ExtractTokens,
        int ConvertTokens,
        int PackageTokens,
        int QuickTableTokens,
        int QuickImageTokens,
        int QuickCodeTokens,
        int BrailleDocxTokens,
        bool IsLocalDocx);

    // -- printing ------------------------------------------------------------

    public string? PrintBrfFile(string brfPath, IWin32Window? owner = null)
    {
        _logger.Info("print", $"Printing {brfPath}");
        var name = _print.PrintBrfFile(brfPath, owner);
        _logger.Info("print", name is null ? "User cancelled" : $"Sent to {name}");
        return name;
    }

    // -- embossing -----------------------------------------------------------

    /// <summary>Installed Windows printer names (embossers included).</summary>
    public static IReadOnlyList<string> InstalledPrinters() => RawPrinterHelper.InstalledPrinters();

    /// <summary>Load a braille source file (.brf/.brl/.txt/.docx) as BRF text.</summary>
    public EmbossSource LoadEmbossSource(string path)
    {
        _logger.Info("emboss", $"Loading source {path}");
        return _embosser.Load(path);
    }

    /// <summary>Impose BRF text into a ready-to-send byte stream for the embosser.</summary>
    public byte[] FormatEmboss(string brf, EmbossOptions opts, string? title) =>
        _embosser.Format(brf, opts, title);

    /// <summary>Stream formatted BRF straight to a printer queue (RAW passthrough).</summary>
    public void EmbossRaw(string printerName, byte[] data)
    {
        _logger.Info("emboss", $"Embossing {data.Length:N0} bytes → {printerName}");
        _embosser.Emboss(printerName, data);
    }

    /// <summary>Save the formatted BRF stream to a file.</summary>
    public void SaveEmbossBrf(string path, byte[] data)
    {
        _logger.Info("emboss", $"Saving BRF {path} ({data.Length:N0} bytes)");
        _embosser.SaveBrf(path, data);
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

    private static string FormatBytePair(long copied, long total)
    {
        static string F(long b)
        {
            if (b < 1024) return $"{b} B";
            if (b < 1024 * 1024) return $"{b / 1024.0:0.#} KB";
            if (b < 1024L * 1024 * 1024) return $"{b / (1024.0 * 1024):0.##} MB";
            return $"{b / (1024.0 * 1024 * 1024):0.##} GB";
        }
        return total > 0 ? $"{F(copied)} / {F(total)}" : F(copied);
    }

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
