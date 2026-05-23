// Unit tests for ProgressTracker — the small piece of math that turns a
// stream of ProgressReports into an overall fraction + smoothed ETA.

using DotMind.Desktop.Services.Progress;
using Xunit;

namespace DotMind.Tests.Services.Progress;

public sealed class ProgressTrackerTests
{
    private static ProgressPlan ThreeStepPlan() => new(
        "test.title",
        new[]
        {
            new ProgressStep("test.step.1", 10),
            new ProgressStep("test.step.2", 20),
            new ProgressStep("test.step.3", 10),
        });

    [Fact]
    public void OverallFraction_Starts_At_Zero()
    {
        var t = new ProgressTracker(ThreeStepPlan());
        Assert.Equal(0, t.OverallFraction(new ProgressReport(0, 0)));
    }

    [Fact]
    public void OverallFraction_Mid_Step_Weights_By_Plan()
    {
        var t = new ProgressTracker(ThreeStepPlan());
        // Step 1 has weight 20; halfway through it = 10 of 40 done = 25%.
        // Plus all of step 0 (10/40) = 35%.
        var frac = t.OverallFraction(new ProgressReport(1, 0.5));
        Assert.Equal(0.5, frac, 3); // (10 + 10) / 40
    }

    [Fact]
    public void OverallFraction_Clamps_To_Unit_Interval()
    {
        var t = new ProgressTracker(ThreeStepPlan());
        Assert.Equal(1.0, t.OverallFraction(new ProgressReport(2, 5.0)), 3);
        Assert.Equal(0.0, t.OverallFraction(new ProgressReport(0, -1.0)), 3);
    }

    [Fact]
    public void OverallFraction_Clamps_StepIndex_Above_Range()
    {
        var t = new ProgressTracker(ThreeStepPlan());
        // StepIndex past the end should clamp to the last step, not throw.
        var frac = t.OverallFraction(new ProgressReport(99, 1.0));
        Assert.Equal(1.0, frac, 3);
    }

    [Fact]
    public void EtaSeconds_Decreases_As_Work_Completes()
    {
        var t = new ProgressTracker(ThreeStepPlan());
        var eta0 = t.EtaSeconds(new ProgressReport(0, 0));
        var eta1 = t.EtaSeconds(new ProgressReport(1, 0.5));
        var eta2 = t.EtaSeconds(new ProgressReport(2, 0.5));
        Assert.True(eta0 >= eta1, $"ETA should not grow as work progresses ({eta0} → {eta1})");
        Assert.True(eta1 >= eta2, $"ETA should not grow as work progresses ({eta1} → {eta2})");
    }

    [Fact]
    public void FormatEta_Pads_Seconds()
    {
        Assert.Equal("0:00", ProgressTracker.FormatEta(0));
        Assert.Equal("0:05", ProgressTracker.FormatEta(5));
        Assert.Equal("0:34", ProgressTracker.FormatEta(34));
        Assert.Equal("1:02", ProgressTracker.FormatEta(62));
        Assert.Equal("12:05", ProgressTracker.FormatEta(725));
    }

    [Fact]
    public void FormatEta_Handles_Bad_Input()
    {
        Assert.Equal("0:00", ProgressTracker.FormatEta(double.NaN));
        Assert.Equal("0:00", ProgressTracker.FormatEta(double.PositiveInfinity));
        Assert.Equal("0:00", ProgressTracker.FormatEta(-5));
    }
}
