// Deterministic offline stub for text cleanup. Mirrors backend StubAiService:
// simple typo fixes + whitespace normalisation. No external calls.

using System.Text.RegularExpressions;

namespace DotMind.Desktop.Engine;

public sealed record CleanResult(string Text, int Corrections, IReadOnlyList<string> Notes);

public sealed class AiService
{
    private static readonly (string Bad, string Good)[] CommonTypos =
    [
        (" teh ",       " the "),
        (" adn ",       " and "),
        (" recieve",    " receive"),
        (" seperate",   " separate"),
        ("  ",          " "),
    ];

    private static readonly Regex TrailingWs = new(@"[ \t]+$", RegexOptions.Compiled | RegexOptions.Multiline);

    public string Name => "stub";
    public bool IsLive => false;

    public CleanResult CleanText(string text, string? languageHint = null)
    {
        var cleaned = text;
        var notes = new List<string>();
        var corrections = 0;

        foreach (var (bad, good) in CommonTypos)
        {
            if (cleaned.Contains(bad))
            {
                cleaned = cleaned.Replace(bad, good);
                corrections++;
                notes.Add($"replaced '{bad.Trim()}' with '{good.Trim()}'");
            }
        }

        cleaned = TrailingWs.Replace(cleaned, "").Trim();
        if (notes.Count == 0)
            notes.Add("no corrections needed (stub heuristics)");

        return new CleanResult(cleaned, corrections, notes);
    }

    public ImageInsight DescribeImage(byte[] imageBytes, string mimeType)
    {
        var sizeKb = imageBytes.Length / 1024;
        var summary =
            $"An uploaded image, approximately {sizeKb} kB in size. " +
            "Detailed AI vision is disabled in offline mode.";
        return new ImageInsight(
            Summary: summary,
            LongDescription:
                "The image is being analysed by the offline stub. For visually " +
                "impaired users, the system normally describes the scene, " +
                "identifies objects and their positions, names dominant colours, " +
                "and explains the mood.",
            Objects: [new DetectedObjectDto("unknown", 0.0, "full-frame")],
            Colors: ["unknown"],
            Mood: null);
    }
}

public sealed record DetectedObjectDto(string Label, double Confidence, string Position);

public sealed record ImageInsight(
    string Summary,
    string LongDescription,
    IReadOnlyList<DetectedObjectDto> Objects,
    IReadOnlyList<string> Colors,
    string? Mood);
