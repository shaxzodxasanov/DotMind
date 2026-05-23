// Wrap a single opaque long-running Task so the progress bar visibly
// advances while it runs. Used around Claude vision / proofread calls,
// which are one big HTTP request with no intermediate signal.
//
// Behavior:
//   - During the call, a background timer ticks every 2 seconds and emits a
//     synthetic ProgressReport whose StepFraction creeps from 0 → 0.9 over
//     `baselineSeconds`. Past the baseline the fraction plateaus at 0.9
//     (honest "still waiting" signal — we don't pretend the call is done).
//   - The caller is expected to emit a final report with StepFraction = 1.0
//     after the wrapped task resolves.
//   - If `progress` is null, the wrapper is a no-op pass-through.

namespace DotMind.Desktop.Services.Progress;

internal static class CreepingProgress
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(2);
    private const double Ceiling = 0.9;

    public static async Task<T> RunAsync<T>(
        Func<CancellationToken, Task<T>> work,
        IProgress<ProgressReport>? progress,
        int stepIndex,
        double baselineSeconds,
        CancellationToken outerCt)
    {
        if (progress is null || baselineSeconds <= 0)
            return await work(outerCt);

        using var creeperCts = CancellationTokenSource.CreateLinkedTokenSource(outerCt);
        var startedAt = DateTime.UtcNow;

        var creeper = Task.Run(async () =>
        {
            try
            {
                while (!creeperCts.IsCancellationRequested)
                {
                    await Task.Delay(TickInterval, creeperCts.Token);
                    var elapsed = (DateTime.UtcNow - startedAt).TotalSeconds;
                    var frac = Math.Min(Ceiling, elapsed / baselineSeconds);
                    progress.Report(new ProgressReport(stepIndex, frac));
                }
            }
            catch (OperationCanceledException) { /* expected on completion */ }
        }, creeperCts.Token);

        try
        {
            return await work(outerCt);
        }
        finally
        {
            creeperCts.Cancel();
            try { await creeper; } catch { /* ignore */ }
        }
    }
}
