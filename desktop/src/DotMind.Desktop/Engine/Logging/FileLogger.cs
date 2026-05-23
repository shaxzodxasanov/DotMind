// Append-only structured log under %LOCALAPPDATA%/DotMind/logs/.
//
// One file per day so log rotation is implicit (Windows cleans up old
// %LOCALAPPDATA% periodically). Each line is "ISO-timestamp [level]
// category: message". Designed to survive concurrent calls from background
// tasks; uses a per-process lock around the file stream rather than a
// per-call FileShare.ReadWrite because that turned out to interleave bytes
// from concurrent writes on Windows.

using System.Text;

namespace DotMind.Desktop.Engine.Logging;

public enum LogLevel { Debug, Info, Warn, Error }

public sealed class FileLogger
{
    private readonly object _lock = new();
    private readonly string _dir;

    public FileLogger(string dataDir)
    {
        _dir = Path.Combine(dataDir, "logs");
        Directory.CreateDirectory(_dir);
    }

    public string CurrentPath =>
        Path.Combine(_dir, $"dotmind-{DateTime.UtcNow:yyyy-MM-dd}.log");

    public void Info(string category, string message) => Write(LogLevel.Info, category, message);
    public void Warn(string category, string message) => Write(LogLevel.Warn, category, message);
    public void Error(string category, string message) => Write(LogLevel.Error, category, message);
    public void Debug(string category, string message) => Write(LogLevel.Debug, category, message);

    public void Write(LogLevel level, string category, string message)
    {
        var line = $"{DateTime.UtcNow:O} [{level}] {category}: {message}\n";
        lock (_lock)
        {
            try
            {
                File.AppendAllText(CurrentPath, line, new UTF8Encoding(false));
            }
            catch
            {
                // Logging failure must never crash the app.
            }
        }
    }
}
