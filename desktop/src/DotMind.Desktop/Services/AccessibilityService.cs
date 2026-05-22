// Tracks user-level accessibility preferences and exposes them to the rest of
// the app as observable state. Persisted via the backend's /api/settings.
using CommunityToolkit.Mvvm.ComponentModel;

namespace DotMind.Desktop.Services;

public sealed partial class AccessibilityService : ObservableObject
{
    [ObservableProperty] private double fontScale = 1.0;
    [ObservableProperty] private string contrastMode = "auto"; // auto / light / dark / high
    [ObservableProperty] private double voiceSpeed = 1.0;
    [ObservableProperty] private string voiceName = "uz-UZ-MadinaNeural";
    [ObservableProperty] private string defaultLanguage = "uz-latn";
    [ObservableProperty] private int defaultGrade = 1;
    [ObservableProperty] private bool offlineMode;
    [ObservableProperty] private bool cloudSync;
    [ObservableProperty] private bool reducedMotion;

    public bool IsDark => ContrastMode is "dark" or "high"
        || (ContrastMode == "auto" && IsSystemDark());

    private static bool IsSystemDark()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int i && i == 0;
        }
        catch { return false; }
    }
}
