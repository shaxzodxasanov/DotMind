// Offline TTS — saves narration as a WAV file via System.Speech.
// Mirrors the shape of backend tts_service.py: returns a TtsResult with the
// path, engine name, and mime-type, ready to feed back to the player or the
// MP3 export pipe (MP3 conversion isn't free without ffmpeg, so we keep WAV).

using System.Runtime.Versioning;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;

namespace DotMind.Desktop.Engine;

public sealed record TtsResult(string Path, string Engine, string MimeType);

[SupportedOSPlatform("windows")]
public sealed class TtsService
{
    private readonly string _audioDir;

    public TtsService(string audioDir)
    {
        _audioDir = audioDir;
        Directory.CreateDirectory(_audioDir);
    }

    public TtsResult Synthesize(string text, string? voice = null, double speed = 1.0)
    {
        var path = Path.Combine(_audioDir, $"{Guid.NewGuid():N}.wav");
        try
        {
            using var synth = new SpeechSynthesizer();
            if (!string.IsNullOrWhiteSpace(voice))
            {
                try { synth.SelectVoice(voice); } catch { /* keep default */ }
            }
            synth.Rate = Math.Clamp((int)Math.Round((speed - 1.0) * 10), -10, 10);
            synth.SetOutputToWaveFile(
                path,
                new SpeechAudioFormatInfo(22050, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
            synth.Speak(text);
            synth.SetOutputToNull();
            return new TtsResult(path, "system-speech", "audio/wav");
        }
        catch
        {
            // Silent-WAV stub so the player still has *something* to load.
            WriteSilentWav(path);
            return new TtsResult(path, "silent-stub", "audio/wav");
        }
    }

    private static void WriteSilentWav(string path)
    {
        const int sampleRate = 22050;
        const int seconds = 1;
        const int numSamples = sampleRate * seconds;
        const int dataSize = numSamples * 2;
        const int fileSize = 36 + dataSize;

        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);
        // RIFF header
        w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
        w.Write(fileSize);
        w.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
        // fmt chunk
        w.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
        w.Write(16);            // chunk size
        w.Write((short)1);      // PCM
        w.Write((short)1);      // mono
        w.Write(sampleRate);
        w.Write(sampleRate * 2);// byte rate
        w.Write((short)2);      // block align
        w.Write((short)16);     // bits per sample
        // data chunk
        w.Write(System.Text.Encoding.ASCII.GetBytes("data"));
        w.Write(dataSize);
        for (int i = 0; i < numSamples; i++) w.Write((short)0);
    }
}
