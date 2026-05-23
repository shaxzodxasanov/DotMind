// Universal progress contract for long-running engine operations.
//
// Every operation that may take noticeable time (Upload, Extract, Convert,
// Package, etc.) declares its sequence of steps up-front as a ProgressPlan
// and emits ProgressReport values as it advances. The UI builds a step list
// from the plan and updates a progress bar + ETA from the reports.

namespace DotMind.Desktop.Services.Progress;

/// <summary>One step in a long-running operation.</summary>
/// <param name="LabelKey">i18n key for the step label.</param>
/// <param name="WeightSeconds">Baseline duration in seconds — used to size
/// the step's slice of the overall progress bar and to seed the ETA.</param>
public sealed record ProgressStep(string LabelKey, double WeightSeconds);

/// <summary>A full plan describing one operation.</summary>
public sealed record ProgressPlan(
    string TitleKey,
    IReadOnlyList<ProgressStep> Steps)
{
    public double TotalWeight => Steps.Sum(s => s.WeightSeconds);
}

/// <summary>A point-in-time report from a running operation.</summary>
public sealed record ProgressReport(
    int StepIndex,
    double StepFraction,
    int? ItemIndex = null,
    int? ItemCount = null,
    string? DetailKey = null,
    string? DetailArg = null);
