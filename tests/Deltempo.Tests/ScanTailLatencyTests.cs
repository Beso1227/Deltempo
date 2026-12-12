using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Core.Abstractions;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Guards the long tail of "Scan all": a scan must not spend minutes inside an
/// external system analyser for a scope the user never opted into. That work is what
/// held the WPF progress bar at 26/27 (96%) while the other 26 scopes were finished.
/// </summary>
public class ScanTailLatencyTests
{
    [Fact]
    public async Task ScanAll_UnselectedComponentStoreScope_DoesNotRunDism()
    {
        int calls = 0;
        var previous = CleanerService.ComponentStoreAnalysisOverride;
        CleanerService.ComponentStoreAnalysisOverride = _ =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult<ComponentStoreAnalysis?>(null);
        };

        try
        {
            var target = CleanerService.GetDefaultTargets()
                .Single(t => t.Id == "WinUpdateCleanup");
            // Isolate the analyser gate from the test host's elevation state.
            target.RequiresAdmin = false;
            target.IsSelected = false;

            var service = new CleanerService();
            await service.ScanFolderAsync(target, (_, _) => { }, CancellationToken.None);

            Assert.Equal(0, calls);
            Assert.Contains("select", target.StatusMessage, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            CleanerService.ComponentStoreAnalysisOverride = previous;
        }
    }

    [Fact]
    public async Task ComponentStoreAnalysis_OneServicingPassForScanAndClean()
    {
        DismComponentStoreAnalyzer.InvalidateCache();
        int calls = 0;
        var previous = DismComponentStoreAnalyzer.AnalysisOverride;
        DismComponentStoreAnalyzer.AnalysisOverride = _ =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult<ComponentStoreAnalysis?>(new ComponentStoreAnalysis(
                10L * 1024 * 1024 * 1024, 0, 1024 * 1024 * 1024, 512 * 1024 * 1024,
                5, true, DateTime.UtcNow));
        };

        try
        {
            var first = await DismComponentStoreAnalyzer.AnalyzeAsync(ct: TestContext.Current.CancellationToken);
            var second = await DismComponentStoreAnalyzer.AnalyzeAsync(ct: TestContext.Current.CancellationToken);

            Assert.Same(first, second);
            Assert.Equal(1, calls);
        }
        finally
        {
            DismComponentStoreAnalyzer.AnalysisOverride = previous;
            DismComponentStoreAnalyzer.InvalidateCache();
        }
    }

    [Fact]
    public async Task ComponentStoreCleanup_ReportsMeasuredDelta_NotPreCleanEstimate()
    {
        // The cleanup used to report DISM's pre-clean reclaimable estimate as freed
        // bytes. That estimate is logical payload size (superseded payloads are
        // largely hardlinked to installed components), so a run reported "2.4 GB
        // reclaimed" while the post-clean analysis still showed the same 2.4 GB
        // reclaimable and the volume's free space never moved. The reported figure
        // is now the measured before/after delta, and zero whenever that delta
        // cannot be measured (reboot pending, or either analysis unavailable).
        const long mb = 1024L * 1024;
        var previous = DismComponentStoreAnalyzer.AnalysisOverride;

        async Task<(bool Ok, long Reclaimed, string Message, int Analyses, int Cleanups)> RunScenario(
            long?[] estimates, int exitCode)
        {
            DismComponentStoreAnalyzer.InvalidateCache();
            var queue = new Queue<long?>(estimates);
            int analysisCalls = 0;
            int cleanupCalls = 0;
            DismComponentStoreAnalyzer.AnalysisOverride = _ =>
            {
                Interlocked.Increment(ref analysisCalls);
                long? estimate = queue.Count > 0 ? queue.Dequeue() : null;
                return Task.FromResult<ComponentStoreAnalysis?>(estimate is null
                    ? null
                    : new ComponentStoreAnalysis(0, 0, estimate.Value, 0, 1, true, DateTime.UtcNow));
            };

            var (ok, reclaimed, message) = await CleanerService.RunDismComponentCleanupCoreAsync(
                null, CancellationToken.None, resetBase: true,
                analyzer: null,
                runner: (_, _, _, _) =>
                {
                    Interlocked.Increment(ref cleanupCalls);
                    return Task.FromResult(new ProcessExecutionResult(exitCode, string.Empty, string.Empty));
                },
                isAdmin: () => true);

            return (ok, reclaimed, message, analysisCalls, cleanupCalls);
        }

        try
        {
            // Measured delta: 1536 MB reclaimable before, 512 MB after -> 1024 MB truly reclaimed.
            var measured = await RunScenario(new long?[] { 1536 * mb, 512 * mb }, exitCode: 0);
            Assert.True(measured.Ok);
            Assert.Equal(1024 * mb, measured.Reclaimed);
            Assert.Equal(1, measured.Cleanups);
            Assert.Equal(2, measured.Analyses);

            // Reboot pending (3010): nothing is measurable yet, so nothing is claimed.
            var reboot = await RunScenario(new long?[] { 1536 * mb }, exitCode: 3010);
            Assert.True(reboot.Ok);
            Assert.Equal(0, reboot.Reclaimed);
            Assert.Contains("Reboot", reboot.Message);
            Assert.Equal(1, reboot.Analyses);

            // Post-clean analysis unavailable: cleaned, but the size is not invented.
            var unmeasured = await RunScenario(new long?[] { 1536 * mb, null }, exitCode: 0);
            Assert.True(unmeasured.Ok);
            Assert.Equal(0, unmeasured.Reclaimed);
            Assert.Equal(1, unmeasured.Cleanups);
            Assert.Equal(2, unmeasured.Analyses);
        }
        finally
        {
            DismComponentStoreAnalyzer.AnalysisOverride = previous;
            DismComponentStoreAnalyzer.InvalidateCache();
        }
    }

    [Fact]
    public async Task ScanAll_SelectedComponentStoreScope_StillRunsAnalysis()
    {
        int calls = 0;
        var previous = CleanerService.ComponentStoreAnalysisOverride;
        CleanerService.ComponentStoreAnalysisOverride = _ =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult<ComponentStoreAnalysis?>(null);
        };

        try
        {
            var target = CleanerService.GetDefaultTargets()
                .Single(t => t.Id == "WinUpdateCleanup");
            target.RequiresAdmin = false;
            target.IsSelected = true;

            var service = new CleanerService();
            await service.ScanFolderAsync(target, (_, _) => { }, CancellationToken.None);

            Assert.Equal(1, calls);
        }
        finally
        {
            CleanerService.ComponentStoreAnalysisOverride = previous;
        }
    }
}
