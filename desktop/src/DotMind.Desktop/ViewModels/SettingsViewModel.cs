// App-level settings: backend URL, offline mode, cloud sync. These mirror
// /api/settings for the persisted bits and store local-only preferences elsewhere.
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DotMind.Core;
using DotMind.Desktop.Services;

namespace DotMind.Desktop.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly DotMindApiClient _api;
    private readonly AccessibilityService _a11y;
    private readonly AppStateService _state;

    [ObservableProperty] private string backendUrl;
    [ObservableProperty] private bool offlineMode;
    [ObservableProperty] private bool cloudSync;
    [ObservableProperty] private string status = "";
    [ObservableProperty] private string brailleEngine = "checking…";
    [ObservableProperty] private string aiEngine = "checking…";
    [ObservableProperty] private string ocrEngine = "checking…";

    public SettingsViewModel(DotMindApiClient api, AccessibilityService a11y, AppStateService state)
    {
        _api = api;
        _a11y = a11y;
        _state = state;
        backendUrl = _api.BaseAddress.ToString();
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        var health = await _api.GetHealthAsync();
        _state.BackendHealth = health;
        if (health is null)
        {
            Status = "Backend unreachable.";
            BrailleEngine = AiEngine = OcrEngine = "n/a";
            return;
        }
        BrailleEngine = $"{health.Integrations.Braille.Engine} · live={health.Integrations.Braille.Live}";
        AiEngine = $"{health.Integrations.Ai.Name} · live={health.Integrations.Ai.Live}";
        OcrEngine = $"{health.Integrations.Ocr.Name} · live={health.Integrations.Ocr.Live}";
        Status = $"DotMind v{health.Version} ({health.Env}).";

        var s = await _api.GetSettingsAsync();
        if (s is not null)
        {
            OfflineMode = s.OfflineMode;
            CloudSync = s.CloudSync;
        }
    }

    [RelayCommand]
    public async Task SaveAsync()
    {
        var patch = new UserSettingsUpdate(OfflineMode: OfflineMode, CloudSync: CloudSync);
        var saved = await _api.UpdateSettingsAsync(patch);
        Status = saved is null ? "Could not save." : "Saved.";
        _a11y.OfflineMode = OfflineMode;
        _a11y.CloudSync = CloudSync;
    }
}
