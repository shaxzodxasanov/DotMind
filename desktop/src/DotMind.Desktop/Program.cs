using DotMind.Desktop.Services;
using DotMind.Desktop.Forms;
using DotMind.Desktop.Localization;
using Microsoft.Extensions.DependencyInjection;

namespace DotMind.Desktop;

internal static class Program
{
    public static IServiceProvider Services { get; private set; } = null!;

    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        // Discover translations next to the .exe BEFORE constructing any form
        // or service — Strings.T() lookups would otherwise return raw keys.
        // The folder ships with the build (see DotMind.Desktop.csproj copy
        // rules); if it has gone missing we surface a clear MessageBox and
        // exit rather than render an English fallback.
        var languagesDir = Path.Combine(AppContext.BaseDirectory, "languages");
        try
        {
            Strings.Load(languagesDir);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Til fayllari (languages/*.ini) yuklanmadi:\n\n{ex.Message}",
                "DotMind",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            Environment.Exit(1);
            return;
        }

        var services = new ServiceCollection();

        // Local engine — no backend, everything runs in-process.
        services.AddSingleton<LocalEngine>();
        services.AddSingleton<AppStateService>();

        // Forms — only the four pages the simplified shell exposes.
        services.AddTransient<ShellForm>();
        services.AddTransient<DashboardPage>();
        services.AddTransient<OcrProcessingPage>();
        services.AddTransient<ExportPage>();
        services.AddTransient<SettingsPage>();

        Services = services.BuildServiceProvider();

        var shell = Services.GetRequiredService<ShellForm>();
        Application.Run(shell);
    }
}
