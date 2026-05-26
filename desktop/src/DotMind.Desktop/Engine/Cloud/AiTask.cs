// The tasks the app routes to AI. Each one can be pointed at a different
// provider in Settings → AI → "Vazifa marshrutlash". Adding a new task here
// requires:
//  1) a new TaskRoutes property + GetForTask switch case (SecretStore.cs)
//  2) a new dropdown in SettingsPage / OcrProcessingPage if it has its own UI
//  3) actual usage in a service (LayoutService, ImageService, ...)

namespace DotMind.Desktop.Engine.Cloud;

public enum AiTask
{
    /// <summary>PDF / image → structured LayoutDocument (vision-heavy).</summary>
    Layout,
    /// <summary>Document proofreading — spelling, grammar, math, scientific terms.</summary>
    Proofread,
    /// <summary>Per-image description (caption + long-form description).</summary>
    Image,
    /// <summary>Per-table semantic description for _meaning.txt sidecars.</summary>
    Table,
    /// <summary>Per-code-block explanation injected as a comment above the source.</summary>
    Code,
}
