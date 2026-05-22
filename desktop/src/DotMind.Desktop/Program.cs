using System.Text.Json;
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

        // Read backend URL from appsettings.json
        var backendUrl = "http://localhost:8000";
        var appsettings = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (File.Exists(appsettings))
        {
            try
            {
                var json = JsonDocument.Parse(File.ReadAllText(appsettings));
                if (json.RootElement.TryGetProperty("Backend", out var backend) &&
                    backend.TryGetProperty("BaseUrl", out var url))
                    backendUrl = url.GetString() ?? backendUrl;
            }
            catch { /* use default */ }
        }

        // Services
        services.AddHttpClient<DotMindApiClient>(c => c.BaseAddress = new Uri(backendUrl));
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
