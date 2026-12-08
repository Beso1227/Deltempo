using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class FolderLiveWatcherTests : IDisposable
{
    private readonly string _sandboxDir;

    public FolderLiveWatcherTests()
    {
        _sandboxDir = Path.Combine(Path.GetTempPath(), "Deltempo_LiveWatch_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sandboxDir);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try
        {
            if (Directory.Exists(_sandboxDir))
            {
                Directory.Delete(_sandboxDir, recursive: true);
            }
        }
        catch
        {
            // Best-effort sandbox cleanup.
        }
    }

    private static bool WaitUntil(Func<bool> condition, int timeoutMs = 8000)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (condition())
            {
                return true;
            }

            Thread.Sleep(100);
        }

        return condition();
    }

    [Fact]
    public void Watcher_ReportsNewAndGrowingFiles()
    {
        using var watcher = new FolderLiveWatcher(_sandboxDir);
        watcher.Start();

        string file = Path.Combine(_sandboxDir, "growing.bin");
        File.WriteAllBytes(file, new byte[2000]);
        using (var stream = new FileStream(file, FileMode.Append, FileAccess.Write))
        {
            stream.Write(new byte[3000]);
        }

        Assert.True(
            WaitUntil(() => watcher.GetTopWriters(TimeSpan.FromMinutes(1)).Any(w => w.FullPath == file)),
            "The watcher never reported the written file.");
    }

    [Fact]
    public void Watcher_TracksFilesInSubdirectories()
    {
        using var watcher = new FolderLiveWatcher(_sandboxDir);
        watcher.Start();

        string sub = Path.Combine(_sandboxDir, "sub");
        Directory.CreateDirectory(sub);
        string file = Path.Combine(sub, "nested.bin");
        File.WriteAllBytes(file, new byte[512]);

        Assert.True(
            WaitUntil(() => watcher.GetTopWriters(TimeSpan.FromMinutes(1))
                .Any(w => w.RelativePath.Contains("nested.bin", StringComparison.OrdinalIgnoreCase))),
            "The watcher never reported the nested file.");
    }

    [Fact]
    public void Watcher_IdleFolderReportsNothing()
    {
        using var watcher = new FolderLiveWatcher(_sandboxDir);
        watcher.Start();

        Assert.False(watcher.HasActivitySince(DateTime.UtcNow.AddMinutes(-1)));
        Assert.Empty(watcher.GetTopWriters(TimeSpan.FromMinutes(1)));
        Assert.Null(watcher.LastActivityUtc);
    }

    [Fact]
    public void Watcher_DisposeIsIdempotent()
    {
        var watcher = new FolderLiveWatcher(_sandboxDir);
        watcher.Start();
        watcher.Dispose();
        watcher.Dispose();
    }
}
