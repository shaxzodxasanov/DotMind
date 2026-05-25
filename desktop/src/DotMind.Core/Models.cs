// DotMind shared DTOs. Mirror the FastAPI Pydantic schemas. Kept deliberately
// thin — every model maps directly to a JSON shape returned by the backend.
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DotMind.Core;

public sealed record HealthIntegration(string Name, bool Live);

public sealed record HealthBraille(string Engine, bool Live, string[] BundledTables);

public sealed record HealthIntegrations(HealthIntegration Ai, HealthIntegration Ocr, HealthBraille Braille);

public sealed record HealthResponse(
    string Status,
    string Version,
    string Env,
    HealthIntegrations Integrations,
    string[] Languages);

public sealed record DocumentRead(
    Guid Id,
    string Filename,
    string MimeType,
    long SizeBytes,
    string? Language,
    string? SourceText,
    DateTime UploadedAt);

public sealed record DocumentUploadResponse(
    Guid Id,
    string Filename,
    string MimeType,
    long SizeBytes);

public sealed record OcrExtractResult(string Text, int Pages, string Engine);

public sealed record UserSettingsRead(
    Guid Id,
    double VoiceSpeed,
    string VoiceName,
    string ContrastMode,
    double FontScale,
    string DefaultLanguage,
    int DefaultGrade,
    bool OfflineMode,
    bool CloudSync);

public sealed record UserSettingsUpdate(
    double? VoiceSpeed = null,
    string? VoiceName = null,
    string? ContrastMode = null,
    double? FontScale = null,
    string? DefaultLanguage = null,
    int? DefaultGrade = null,
    bool? OfflineMode = null,
    bool? CloudSync = null);

// -- Layout extraction (etap 2) ------------------------------------------
//
// LayoutDocument is the canonical intermediate form between input (PDF/DOCX
// scanned via Claude) and output (the rebuilt DOCX, the proofreading view,
// the per-image extraction). Each block carries enough metadata for the
// docx-writer to pick the right style and for the image extractor to file
// figures under the correct chapter/section folder.

public enum BlockType
{
    Paragraph,
    Heading1,
    Heading2,
    Heading3,
    BulletItem,
    NumberedItem,
    Table,
    Image,
    Formula,
    Caption,
    /// <summary>Footnote / snoska — preserved separately so DocxBuilder emits real Word footnotes.</summary>
    Footnote,
    PageBreak,
    /// <summary>Source-code block (HTML / JavaScript / Python / CSS / SQL / shell).</summary>
    Code,
}

public sealed record TextSpan(
    string Text,
    bool Bold = false,
    bool Italic = false,
    bool Underline = false);

public sealed record LayoutBlock(
    BlockType Type,
    IReadOnlyList<TextSpan> Spans,
    // For Table: each row is a list of cells, each cell is a list of spans.
    IReadOnlyList<IReadOnlyList<IReadOnlyList<TextSpan>>>? TableRows = null,
    // For Image: a reference into LayoutDocument.Images, populated by the extractor.
    string? ImageRef = null,
    // For Formula: LaTeX source. The packager converts it through liblouis
    // ru-math.ctb so the braille output uses Russian math notation.
    string? Latex = null,
    // Page (1-based) the block came from, used for the proofreading diff view.
    int Page = 0,
    // Filled in by the extractor when the block sits under a numbered structure.
    int? ChapterNumber = null,
    int? SectionNumber = null,
    int? FigureNumber = null,
    /// <summary>Caption-derived file name for image blocks (e.g. "1.06-rasm Grafik interfeys").</summary>
    string? ImageOriginalName = null,
    /// <summary>Source label for table blocks (e.g. "1.01-jadval"). Drives the .xlsx file name.</summary>
    string? TableName = null,
    /// <summary>One-sentence purpose Claude inferred for a table. Goes into _meaning.txt.</summary>
    string? TablePurpose = null,
    /// <summary>Title of the enclosing chapter; used to build the chapter folder name.</summary>
    string? ChapterTitle = null,
    /// <summary>Code language hint for Code blocks: "html", "javascript", "python", "css", "sql", "shell", or null.</summary>
    string? CodeLang = null,
    /// <summary>Optional source file name carried in the textbook ("index.html"). Drives the on-disk name.</summary>
    string? CodeFile = null);

public sealed record ExtractedImage(
    string Ref,
    byte[] Bytes,
    string MediaType,
    int Page,
    int? ChapterNumber,
    int? SectionNumber,
    int? FigureNumber,
    string? CaptionText,
    /// <summary>File name to use on disk, e.g. "1.06-rasm Grafik interfeys".</summary>
    string? OriginalName = null);

public sealed record LayoutDocument(
    string? Title,
    IReadOnlyList<LayoutBlock> Blocks,
    IReadOnlyList<ExtractedImage> Images,
    int PageCount,
    string ExtractedBy);   // "claude-vision" | "docx-reader" | "ocr-fallback"

// -- Proofreading (etap 3) ----------------------------------------------

public enum IssueKind
{
    Spelling,
    Grammar,
    Math,        // formula notation, wrong operator, missing argument
    ScientificTerm,
    Layout,      // missing heading, lost paragraph break, etc.
    Other,
}

public sealed record ProofreadIssue(
    IssueKind Kind,
    string Original,
    string Suggestion,
    string Explanation,
    int BlockIndex,
    int Page);

public sealed record ProofreadReport(
    IReadOnlyList<ProofreadIssue> Issues,
    bool AutoApplied,
    string Model);

// -- Image + tactile output (etap 4) -------------------------------------

public sealed record ImageDescription(
    string ShortCaption,
    string LongDescription,
    IReadOnlyList<string> Objects,
    IReadOnlyList<string> Colors,
    string? Mood);

public sealed record TactileOutput(
    string? PngPath,
    string? PefPath,
    string? BrfPath);

public sealed record PackagedImage(
    string ImageRef,
    int? ChapterNumber,
    int? SectionNumber,
    int? FigureNumber,
    string OriginalPath,
    string? DescriptionDocxPath,
    string? DescriptionBrlPath,
    TactileOutput? Tactile);

public sealed record BookPackageResult(
    string RootDir,
    string BookDocxPath,
    string? BookBrlPath,
    IReadOnlyList<PackagedImage> Images);

public static class JsonContext
{
    public static readonly JsonSerializerOptions Default = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}
