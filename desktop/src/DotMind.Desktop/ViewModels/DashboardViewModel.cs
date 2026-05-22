// Dashboard — recent documents + at-a-glance integration health.
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DotMind.Core;
using DotMind.Desktop.Services;

namespace DotMind.Desktop.ViewModels;

public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly DotMindApiClient _api;
    private readonly AppStateService _state;

    public ObservableCollection<DocumentRead> RecentDocuments { get; } = new();
    public ObservableCollection<BrailleJobRead> RecentJobs { get; } = new();

    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private string greeting = "Welcome to DotMind";
    [ObservableProperty] private string subhead = "Drop a PDF or image to start translating to Braille.";

    public DashboardViewModel(DotMindApiClient api, AppStateService state)
    {
        _api = api;
        _state = state;
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        IsLoading = true;
        try
        {
            var docs = await _api.ListDocumentsAsync();
            RecentDocuments.Clear();
            foreach (var d in docs.Take(8)) RecentDocuments.Add(d);

            var jobs = await _api.ListJobsAsync();
            RecentJobs.Clear();
            foreach (var j in jobs.Take(8)) RecentJobs.Add(j);
        }
        finally { IsLoading = false; }
    }
}
