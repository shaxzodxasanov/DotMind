// Accessibility preferences. Reads + writes /api/settings, and mirrors changes
// into AccessibilityService so the rest of the UI reacts immediately.
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DotMind.Core;
using DotMind.Desktop.Services;

namespace DotMind.Desktop.ViewModels;

public sealed partial class AccessibilityViewModel : ObservableObject
{
    private readonly DotMindApiClient _api;
    private readonly AccessibilityService _a11y;

    [ObservableProperty] private double fontScale = 1.0;
    [ObservableProperty] private string contrastMode = "auto";
    [ObservableProperty] private double voiceSpeed = 1.0;
    [ObservableProperty] private string voiceName = "uz-UZ-MadinaNeural";
    [ObservableProperty] private string defaultLanguage = "uz-latn";
    [ObservableProperty] private int defaultGrade = 1;
    [ObservableProperty] private bool reducedMotion;
    [ObservableProperty] private string status = "";

    public string[] ContrastModes { get; } = { "auto", "light", "dark", "high" };
    public string[] Languages { get; } = { "uz-latn", "uz-cyrl", "en-us-g1", "en-us-g2" };

    public AccessibilityViewModel(DotMindApiClient api, AccessibilityService a11y)
    {
        _api = api;
        _a11y = a11y;
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        var s = await _api.GetSettingsAsync();
        if (s is null) { Status = "Backend offline — using local defaults."; return; }
        FontScale = s.FontScale;
        ContrastMode = s.ContrastMode;
        VoiceSpeed = s.VoiceSpeed;
        VoiceName = s.VoiceName;
        DefaultLanguage = s.DefaultLanguage;
        DefaultGrade = s.DefaultGrade;
        _a11y.FontScale = s.FontScale;
        _a11y.ContrastMode = s.ContrastMode;
        _a11y.VoiceSpeed = s.VoiceSpeed;
        _a11y.VoiceName = s.VoiceName;
        _a11y.DefaultLanguage = s.DefaultLanguage;
        _a11y.DefaultGrade = s.DefaultGrade;
        Status = "Loaded.";
    }

    [RelayCommand]
    public async Task SaveAsync()
    {
        var patch = new UserSettingsUpdate(
            VoiceSpeed: VoiceSpeed,
            VoiceName: VoiceName,
            ContrastMode: ContrastMode,
            FontScale: FontScale,
            DefaultLanguage: DefaultLanguage,
            DefaultGrade: DefaultGrade);
        var saved = await _api.UpdateSettingsAsync(patch);
        Status = saved is null ? "Could not save — backend offline." : "Saved.";
        _a11y.FontScale = FontScale;
        _a11y.ContrastMode = ContrastMode;
        _a11y.VoiceSpeed = VoiceSpeed;
        _a11y.ReducedMotion = ReducedMotion;
    }
}
