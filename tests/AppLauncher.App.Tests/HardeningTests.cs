using AppLauncher.App;
using Microsoft.Extensions.Time.Testing;

namespace AppLauncher.App.Tests;

public sealed class HardeningTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "applauncher-logs-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void Diagnostics_WritesTimestampedLines_IntoADailyFile_AndKeepsEachMessageOnOneLine()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 2, 10, 30, 5, TimeSpan.Zero));
        var log = new FileDiagnostics(_dir, time);

        log.LogInfo("hello");
        log.LogError("boom\nsecond line");

        var file = Assert.Single(Directory.GetFiles(_dir, "launcher-*.log"));
        Assert.StartsWith("launcher-2026", Path.GetFileName(file), StringComparison.Ordinal);
        var lines = File.ReadAllLines(file);
        Assert.Equal(2, lines.Length);
        Assert.Contains("[INF] hello", lines[0], StringComparison.Ordinal);
        Assert.Contains("[ERR] boom | second line", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Diagnostics_DeletesLogsOlderThanTheRetention_AndKeepsRecentOnes()
    {
        Directory.CreateDirectory(_dir);
        var old = Path.Combine(_dir, "launcher-20260101.log");
        var recent = Path.Combine(_dir, "launcher-20261201.log");
        var other = Path.Combine(_dir, "notes.txt");
        File.WriteAllText(old, "x");
        File.WriteAllText(recent, "x");
        File.WriteAllText(other, "x");
        var now = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        File.SetLastWriteTime(old, now.AddDays(-30).LocalDateTime);
        File.SetLastWriteTime(recent, now.AddDays(-1).LocalDateTime);
        File.SetLastWriteTime(other, now.AddDays(-90).LocalDateTime);

        _ = new FileDiagnostics(_dir, new FakeTimeProvider(now), keepDays: 14);

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(recent));
        Assert.True(File.Exists(other)); // only launcher logs are ever deleted
    }

    [Fact]
    public void Diagnostics_NeverThrows_WhenTheFileIsLocked()
    {
        var log = new FileDiagnostics(_dir);
        log.LogInfo("first");
        var file = Assert.Single(Directory.GetFiles(_dir));
        using var locked = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);

        log.LogInfo("while locked"); // must not throw
    }

    [Fact]
    public async Task SecondInstance_IsRefused_AndAsksTheFirstOneToShowItsWindow()
    {
        var name = "AppLauncher.Test." + Guid.NewGuid().ToString("N");
        using var first = new SingleInstance(name);
        using var second = new SingleInstance(name);
        using var cts = new CancellationTokenSource();
        var shown = new TaskCompletionSource();
        first.Listen(() => shown.TrySetResult(), cts.Token);

        Assert.True(first.IsFirst);
        Assert.False(second.IsFirst);
        second.SignalExisting();

        await shown.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await cts.CancelAsync();
    }
}
