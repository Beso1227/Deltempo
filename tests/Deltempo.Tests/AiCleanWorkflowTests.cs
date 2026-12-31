using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Core.AiClean;
using WinTempCleaner.Core.Cleaning;
using WinTempCleaner.Core.Safety;
using WinTempCleaner.Models;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Behavioural tests for the AI Clean modal workflow: cancellation during narration,
/// close/reopen serialization, confirmation gating, clean cancellation, and shutdown
/// waiting. No WPF and no network are involved.
/// </summary>
public class AiCleanWorkflowTests
{
    private static AiCleanScanResult CreateScan(string root = @"C:\", string scopeId = "ScopeA")
    {
        var drive = new AiCleanDriveInfo(
            root,
            "Drive C",
            "System",
            "NTFS",
            DriveType.Fixed,
            IsReady: true,
            TotalBytes: 1000,
            FreeBytes: 500,
            UsedBytes: 500,
            IsSystemDrive: true,
            UnavailableReason: null);
        var target = new TargetFolderInfo
        {
            Id = scopeId,
            Name = "Scope A",
            Category = "Temp",
            FolderPath = root,
            IsSafeModeEligible = true,
            HasAccess = true
        };
        var plan = new CleanupPlan
        {
            ScopeId = scopeId,
            ScopeName = "Scope A",
            Actions = new List<PlannedFileAction>
            {
                new()
                {
                    FilePath = Path.Combine(root, "cache.tmp"),
                    FileName = "cache.tmp",
                    SizeBytes = 128,
                    Action = IntendedCleanupAction.DeletePermanently,
                    SafetyTier = SafetyRiskTier.Safe
                }
            }
        };
        return new AiCleanScanResult
        {
            VolumeRoot = root,
            Drive = drive,
            SafetyShieldEnabled = true,
            SendToRecycleBin = false,
            Scopes = new[] { new AiCleanScanScope { Target = target, Plan = plan } }
        };
    }

    private static AiCleanNarration CreateLocalNarration() => new()
    {
        Headline = "Local headline",
        Narration = "Local narration",
        Provenance = AiCleanProvenance.Local,
        FallbackReason = AiCleanFallbackReason.Cancelled
    };

    private static AiCleanConfirmedPlan CreateConfirmedPlan(AiCleanScanResult scan) =>
        new(
            volumeRoot: scan.VolumeRoot,
            drive: scan.Drive,
            confirmedUtc: DateTime.UtcNow,
            scopes: scan.Scopes,
            allowedRoots: new[] { scan.VolumeRoot },
            fingerprint: "test-fingerprint",
            safetyShieldEnabled: scan.SafetyShieldEnabled,
            sendToRecycleBin: scan.SendToRecycleBin,
            narration: scan.Narration,
            scannedDiscoveredBytes: scan.DiscoveredBytes,
            scannedDiscoveredCount: scan.DiscoveredCount,
            scannedEligibleBytes: scan.EligibleBytes,
            scannedEligibleCount: scan.EligibleCount,
            scannedProtectedBytes: scan.ProtectedBytes,
            scannedReviewRequiredBytes: scan.ReviewRequiredBytes,
            scannedUnknownBytes: scan.UnknownBytes);

    [Fact]
    public async Task ScanAsync_CancelDuringNarration_ReturnsToDriveStageAndClearsScan()
    {
        var narrationStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseNarration = new TaskCompletionSource<AiCleanNarration>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakeAiCleanService
        {
            NarrationHandler = async (_, ct) =>
            {
                narrationStarted.TrySetResult();
                // Production RequestNarrationAsync swallows cancellation and returns local
                // fallback; mirror that so the workflow's own cancellation check is exercised.
                using CancellationTokenRegistration registration =
                    ct.Register(() => releaseNarration.TrySetResult(CreateLocalNarration()));
                return await releaseNarration.Task;
            }
        };
        var workflow = new AiCleanWorkflow(fake);
        workflow.Open();
        workflow.Navigate(AiCleanStage.Drive);

        Task<AiCleanScanOutcome> task = workflow.ScanAsync(@"C:\", ct: TestContext.Current.CancellationToken);
        await narrationStarted.Task;
        Assert.Equal(AiCleanStage.Agent, workflow.Stage);
        Assert.True(workflow.IsBusy);

        workflow.Cancel();
        AiCleanScanOutcome outcome = await task;

        Assert.Equal(AiCleanWorkflowOutcomeKind.Cancelled, outcome.Kind);
        Assert.Equal(AiCleanStage.Drive, workflow.Stage);
        Assert.False(workflow.IsBusy);
        Assert.Null(workflow.Scan);
    }

    [Fact]
    public async Task CloseDuringScan_ThenReopen_NewScanWaitsForStaleRunWithoutBusyError()
    {
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource<AiCleanScanResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        AiCleanScanResult secondScan = CreateScan(@"D:\", "ScopeSecond");
        int calls = 0;
        var fake = new FakeAiCleanService
        {
            ScanHandler = (root, _, _) =>
            {
                if (Interlocked.Increment(ref calls) == 1)
                {
                    firstStarted.TrySetResult();
                    // Ignore cancellation to model a slow scan that is still unwinding.
                    return releaseFirst.Task;
                }

                return Task.FromResult(secondScan);
            }
        };
        var ready = new List<AiCleanScanResult>();
        var workflow = new AiCleanWorkflow(fake);
        workflow.ScanReady += scan => ready.Add(scan);
        workflow.Open();
        workflow.Navigate(AiCleanStage.Drive);

        Task<AiCleanScanOutcome> first = workflow.ScanAsync(@"C:\", ct: TestContext.Current.CancellationToken);
        await firstStarted.Task;

        Assert.True(workflow.RequestClose());
        workflow.CompleteClose();
        workflow.Open();
        workflow.Navigate(AiCleanStage.Drive);

        Task<AiCleanScanOutcome> second = workflow.ScanAsync(@"D:\", ct: TestContext.Current.CancellationToken);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(second.IsCompleted);
        Assert.Equal(1, fake.ScanCalls);

        releaseFirst.TrySetResult(CreateScan(@"C:\", "ScopeStale"));
        AiCleanScanOutcome firstOutcome = await first;
        AiCleanScanOutcome secondOutcome = await second;

        Assert.Equal(AiCleanWorkflowOutcomeKind.Stale, firstOutcome.Kind);
        Assert.Equal(AiCleanWorkflowOutcomeKind.Completed, secondOutcome.Kind);
        Assert.Equal(AiCleanStage.Plan, workflow.Stage);
        Assert.Same(secondScan, workflow.Scan);
        Assert.Equal(2, fake.ScanCalls);
        Assert.False(workflow.IsBusy);
        AiCleanScanResult readyScan = Assert.Single(ready);
        Assert.Same(secondScan, readyScan);
    }

    [Fact]
    public async Task ScanAsync_WhenHostBusy_ReturnsBusyKeyInsteadOfScanningStatus()
    {
        var workflow = new AiCleanWorkflow(
            new FakeAiCleanService(),
            externalBusyPredicate: () => true);
        workflow.Open();
        workflow.Navigate(AiCleanStage.Drive);

        AiCleanScanOutcome outcome = await workflow.ScanAsync(
            @"C:\",
            ct: TestContext.Current.CancellationToken);

        Assert.Equal(AiCleanWorkflowOutcomeKind.Busy, outcome.Kind);
        Assert.Equal(
            WinTempCleaner.Services.LocalizationService.Get("AiCleanErrorBusy"),
            outcome.ErrorMessage);
        Assert.NotEqual(
            WinTempCleaner.Services.LocalizationService.Get("AiCleanStatusScanning"),
            outcome.ErrorMessage);
        Assert.Equal(AiCleanStage.Drive, workflow.Stage);
    }

    [Fact]
    public async Task ConfirmationGate_RequiresScanCheckboxAndSelection()
    {
        AiCleanScanResult scan = CreateScan();
        AiCleanConfirmedPlan? builtPlan = null;
        var fake = new FakeAiCleanService
        {
            ScanHandler = (_, _, _) => Task.FromResult(scan),
            ConfirmHandler = (s, ids) =>
            {
                List<string> list = ids?.ToList() ?? new List<string>();
                if (list.Count == 1 && string.Equals(list[0], "ScopeA", StringComparison.Ordinal))
                {
                    builtPlan = CreateConfirmedPlan(s);
                    return new AiCleanPlanValidationResult(true, builtPlan, null);
                }

                return AiCleanPlanValidationResult.Invalid("Scope was not part of the scanned plan.");
            }
        };
        var workflow = new AiCleanWorkflow(fake);
        workflow.Open();
        workflow.Navigate(AiCleanStage.Drive);

        Assert.False(workflow.CanStartClean(false, 1));
        Assert.False(workflow.CanStartClean(true, 0));
        Assert.True(workflow.CanStartClean(true, 1));
        Assert.False(workflow.ConfirmSelection(new[] { "ScopeA" }).IsValid);

        await workflow.ScanAsync(@"C:\", ct: TestContext.Current.CancellationToken);
        Assert.Equal(AiCleanStage.Plan, workflow.Stage);

        Assert.False(workflow.CanStartClean(false, 1));
        Assert.False(workflow.ConfirmSelection(Array.Empty<string>()).IsValid);
        Assert.False(workflow.ConfirmSelection(new[] { "Unknown" }).IsValid);
        Assert.Null(workflow.ConfirmedPlan);

        AiCleanPlanValidationResult result = workflow.ConfirmSelection(new[] { "ScopeA" });
        Assert.True(result.IsValid);
        Assert.Same(builtPlan, result.Plan);
        Assert.Same(builtPlan, workflow.ConfirmedPlan);
    }

    [Fact]
    public async Task CleanAsync_CancellationReturningReport_RendersCancelledReportAndKeepsSurfaceOpen()
    {
        var executeStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<AiCleanReport>(TaskCreationOptions.RunContinuationsAsynchronously);
        var report = new AiCleanReport
        {
            Status = AiCleanReportStatus.Cancelled,
            WasCancelled = true,
            PersistedPath = "cancelled.json"
        };
        var fake = new FakeAiCleanService
        {
            ExecuteHandler = (_, _, _) =>
            {
                executeStarted.TrySetResult();
                return release.Task;
            }
        };
        AiCleanReport? readyReport = null;
        var workflow = new AiCleanWorkflow(fake);
        workflow.ReportReady += r => readyReport = r;
        workflow.Open();
        workflow.Navigate(AiCleanStage.Drive);
        await workflow.ScanAsync(@"C:\", ct: TestContext.Current.CancellationToken);
        AiCleanConfirmedPlan plan = workflow.ConfirmSelection(new[] { "ScopeA" }).Plan!;

        Task<AiCleanCleanOutcome> task = workflow.CleanAsync(plan, ct: TestContext.Current.CancellationToken);
        await executeStarted.Task;
        Assert.Equal(AiCleanStage.Clean, workflow.Stage);

        // Closing during clean only cancels; the surface stays on Clean until the report.
        Assert.False(workflow.RequestClose());
        Assert.Equal(AiCleanStage.Clean, workflow.Stage);
        Assert.False(readyReport is not null);

        release.TrySetResult(report);
        AiCleanCleanOutcome outcome = await task;

        Assert.Equal(AiCleanWorkflowOutcomeKind.Completed, outcome.Kind);
        Assert.Same(report, outcome.Report);
        Assert.Same(report, readyReport);
        Assert.Same(report, workflow.Report);
        Assert.Equal(AiCleanStage.Report, workflow.Stage);
        Assert.False(workflow.IsBusy);
    }

    [Fact]
    public async Task CleanAsync_Exception_ReturnsToPlanStageWithError()
    {
        var fake = new FakeAiCleanService
        {
            ExecuteHandler = (_, _, _) => throw new InvalidOperationException("boom")
        };
        var workflow = new AiCleanWorkflow(fake);
        workflow.Open();
        workflow.Navigate(AiCleanStage.Drive);
        await workflow.ScanAsync(@"C:\", ct: TestContext.Current.CancellationToken);
        AiCleanConfirmedPlan plan = workflow.ConfirmSelection(new[] { "ScopeA" }).Plan!;

        AiCleanCleanOutcome outcome = await workflow.CleanAsync(plan, ct: TestContext.Current.CancellationToken);

        Assert.Equal(AiCleanWorkflowOutcomeKind.Error, outcome.Kind);
        Assert.Contains("boom", outcome.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(AiCleanStage.Plan, workflow.Stage);
        Assert.False(workflow.IsBusy);
    }

    [Fact]
    public async Task ShutdownAsync_CancelsAndWaitsForActiveCleanAndReportState()
    {
        var executeStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<AiCleanReport>(TaskCreationOptions.RunContinuationsAsynchronously);
        var report = new AiCleanReport
        {
            Status = AiCleanReportStatus.Cancelled,
            WasCancelled = true
        };
        var fake = new FakeAiCleanService
        {
            ExecuteHandler = (_, _, _) =>
            {
                executeStarted.TrySetResult();
                return release.Task;
            }
        };
        AiCleanReport? readyReport = null;
        var workflow = new AiCleanWorkflow(fake);
        workflow.ReportReady += r => readyReport = r;
        workflow.Open();
        workflow.Navigate(AiCleanStage.Drive);
        await workflow.ScanAsync(@"C:\", ct: TestContext.Current.CancellationToken);
        AiCleanConfirmedPlan plan = workflow.ConfirmSelection(new[] { "ScopeA" }).Plan!;

        Task<AiCleanCleanOutcome> cleanTask = workflow.CleanAsync(plan, ct: TestContext.Current.CancellationToken);
        await executeStarted.Task;

        Task shutdown = workflow.ShutdownAsync();
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(shutdown.IsCompleted);
        Assert.Null(readyReport);

        release.TrySetResult(report);
        await shutdown;
        AiCleanCleanOutcome outcome = await cleanTask;

        Assert.Equal(AiCleanWorkflowOutcomeKind.Completed, outcome.Kind);
        Assert.Same(report, readyReport);
        Assert.Equal(AiCleanStage.Report, workflow.Stage);
        Assert.False(workflow.IsBusy);
    }

    private sealed class FakeAiCleanService : IAiCleanService
    {
        public Func<string, Action<AiCleanProgress>?, CancellationToken, Task<AiCleanScanResult>>? ScanHandler { get; set; }
        public Func<AiCleanScanResult, CancellationToken, Task<AiCleanNarration>>? NarrationHandler { get; set; }
        public Func<AiCleanConfirmedPlan, Action<AiCleanProgress>?, CancellationToken, Task<AiCleanReport>>? ExecuteHandler { get; set; }
        public Func<AiCleanScanResult, IEnumerable<string>?, AiCleanPlanValidationResult>? ConfirmHandler { get; set; }

        private int _scanCalls;
        public int ScanCalls => Volatile.Read(ref _scanCalls);

        public Task<IReadOnlyList<AiCleanDriveInfo>> GetDrivesAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AiCleanDriveInfo>>(Array.Empty<AiCleanDriveInfo>());

        public Task<AiCleanGreeting> GenerateGreetingAsync(
            AiCleanGreetingContext context,
            CancellationToken ct = default) =>
            Task.FromResult(new AiCleanGreeting(
                "hello", AiCleanProvenance.Local, string.Empty, AiCleanFallbackReason.None));

        public Task<AiCleanScanResult> ScanAsync(
            string volumeRoot,
            Action<AiCleanProgress>? progress = null,
            CancellationToken ct = default)
        {
            Interlocked.Increment(ref _scanCalls);
            return ScanHandler is not null
                ? ScanHandler(volumeRoot, progress, ct)
                : Task.FromResult(CreateScan(volumeRoot));
        }

        public Task<AiCleanNarration> RequestNarrationAsync(
            AiCleanScanResult scan,
            CancellationToken ct = default) =>
            NarrationHandler is not null
                ? NarrationHandler(scan, ct)
                : Task.FromResult(CreateLocalNarration());

        public AiCleanPlanValidationResult ConfirmPlan(
            AiCleanScanResult scan,
            IEnumerable<string>? selectedScopeIds)
        {
            if (ConfirmHandler is not null)
            {
                return ConfirmHandler(scan, selectedScopeIds);
            }

            return new AiCleanPlanValidationResult(true, CreateConfirmedPlan(scan), null);
        }

        public Task<AiCleanReport> ExecuteAsync(
            AiCleanConfirmedPlan confirmedPlan,
            Action<AiCleanProgress>? progress = null,
            CancellationToken ct = default) =>
            ExecuteHandler is not null
                ? ExecuteHandler(confirmedPlan, progress, ct)
                : Task.FromResult(new AiCleanReport { Status = AiCleanReportStatus.Completed });
    }
}
