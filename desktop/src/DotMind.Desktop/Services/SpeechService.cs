// Wraps System.Speech for narration. Uses synthesizer voices installed on the
// system; falls back gracefully if none are present.
using System.Speech.Synthesis;

namespace DotMind.Desktop.Services;

public sealed class SpeechService : IDisposable
{
    private readonly SpeechSynthesizer? _synth;

    public SpeechService()
    {
        try
        {
            _synth = new SpeechSynthesizer();
            _synth.SetOutputToDefaultAudioDevice();
        }
        catch
        {
            _synth = null;
        }
    }

    public bool IsAvailable => _synth is not null;

    public IReadOnlyList<string> AvailableVoices =>
        _synth?.GetInstalledVoices().Select(v => v.VoiceInfo.Name).ToArray()
        ?? Array.Empty<string>();

    public void Speak(string text, double rate = 1.0)
    {
        if (_synth is null || string.IsNullOrWhiteSpace(text)) return;
        try
        {
            _synth.SpeakAsyncCancelAll();
            // Rate range: -10..10. We map 0.5x..2.0x speed to -5..+5.
            _synth.Rate = Math.Clamp((int)Math.Round((rate - 1.0) * 10), -10, 10);
            _synth.SpeakAsync(text);
        }
        catch
        {
            // Surface as a no-op; UI can show a banner if needed.
        }
    }

    public void Stop()
    {
        try { _synth?.SpeakAsyncCancelAll(); } catch { /* ignore */ }
    }

    public void Dispose() => _synth?.Dispose();
}
