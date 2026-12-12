using System.IO;
using WinTempCleaner.Core.Diagnostics;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Pins diagnostics growth bounds:
///  - the rolling trace log rolls mid-session, not only at startup;
///  - incident field caps actually enforce the 512 KB bundle budget;
///  - ReadRecentLogTail reads only the tail window of a huge log.
/// </summary>
public class DiagnosticGrowthTests : IDisposable
{
    private readonly string _dir;

    public DiagnosticGrowthTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "deltempo-diag-growth-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    [Fact]
    public void RollingTraceListener_RollsMidSessionPastCap()
    {
        string logPath = Path.Combine(_dir, "deltempo.log");
        using var listener = RollingFileTraceListener.TryCreate(logPath);
        Assert.NotNull(listener);

        // >2 MiB of trace in one session. Previously the roll check ran only in
        // TryCreate, so the file grew until the next process launch.
        string chunk = new('x', 8192);
        for (int i = 0; i < 300; i++)
        {
            listener!.WriteLine(chunk);
        }

        listener.Flush();

        Assert.True(File.Exists(Path.ChangeExtension(logPath, ".1.log")),
            "The trace log must roll mid-session once the 2 MiB cap is crossed.");
        Assert.True(new FileInfo(logPath).Length < 2 * 1024 * 1024 + 64 * 1024,
            "The live log must stay near the cap after rolling.");
    }

    [Fact]
    public void Capture_CapsOversizedFieldsToBundleBudget()
    {
        var chain = new InvalidOperationException(new string('y', 50_000), new InvalidOperationException(new string('z', 50_000)));
        var ex = new InvalidOperationException(new string('m', 100_000), chain);
        var tailLines = Enumerable.Range(0, 100).Select(_ => new string('l', 10_000)).ToList();
        string incidentsDir = Path.Combine(_dir, "incidents");

        var incident = DiagnosticIncidentService.Capture(
            ex, "growth-test", DiagnosticSeverity.Recoverable,
            incidentsDirectory: incidentsDir, recentLogLines: tailLines);

        Assert.True(incident.Message.Length <= 8192 + 32, $"Message not capped: {incident.Message.Length}");
        Assert.True(incident.ExceptionChain.All(s => s.Length <= 4096 + 32));
        long tailChars = incident.RecentLogTail.Sum(s => (long)s.Length + 1);
        Assert.True(tailChars <= 256 * 1024 + 4096, $"Log tail budget exceeded: {tailChars}");

        string bundleDir = Path.Combine(incidentsDir, incident.IncidentId);
        long bundleBytes = Directory.EnumerateFiles(bundleDir).Sum(f => new FileInfo(f).Length);
        Assert.True(bundleBytes <= 512 * 1024, $"Bundle exceeds the 512 KB cap: {bundleBytes}");
    }

    [Fact]
    public void ReadRecentLogTail_HugeLog_ReturnsTailWindowOnly()
    {
        string logPath = Path.Combine(_dir, "huge.log");
        using (var writer = new StreamWriter(logPath))
        {
            // >4 MiB of filler, then the lines that matter.
            string filler = new('a', 1000);
            for (int i = 0; i < 5000; i++)
            {
                writer.WriteLine(filler);
            }

            writer.WriteLine("TAIL-MARKER-line");
        }

        var tail = DiagnosticIncidentService.ReadRecentLogTail(logPath, maxLines: 5);

        Assert.Contains("TAIL-MARKER-line", tail);
        Assert.All(tail, l => Assert.True(l.Length <= 8192));
    }
}
