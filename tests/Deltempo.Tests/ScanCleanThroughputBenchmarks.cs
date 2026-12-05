using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Core.Cleaning;
using WinTempCleaner.Models;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Measures the two hot paths a user feels as "scan is slow" and "clean is slow" on a
/// many-small-files corpus. Excluded from the published gate (Category=Benchmark);
/// assertions check correctness only so CI inclusion cannot make them flaky.
/// </summary>
public class ScanCleanThroughputBenchmarks
{
    private const int FileCount = 20000;
    private const int DirectoryCount = 40;
    private const int FileSize = 4096;

    private readonly ITestOutputHelper _output;

    public ScanCleanThroughputBenchmarks(ITestOutputHelper output) => _output = output;

    [Fact]
    [Trait("Category", "Benchmark")]
    public async Task ScanAndClean_ManySmallFiles_ReportsThroughput()
    {
        string sandbox = Path.Combine(Path.GetTempPath(), "Deltempo_ScanBench_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sandbox);
        try
        {
            var payload = new byte[FileSize];
            for (int i = 0; i < FileCount; i++)
            {
                string dir = Path.Combine(sandbox, "sub" + (i % DirectoryCount));
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, $"stale_{i}.tmp");
                File.WriteAllBytes(file, payload);
                File.SetLastWriteTimeUtc(file, DateTime.UtcNow - TimeSpan.FromHours(48));
            }

            var sw = Stopwatch.StartNew();
            var plan = CleanupPlanner.CreatePlan(
                "BenchScan", "Bench Scan", new[] { sandbox }, "Test Cache",
                apply24HourShield: false, ct: CancellationToken.None);
            sw.Stop();
            int planned = 0;
            foreach (var a in plan.Actions)
            {
                if (a.Action is not (IntendedCleanupAction.SkipProtected or IntendedCleanupAction.SkipReviewRequired))
                    planned++;
            }
            _output.WriteLine($"SCAN: {FileCount:N0} files in {sw.Elapsed.TotalSeconds:F2}s ({FileCount / Math.Max(sw.Elapsed.TotalSeconds, 0.001):N0} files/s); planned={planned:N0}");

            var target = new TargetFolderInfo
            {
                Id = "BenchClean",
                Name = "Bench Clean",
                Category = "Test Cache",
                FolderPath = sandbox
            };
            var cleaner = new CleanerService();
            sw.Restart();
            var (freed, files, folders, skipped, failed) = await cleaner.CleanFolderAsync(
                target, safeMode24Hours: false,
                logAction: (_, _) => { }, progressReport: _ => { }, ct: CancellationToken.None);
            sw.Stop();
            _output.WriteLine($"CLEAN: {files:N0} files in {sw.Elapsed.TotalSeconds:F2}s ({files / Math.Max(sw.Elapsed.TotalSeconds, 0.001):N0} files/s); freed={freed:N0} failed={failed}");

            Assert.Equal(FileCount, files + skipped);
            Assert.True(freed > 0);
        }
        finally
        {
            try { Directory.Delete(sandbox, true); } catch { }
        }
    }
}
