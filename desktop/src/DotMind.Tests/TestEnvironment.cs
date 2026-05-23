// Shared helper so each LocalEngine test gets an isolated data directory.
//
// Without this, every test that constructs `new LocalEngine()` would
// share %LOCALAPPDATA%/DotMind with the user's real install and overwrite
// their secrets (Claude API key, liblouis path) and state.json. Use
// TestEnvironment.NewEngine() to get a LocalEngine pointed at a unique
// temp directory; pair it with an `using` IDisposable that cleans up.

using DotMind.Desktop.Services;

namespace DotMind.Tests;

internal sealed class IsolatedEngine : IDisposable
{
    public LocalEngine Engine { get; }
    public string DataDir { get; }

    public IsolatedEngine()
    {
        DataDir = Path.Combine(Path.GetTempPath(),
            $"dotmind-test-{Guid.NewGuid():N}");
        Engine = new LocalEngine(DataDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(DataDir, recursive: true); }
        catch { /* best-effort */ }
    }
}
