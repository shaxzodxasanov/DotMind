using DotMind.Core;

namespace DotMind.Desktop.Services;

public sealed class AppStateService
{
    public DocumentRead? ActiveDocument { get; private set; }
    public BrailleJobRead? ActiveJob { get; set; }
    public HealthResponse? BackendHealth { get; set; }
    public string? StatusMessage { get; set; }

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
        NotifyChanged();
    }
}
