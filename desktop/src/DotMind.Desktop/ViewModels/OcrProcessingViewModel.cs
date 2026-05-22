// Runs the full braille pipeline against the active document and shows live
// per-stage progress.
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DotMind.Core;
using DotMind.Desktop.Services;

namespace DotMind.Desktop.ViewModels;

public sealed partial class OcrProcessingViewModel : ObservableObject
{
    private readonly DotMindApiClient _api;
    private readonly AppStateService _state;

    [ObservableProperty] private string currentStage = "idle";
    [ObservableProperty] private bool isRunning;
    [ObservableProperty] private string log = "Waiting for a document. Upload one first.";
    [ObservableProperty] private BrailleJobRead? lastJob;
    [ObservableProperty] private string language = "uz-latn";
    [ObservableProperty] private int grade = 1;
    [ObservableProperty] private bool runAiClean = true;
    [ObservableProperty] private bool detectFormulas = true;
    [ObservableProperty] private bool detectTables = true;

    public string[] Languages { get; } = new[] { "uz-latn", "uz-cyrl", "en-us-g1", "en-us-g2" };

    public OcrProcessingViewModel(DotMindApiClient api, AppStateService state)
    {
        _api = api;
        _state = state;
    }

    [RelayCommand]
    public async Task RunAsync()
    {
        var doc = _state.ActiveDocument;
        if (doc is null)
        {
            Log = "No active document. Upload one in the Upload screen first.";
            return;
        }
        IsRunning = true;
        CurrentStage = "queued";
        Log = $"Starting pipeline for {doc.Filename} ({doc.Id})…\n";
        try
        {
            var req = new PipelineRunRequest(Language, Grade, RunAiClean, DetectFormulas, DetectTables);
            var job = await _api.RunPipelineAsync(doc.Id, req);
            LastJob = job;
            _state.ActiveJob = job;
            CurrentStage = job?.Stage ?? "done";
            Log += $"\nFinal status: {job?.Status}\nStage: {job?.Stage}\n";
            if (!string.IsNullOrEmpty(job?.Error)) Log += $"Error: {job.Error}\n";
            if (!string.IsNullOrEmpty(job?.ResultUnicode))
                Log += $"\nBraille preview: {job.ResultUnicode[..Math.Min(80, job.ResultUnicode.Length)]}…\n";
        }
        catch (Exception ex) { Log += $"\nPipeline failed: {ex.Message}\n"; }
        finally { IsRunning = false; }
    }
}
