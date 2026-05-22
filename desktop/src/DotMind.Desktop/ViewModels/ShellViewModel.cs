// Header / backend-health binding for the main shell.
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using DotMind.Desktop.Services;

namespace DotMind.Desktop.ViewModels;

public sealed partial class ShellViewModel : ObservableObject
{
    private readonly DotMindApiClient _api;
    private readonly AppStateService _state;

    [ObservableProperty] private string headerTitle = "Build a tactile world";
    [ObservableProperty] private string backendStatusText = "checking backend…";
    [ObservableProperty] private Brush backendStatusBrush =
        new SolidColorBrush(Color.FromRgb(0xF5, 0xB8, 0x2A));

    public ShellViewModel(DotMindApiClient api, AppStateService state)
    {
        _api = api;
        _state = state;
    }

    public async Task InitializeAsync()
    {
        try
        {
            var health = await _api.GetHealthAsync();
            _state.BackendHealth = health;
            if (health is null)
            {
                BackendStatusText = "backend offline";
                BackendStatusBrush = new SolidColorBrush(Color.FromRgb(0xE9, 0x53, 0x6B));
                return;
            }

            var live = health.Integrations.Braille.Live ? "Liblouis live" : "fallback engine";
            var ai = health.Integrations.Ai.Live ? "AI live" : "AI stub";
            BackendStatusText = $"backend ok · {live} · {ai}";
            BackendStatusBrush = new SolidColorBrush(Color.FromRgb(0x3F, 0xC7, 0x8A));
        }
        catch
        {
            BackendStatusText = "backend unreachable";
            BackendStatusBrush = new SolidColorBrush(Color.FromRgb(0xE9, 0x53, 0x6B));
        }
    }
}
