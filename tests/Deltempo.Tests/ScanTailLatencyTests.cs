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
            var first = await DismComponentStoreAnalyzer.AnalyzeAsync();
            var second = await DismComponentStoreAnalyzer.AnalyzeAsync();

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
    public async Task ComponentStoreCleanup_RunsOnlyOneAnalysisPass()
    {
        DismComponentStoreAnalyzer.InvalidateCache();
        int analysisCalls = 0;
        int cleanupCalls = 0;
        var previous = DismComponentStoreAnalyzer.AnalysisOverride;
        DismComponentStoreAnalyzer.AnalysisOverride = _ =>
        {
            Interlocked.Increment(ref analysisCalls);
            return Task.FromResult<ComponentStoreAnalysis?>(new ComponentStoreAnalysis(
                10L * 1024 * 1024 * 1024, 0, 1024 * 1024 * 1024, 512 * 1024 * 1024,
                5, true, DateTime.UtcNow));
        };

        try
        {
            var (ok, reclaimed, _) = await CleanerService.RunDismComponentCleanupCoreAsync(
                null, CancellationToken.None, resetBase: true,
                analyzer: null,
                runner: (_, _, _, _) =>
                {
                    Interlocked.Increment(ref cleanupCalls);
                    return Task.FromResult(new ProcessExecutionResult(0, string.Empty, string.Empty));
                },
                isAdmin: () => true);

            Assert.True(ok);
            Assert.True(reclaimed > 0, "The cleanup must report an estimate when no second analysis is run.");
            Assert.Equal(1, cleanupCalls);
            Assert.Equal(1, analysisCalls);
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
