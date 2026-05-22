// Streams the export endpoint to a user-chosen location on disk.
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DotMind.Desktop.Services;
using Microsoft.Win32;

namespace DotMind.Desktop.ViewModels;

public sealed partial class ExportViewModel : ObservableObject
{
    private readonly DotMindApiClient _api;
    private readonly AppStateService _state;

    public string[] Formats { get; } = new[] { "brf", "brl", "txt", "docx", "pdf", "mp3" };

    [ObservableProperty] private string format = "brf";
    [ObservableProperty] private string status = "Pick a format and save.";
    [ObservableProperty] private bool isExporting;

    public ExportViewModel(DotMindApiClient api, AppStateService state)
    {
        _api = api;
        _state = state;
    }

    [RelayCommand]
    public async Task ExportAsync()
    {
        var job = _state.ActiveJob;
        if (job is null) { Status = "No active job to export. Run the pipeline first."; return; }

        var dlg = new SaveFileDialog
        {
            FileName = $"dotmind-{job.Id}.{Format}",
            DefaultExt = Format,
            Filter = $"{Format.ToUpperInvariant()} file (*.{Format})|*.{Format}|All files (*.*)|*.*",
        };
        if (dlg.ShowDialog() != true) return;

        IsExporting = true;
        Status = $"Downloading {Format.ToUpperInvariant()}…";
        try
        {
            await using var stream = await _api.ExportAsync(job.Id, Format);
            await using var file = File.Create(dlg.FileName);
            await stream.CopyToAsync(file);
            Status = $"Saved to {dlg.FileName}";
        }
        catch (Exception ex) { Status = ex.Message; }
        finally { IsExporting = false; }
    }
}
