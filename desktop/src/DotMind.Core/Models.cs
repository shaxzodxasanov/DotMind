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

public sealed record BrailleTranslateRequest(
    string Text,
    string Language = "uz-latn",
    int Grade = 1);

public sealed record BrailleTranslateResponse(
    string Unicode,
    string Brf,
    string Language,
    int Grade,
    string TableUsed,
    int CellCount);

public sealed record PipelineRunRequest(
    string Language = "uz-latn",
    int Grade = 1,
    bool RunOcr = true,
    bool RunAiClean = true,
    bool DetectFormulas = true,
    bool DetectTables = true);

public sealed record BrailleJobRead(
    Guid Id,
    Guid DocumentId,
    string Status,
    string Stage,
    string Language,
    int Grade,
    string? CleanedText,
    string? ResultUnicode,
    string? ResultBrf,
    string? Error,
    DateTime StartedAt,
    DateTime? FinishedAt,
    string? OcrEngine = null,
    int OcrPages = 0,
    string? OcrText = null);

public sealed record OcrExtractResult(string Text, int Pages, string Engine);

public sealed record DetectedObject(string Label, double Confidence, string Position);

public sealed record ImageDescriptionResponse(
    string Summary,
    string LongDescription,
    DetectedObject[] Objects,
    string? TextInImage,
    string[] Colors,
    string? Mood,
    string BrailleUnicode,
    string? AudioUrl);

public sealed record DetectedTable(
    string[] Headers,
    string[][] Rows,
    string Linearized,
    string BrailleUnicode);

public sealed record TableResponse(DetectedTable[] Tables);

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

public static class JsonContext
{
    public static readonly JsonSerializerOptions Default = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}
