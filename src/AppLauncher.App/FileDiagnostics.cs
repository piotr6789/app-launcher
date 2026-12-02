using System.Globalization;
using AppLauncher.Presentation;

namespace AppLauncher.App;

/// <summary>
/// One log file per day in <c>%LOCALAPPDATA%\AppLauncher\logs</c>. Lines carry what the launcher did
/// (steps, results, errors) and never the content of any app's configuration. Old files are deleted.
/// </summary>
public sealed class FileDiagnostics : IDiagnostics
{
    private readonly string _folder;
    private readonly TimeProvider _time;
    private readonly object _gate = new();

    public FileDiagnostics(string folder, TimeProvider? time = null, int keepDays = 14)
    {
        _folder = folder;
        _time = time ?? TimeProvider.System;
        Directory.CreateDirectory(folder);
        Prune(keepDays);
    }

    public string Folder => _folder;

    public void LogInfo(string message) => Write("INF", message);

    public void LogError(string message) => Write("ERR", message);

    private void Write(string level, string message)
    {
        var now = _time.GetLocalNow();
        var line = string.Create(CultureInfo.InvariantCulture, $"{now:HH:mm:ss.fff} [{level}] {message.ReplaceLineEndings(" | ")}");
        var path = Path.Combine(_folder, string.Create(CultureInfo.InvariantCulture, $"launcher-{now:yyyyMMdd}.log"));
        lock (_gate)
        {
            try
            {
                File.AppendAllText(path, line + Environment.NewLine);
            }
            catch (IOException)
            {
                // diagnostics must never break the launcher
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private void Prune(int keepDays)
    {
        var limit = _time.GetLocalNow().AddDays(-keepDays).DateTime;
        foreach (var file in Directory.EnumerateFiles(_folder, "launcher-*.log"))
        {
            try
            {
                if (File.GetLastWriteTime(file) < limit)
                {
                    File.Delete(file);
                }
            }
            catch (IOException)
            {
            }
        }
    }
}
