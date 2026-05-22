// Application bootstrap: wires DI, loads appsettings.json, creates main window.
using System.IO;
using System.Net.Http;
using System.Windows;
using DotMind.Desktop.Services;
using DotMind.Desktop.ViewModels;
using DotMind.Desktop.Views;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DotMind.Desktop;

public partial class App : Application
{
    public static IHost AppHost { get; private set; } = null!;

    protected override async void OnStartup(StartupEventArgs e)
    {
        AppHost = Host.CreateDefaultBuilder()
            .ConfigureAppConfiguration(cfg =>
            {
                cfg.SetBasePath(AppContext.BaseDirectory);
                cfg.AddJsonFile("appsettings.json", optional: true);
                cfg.AddEnvironmentVariables(prefix: "DOTMIND_");
            })
            .ConfigureServices((ctx, services) =>
            {
                var baseUrl = ctx.Configuration["Backend:BaseUrl"] ?? "http://localhost:8000";

                services.AddHttpClient<DotMindApiClient>(c =>
                {
                    c.BaseAddress = new Uri(baseUrl);
                    c.Timeout = TimeSpan.FromMinutes(2);
                });

                services.AddSingleton<AccessibilityService>();
                services.AddSingleton<SpeechService>();
                services.AddSingleton<AppStateService>();

                // View models
                services.AddSingleton<ShellViewModel>();
                services.AddTransient<DashboardViewModel>();
                services.AddTransient<UploadViewModel>();
                services.AddTransient<OcrProcessingViewModel>();
                services.AddTransient<BrailleReaderViewModel>();
                services.AddTransient<ImageDescribeViewModel>();
                services.AddTransient<TableViewModel>();
                services.AddTransient<AudioPlayerViewModel>();
                services.AddTransient<ExportViewModel>();
                services.AddTransient<AccessibilityViewModel>();
                services.AddTransient<SettingsViewModel>();

                // Views — registered so view models can resolve them through the
                // INavigationViewPageProvider contract.
                services.AddTransient<DashboardView>();
                services.AddTransient<UploadView>();
                services.AddTransient<OcrProcessingView>();
                services.AddTransient<BrailleReaderView>();
                services.AddTransient<ImageDescribeView>();
                services.AddTransient<TableView>();
                services.AddTransient<AudioPlayerView>();
                services.AddTransient<ExportView>();
                services.AddTransient<AccessibilityView>();
                services.AddTransient<SettingsView>();

                services.AddSingleton<Shell>();
            })
            .Build();

        await AppHost.StartAsync();

        var shell = AppHost.Services.GetRequiredService<Shell>();
        shell.Show();

        base.OnStartup(e);
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        using (AppHost) { await AppHost.StopAsync(); }
        base.OnExit(e);
    }
}
