using DotMind.Core;

namespace DotMind.Desktop.Services;

public sealed class AppStateService
{
    public DocumentRead? ActiveDocument { get; set; }
    public BrailleJobRead? ActiveJob { get; set; }
    public HealthResponse? BackendHealth { get; set; }
    public string? StatusMessage { get; set; }

    public event Action? StateChanged;
    public void NotifyChanged() => StateChanged?.Invoke();
}
