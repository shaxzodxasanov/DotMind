// Renders the latest pipeline result as large Unicode Braille + tactile preview.
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DotMind.Core;
using DotMind.Desktop.Services;

namespace DotMind.Desktop.ViewModels;

public sealed partial class BrailleReaderViewModel : ObservableObject
{
    private readonly DotMindApiClient _api;
    private readonly AppStateService _state;
    private readonly SpeechService _speech;

    [ObservableProperty] private string brailleText = "⠠⠺⠑⠇⠉⠕⠍⠑ ⠞⠕ ⠠⠙⠕⠞⠠⠍⠊⠝⠙";
    [ObservableProperty] private string alternativeText = "Welcome to DotMind";
    [ObservableProperty] private double cellSize = 32;
    [ObservableProperty] private string textInput = "Salom Dunyo";
    [ObservableProperty] private string language = "uz-latn";
    [ObservableProperty] private string statusText = "Ready.";

    public string[] Languages { get; } = new[] { "uz-latn", "uz-cyrl", "en-us-g1", "en-us-g2", "math" };

    public BrailleReaderViewModel(DotMindApiClient api, AppStateService state, SpeechService speech)
    {
        _api = api;
        _state = state;
        _speech = speech;
        if (_state.ActiveJob?.ResultUnicode is { } u)
        {
            BrailleText = u;
            AlternativeText = _state.ActiveJob.CleanedText ?? "";
        }
    }

    [RelayCommand]
    public async Task TranslateAsync()
    {
        StatusText = "Translating…";
        try
        {
            var resp = await _api.TranslateAsync(new BrailleTranslateRequest(TextInput, Language));
            if (resp is null) { StatusText = "Backend offline."; return; }
            BrailleText = resp.Unicode;
            AlternativeText = TextInput;
            StatusText = $"Translated · {resp.CellCount} cells · table={resp.TableUsed}";
        }
        catch (Exception ex) { StatusText = ex.Message; }
    }

    [RelayCommand]
    private void Speak() => _speech.Speak(AlternativeText);

    [RelayCommand]
    private void Stop() => _speech.Stop();

    [RelayCommand]
    private void Bigger() => CellSize = Math.Min(72, CellSize + 4);

    [RelayCommand]
    private void Smaller() => CellSize = Math.Max(16, CellSize - 4);
}
