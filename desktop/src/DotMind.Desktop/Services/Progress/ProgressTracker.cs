// Translates a stream of ProgressReports into:
//   - overall fraction (0..1) for the progress bar
//   - smoothed ETA in seconds
//
// ETA uses the baseline weights from the plan, then recalibrates from
// observed wall-clock time as soon as we have a sample. EMA smoothing
// keeps the displayed ETA from twitching once per report.

using System.Diagnostics;

namespace DotMind.Desktop.Services.Progress;

public sealed class ProgressTracker
{
    private const double EmaAlpha = 0.3;

    private readonly ProgressPlan _plan;
    private readonly Stopwatch _stopwatch = new();
    private double? _smoothedEtaSec;

    public ProgressTracker(ProgressPlan plan)
    {
        _plan = plan;
        _stopwatch.Start();
    }

    public ProgressPlan Plan => _plan;

    /// <summary>Fraction in [0,1] of the overall operation completed.</summary>
    public double OverallFraction(ProgressReport r)
    {
        var clampedStep = Math.Clamp(r.StepIndex, 0, _plan.Steps.Count - 1);
        var clampedFrac = Math.Clamp(r.StepFraction, 0.0, 1.0);
        double done = 0;
        for (var i = 0; i < clampedStep; i++) done += _plan.Steps[i].WeightSeconds;
        done += _plan.Steps[clampedStep].WeightSeconds * clampedFrac;
        var total = _plan.TotalWeight;
        return total <= 0 ? 0 : Math.Clamp(done / total, 0, 1);
    }

    /// <summary>Estimated seconds remaining, smoothed.</summary>
    public double EtaSeconds(ProgressReport r)
    {
        var frac = OverallFraction(r);
        var totalWeight = _plan.TotalWeight;
        if (totalWeight <= 0) return 0;

        var weightDone = frac * totalWeight;
        var weightLeft = Math.Max(0, totalWeight - weightDone);

        // Recalibrate from observed time once we have a sample.
        var elapsed = _stopwatch.Elapsed.TotalSeconds;
        double observedRatio = 1.0;
        if (weightDone > 0.5)  // ignore the very first ticks
            observedRatio = Math.Max(0.1, elapsed / weightDone);

        var raw = weightLeft * observedRatio;
        _smoothedEtaSec = _smoothedEtaSec is null
            ? raw
            : EmaAlpha * raw + (1 - EmaAlpha) * _smoothedEtaSec.Value;
        return Math.Max(0, _smoothedEtaSec.Value);
    }

    /// <summary>Format an ETA as "0:34", "1:02", "12:05".</summary>
    public static string FormatEta(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) seconds = 0;
        var s = (int)Math.Round(seconds);
        var m = s / 60;
        var rem = s % 60;
        return $"{m}:{rem:D2}";
    }
}
