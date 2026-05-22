// Runs table detection against the active document and renders both the
// original cells and the linearised, screen-reader-friendly version.
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DotMind.Core;
using DotMind.Desktop.Services;

namespace DotMind.Desktop.ViewModels;

public sealed partial class TableViewModel : ObservableObject
{
    private readonly DotMindApiClient _api;
    private readonly AppStateService _state;

    public ObservableCollection<DetectedTable> Tables { get; } = new();

    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private string status = "Run pipeline first, then detect tables here.";

    public TableViewModel(DotMindApiClient api, AppStateService state)
    {
        _api = api;
        _state = state;
    }

    [RelayCommand]
    public async Task DetectAsync()
    {
        if (_state.ActiveDocument is null)
        {
            Status = "No active document.";
            return;
        }
        IsLoading = true;
        try
        {
            var resp = await _api.DetectTablesAsync(_state.ActiveDocument.Id);
            Tables.Clear();
            if (resp is not null)
            {
                foreach (var t in resp.Tables) Tables.Add(t);
                Status = $"Detected {Tables.Count} table(s).";
            }
            else { Status = "No tables found, or OCR has not run yet."; }
        }
        catch (Exception ex) { Status = ex.Message; }
        finally { IsLoading = false; }
    }
}
