using DotMind.Core;

namespace DotMind.Desktop.Services;

public sealed class AppStateService
{
    public DocumentRead? ActiveDocument { get; private set; }
    public BrailleJobRead? ActiveJob { get; set; }
    public HealthResponse? BackendHealth { get; set; }
    public string? StatusMessage { get; set; }

    /// <summary>
    /// Path of the DOCX produced by the most recent "Convert to DOCX" run for
    /// the current ActiveDocument. The "Braille book bundle" flow prefers
    /// this file over re-asking Claude vision about the original PDF — that
    /// way the user's proofreading edits flow into the braille output and we
    /// don't pay for two layout passes on the same content.
    /// </summary>
    public string? ConvertedDocxPath { get; private set; }
    public Guid? ConvertedFromDocumentId { get; private set; }

    public event Action? StateChanged;
    public void NotifyChanged() => StateChanged?.Invoke();

    /// <summary>
    /// Replace the active document. Any prior <see cref="ActiveJob"/> is cleared
    /// (it belonged to the previous document and would mislead the export flow).
    /// </summary>
    public void SetActiveDocument(DocumentRead? document)
    {
        ActiveDocument = document;
        ActiveJob = null;
        // The converted DOCX cache is tied to a specific document — drop it
        // when the active document changes.
        ConvertedDocxPath = null;
        ConvertedFromDocumentId = null;
        NotifyChanged();
    }

    /// <summary>Remember which DOCX file was produced for which document.</summary>
    public void SetConvertedDocx(Guid documentId, string docxPath)
    {
        ConvertedDocxPath = docxPath;
        ConvertedFromDocumentId = documentId;
        NotifyChanged();
    }

    /// <summary>Returns the cached DOCX path if it still belongs to the given document and exists on disk.</summary>
    public string? GetConvertedDocxFor(Guid documentId)
    {
        if (ConvertedFromDocumentId != documentId) return null;
        if (string.IsNullOrEmpty(ConvertedDocxPath)) return null;
        return File.Exists(ConvertedDocxPath) ? ConvertedDocxPath : null;
    }
}
