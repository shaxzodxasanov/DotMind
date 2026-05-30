// Known braille embosser presets.
//
// An embosser spec is just the default page geometry and capabilities the
// EmbossDialog seeds its fields from — the user can override every value, so
// these are starting points, not hard limits (except MaxCellsPerLine, which
// the dialog uses to clamp the line width).
//
// Two production embossers are pre-defined per the user's hardware:
//   - Index Everest-D V4 : cut-sheet, max 42 cells/line, interpoint
//   - Braillo 650 SW2    : roll-fed, max 44 cells/line, interpoint
// Both are driven in plain-text BRF mode (Braille ASCII + CR/LF + form feed);
// we always impose the page layout ourselves and stream raw BRF to the queue.

namespace DotMind.Desktop.Engine.Emboss;

public sealed record EmbosserModel(
    string Id,
    string DisplayName,
    int DefaultCellsPerLine,
    int MaxCellsPerLine,
    int DefaultLinesPerPage,
    bool Interpoint);

public static class EmbosserModels
{
    public static readonly EmbosserModel EverestV4 = new(
        Id: "index-everest-v4",
        DisplayName: "Index Everest-D V4",
        DefaultCellsPerLine: 40,
        MaxCellsPerLine: 42,
        DefaultLinesPerPage: 28,
        Interpoint: true);

    public static readonly EmbosserModel Braillo650Sw2 = new(
        Id: "braillo-650-sw2",
        DisplayName: "Braillo 650 SW2",
        DefaultCellsPerLine: 40,
        MaxCellsPerLine: 44,
        DefaultLinesPerPage: 28,
        Interpoint: true);

    /// <summary>All presets, in the order the dialog dropdown shows them.</summary>
    public static readonly IReadOnlyList<EmbosserModel> All = new[] { EverestV4, Braillo650Sw2 };

    public static EmbosserModel ById(string id) =>
        All.FirstOrDefault(m => m.Id == id) ?? EverestV4;
}
