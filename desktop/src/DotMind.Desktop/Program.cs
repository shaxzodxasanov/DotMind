using DotMind.Desktop.Services;
using DotMind.Desktop.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace DotMind.Desktop;

internal static class Program
{
    public static IServiceProvider Services { get; private set; } = null!;

    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        var services = new ServiceCollection();

        // Local engine — no backend, everything runs in-process.
        services.AddSingleton<LocalEngine>();
        services.AddSingleton<SpeechService>();
        services.AddSingleton<AppStateService>();

        // Forms
        services.AddTransient<ShellForm>();
        services.AddTransient<DashboardPage>();
        services.AddTransient<UploadPage>();
        services.AddTransient<OcrProcessingPage>();
        services.AddTransient<BrailleReaderPage>();
        services.AddTransient<ImageDescribePage>();
        services.AddTransient<TablePage>();
        services.AddTransient<AudioPlayerPage>();
        services.AddTransient<ExportPage>();
        services.AddTransient<AccessibilityPage>();
        services.AddTransient<SettingsPage>();

        Services = services.BuildServiceProvider();

        var shell = Services.GetRequiredService<ShellForm>();
        Application.Run(shell);
    }
}
