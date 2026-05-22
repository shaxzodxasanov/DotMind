// Shared, navigable application state — the "currently selected" document and
// job, exposed as observable properties so all views stay in sync.
using CommunityToolkit.Mvvm.ComponentModel;
using DotMind.Core;

namespace DotMind.Desktop.Services;

public sealed partial class AppStateService : ObservableObject
{
    [ObservableProperty] private DocumentRead? activeDocument;
    [ObservableProperty] private BrailleJobRead? activeJob;
    [ObservableProperty] private HealthResponse? backendHealth;
    [ObservableProperty] private string? statusMessage;
}
