// Audio playback for the cleaned text of the active job. Uses System.Speech as
// the primary source so we don't need to wire MP3 streams into MediaPlayer.
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DotMind.Desktop.Services;

namespace DotMind.Desktop.ViewModels;

public sealed partial class AudioPlayerViewModel : ObservableObject
{
    private readonly AppStateService _state;
    private readonly SpeechService _speech;

    [ObservableProperty] private double speed = 1.0;
    [ObservableProperty] private string sourceText = "Open a document, run the pipeline, then come back here to hear the result narrated.";
    [ObservableProperty] private string status = "Idle.";
    [ObservableProperty] private string voice = "default";

    public IReadOnlyList<string> AvailableVoices { get; }

    public AudioPlayerViewModel(AppStateService state, SpeechService speech)
    {
        _state = state;
        _speech = speech;
        AvailableVoices = speech.IsAvailable ? speech.AvailableVoices : new[] { "(none installed)" };
        if (_state.ActiveJob?.CleanedText is { } t) SourceText = t;
    }

    [RelayCommand]
    private void Play()
    {
        Status = "Playing…";
        _speech.Speak(SourceText, Speed);
    }

    [RelayCommand]
    private void Stop()
    {
        _speech.Stop();
        Status = "Stopped.";
    }
}
