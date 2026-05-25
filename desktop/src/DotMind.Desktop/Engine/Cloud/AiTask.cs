// The three tasks the app routes to AI. Each one can be pointed at a
// different provider in Settings → AI → "Vazifa marshrutlash".

namespace DotMind.Desktop.Engine.Cloud;

public enum AiTask
{
    /// <summary>PDF / image → structured LayoutDocument (vision-heavy).</summary>
    Layout,
    /// <summary>Document proofreading — spelling, grammar, math, scientific terms.</summary>
    Proofread,
    /// <summary>Per-image description (caption + long-form description).</summary>
    Image,
}
