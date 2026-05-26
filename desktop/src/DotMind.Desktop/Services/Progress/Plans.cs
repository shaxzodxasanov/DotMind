// Factory for the predefined ProgressPlans we ship.
//
// The same operation (e.g. "Brayl kitob to'plami") branches internally based
// on the input MIME-type: a DOCX skips the Claude vision call and reads
// locally in ~2s, while a PDF needs a ~25s vision pass. The factory picks
// the right step labels and baseline weights so the UI shows an honest plan.

namespace DotMind.Desktop.Services.Progress;

public enum ProgressAction
{
    Upload,
    Extract,
    Convert,
    Package,
    QuickTables,
    QuickImages,
    QuickCodes,
    /// <summary>DOCX → brayl unicode (offline; AI'siz).</summary>
    BrailleUnicodeDocx,
}

public static class Plans
{
    private const string DocxMime =
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    private static bool IsDocx(string? mimeType) =>
        string.Equals(mimeType, DocxMime, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Build a plan for the given action + input. Image count refines the
    /// Package plan's per-item loop weight; pass 0 if unknown.
    /// </summary>
    public static ProgressPlan For(ProgressAction action, string? mimeType = null, int imageCount = 0)
        => action switch
        {
            ProgressAction.Upload      => Upload(),
            ProgressAction.Extract     => Extract(IsDocx(mimeType)),
            ProgressAction.Convert     => Convert(IsDocx(mimeType)),
            ProgressAction.Package     => Package(IsDocx(mimeType), imageCount),
            ProgressAction.QuickTables => Quick("progress.title.quickTables", "progress.step.quick.write.tables", IsDocx(mimeType)),
            ProgressAction.QuickImages => Quick("progress.title.quickImages", "progress.step.quick.write.images", IsDocx(mimeType)),
            ProgressAction.QuickCodes  => Quick("progress.title.quickCodes",  "progress.step.quick.write.codes",  IsDocx(mimeType)),
            ProgressAction.BrailleUnicodeDocx => BrailleUnicode(),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };

    private static ProgressPlan Upload() => new(
        "progress.title.upload",
        new[]
        {
            new ProgressStep("progress.step.upload.1", 2.0),
        });

    private static ProgressPlan Extract(bool docx) => docx
        ? new ProgressPlan("progress.title.extract", new[]
        {
            new ProgressStep("progress.step.extract.1.docx", 2.0),
        })
        : new ProgressPlan("progress.title.extract", new[]
        {
            new ProgressStep("progress.step.extract.1.pdf", 1.0),
            new ProgressStep("progress.step.extract.2", 5.0),
        });

    private static ProgressPlan Convert(bool docx) => docx
        ? new ProgressPlan("progress.title.convert", new[]
        {
            new ProgressStep("progress.step.convert.1.docx", 2.0),
            new ProgressStep("progress.step.convert.2",      3.0),
        })
        : new ProgressPlan("progress.title.convert", new[]
        {
            // Claude vision on a multi-page PDF takes 2-15+ minutes in practice;
            // 180s is a closer baseline than the earlier 25s. ProgressTracker
            // re-calibrates from observed elapsed time anyway.
            new ProgressStep("progress.step.convert.1.pdf", 180.0),
            new ProgressStep("progress.step.convert.2",      3.0),
        });

    private static ProgressPlan BrailleUnicode() => new(
        "progress.title.brailleUnicodeDocx",
        new[]
        {
            new ProgressStep("progress.step.brailleUnicodeDocx.1", 1.5),  // DOCX o'qish
            new ProgressStep("progress.step.brailleUnicodeDocx.2", 4.0),  // brayl tarjima
            new ProgressStep("progress.step.brailleUnicodeDocx.3", 1.5),  // DOCX yozish
        });

    private static ProgressPlan Quick(string titleKey, string writeStepKey, bool docx) =>
        new(titleKey, new[]
        {
            docx
                ? new ProgressStep("progress.step.quick.layout.docx", 2.0)
                : new ProgressStep("progress.step.quick.layout.pdf", 180.0),
            new ProgressStep(writeStepKey, 5.0),
        });

    private static ProgressPlan Package(bool docx, int imageCount)
    {
        // Per-image Claude vision call is ~10-15s typical, sometimes more.
        // Cap the loop at 50 images so a misread "thousand images" page
        // doesn't push the ETA to hours.
        var perImageSeconds = 12.0;
        var imageWeight = Math.Max(2.0, Math.Min(imageCount, 50) * perImageSeconds);

        var steps = new List<ProgressStep>
        {
            docx
                ? new ProgressStep("progress.step.package.1.docx", 2.0)
                : new ProgressStep("progress.step.package.1.pdf", 180.0),
            new ProgressStep("progress.step.package.2", 90.0),  // proofread (Claude)
            new ProgressStep("progress.step.package.3", 3.0),
            new ProgressStep("progress.step.package.4", 4.0),
            new ProgressStep("progress.step.package.5", 4.0),
            new ProgressStep("progress.step.package.6", imageWeight),
        };
        return new ProgressPlan("progress.title.package", steps);
    }
}
