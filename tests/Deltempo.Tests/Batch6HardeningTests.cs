using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Core.Update;
using WinTempCleaner.Models;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Regression tests for the run-1 Batch 6 fixes: purge sinks re-derive their
/// block decision at delete time (instead of trusting a caller-side
/// preflight), quoted service/task names are refused before they can break
/// out of sc.exe/schtasks arguments, and process trim honors the same
/// expected-name PID-reuse pin as process termination.
/// </summary>
public class Batch6HardeningTests : IDisposable
{
    private readonly string _dir;

    public Batch6HardeningTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "Deltempo_Batch6_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    [Fact]
    public async Task Purge_FileItemWithProtectedExtension_RefusedAtSink()
    {
        // A protected-extension file (.kdbx) presented as a selected leftover
        // must be refused by the sink-time recheck even though no caller ran
        // the CompleteErase preflight (the modal/CLI purge paths never do).
        string vaultPath = Path.Combine(_dir, "vault.kdbx");
        File.WriteAllBytes(vaultPath, new byte[4096]);

        var item = new LeftoverItem
        {
            Type = LeftoverType.File,
            PathOrKey = vaultPath,
            IsSelected = true
        };

        var res = await RootLeftoverPurgeService.PurgeLeftoversAsync(new[] { item }, ct: TestContext.Current.CancellationToken);

        Assert.Equal(0, res.ItemsPurgedCount);
        Assert.True(res.ErrorsCount >= 1, "Expected the shield refusal to be reported as an error.");
        Assert.True(File.Exists(vaultPath), "Protected-extension file must survive the purge.");
    }

    [Fact]
    public void GetBlockReason_ServiceOrTaskNameWithQuote_IsBlocked()
    {
        var serviceItem = new LeftoverItem
        {
            Type = LeftoverType.Service,
            PathOrKey = "evil\"service",
            IsSelected = true
        };
        var taskItem = new LeftoverItem
        {
            Type = LeftoverType.ScheduledTask,
            PathOrKey = "evil\" task",
            IsSelected = true
        };

        string? serviceReason = RootLeftoverPurgeService.GetBlockReason(serviceItem, app: null);
        string? taskReason = RootLeftoverPurgeService.GetBlockReason(taskItem, app: null);

        Assert.NotNull(serviceReason);
        Assert.Contains("quote", serviceReason, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(taskReason);
        Assert.Contains("quote", taskReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TrimProcessMemoryEx_WrongExpectedName_Refused()
    {
        int pid = Environment.ProcessId;
        string actualName;
        using (var self = Process.GetProcessById(pid))
        {
            actualName = self.ProcessName;
        }

        var wrongNames = new Dictionary<int, string> { [pid] = actualName + "_not_this_process" };

        var (success, freed) = ProcessOptimizerService.TrimProcessMemoryEx(new[] { pid }, wrongNames);

        Assert.False(success, "Trim must refuse when the pinned name does not match the live process.");
        Assert.Equal(0, freed);
    }

    [Fact]
    public void GetAppIcon_UncDisplayIcon_ReturnsNullWithoutTouchingNetwork()
    {
        // 192.0.2.1 is TEST-NET-1 (unroutable documentation range): if the
        // guard were missing, File.Exists would attempt an SMB connection.
        // The refusal must happen before any filesystem touch.
        byte[]? icon = AppIconService.GetAppIcon(@"\\192.0.2.1\share\icon.png", string.Empty, "unc-probe");

        Assert.Null(icon);
    }

    [Fact]
    public void GetAppIcon_OversizedPng_ReturnsNull_SmallPngPassesThrough()
    {
        string oversizedPath = Path.Combine(_dir, "huge-icon.png");
        File.WriteAllBytes(oversizedPath, new byte[4 * 1024 * 1024 + 1]);

        Assert.Null(AppIconService.GetAppIcon(oversizedPath, string.Empty, "oversized-icon-probe"));

        string smallPath = Path.Combine(_dir, "small-icon.png");
        byte[] smallBytes = new byte[1024];
        File.WriteAllBytes(smallPath, smallBytes);

        byte[]? icon = AppIconService.GetAppIcon(smallPath, string.Empty, "small-icon-probe");
        Assert.NotNull(icon);
        Assert.Equal(smallBytes.Length, icon.Length);
    }

    [Fact]
    public void IsValidHealthSignalFile_EnforcesNonceBinding()
    {
        string nonce = Guid.NewGuid().ToString("N");
        string good = Path.Combine(_dir, "health-good.signal");
        string bad = Path.Combine(_dir, "health-bad.signal");
        File.WriteAllText(good, $"OK:{nonce}:2026-01-01T00:00:00Z");
        File.WriteAllText(bad, "OK:2026-01-01T00:00:00Z");

        Assert.True(UpdateTransactionCoordinator.IsValidHealthSignalFile(good, nonce));
        Assert.False(UpdateTransactionCoordinator.IsValidHealthSignalFile(bad, nonce));
        // Legacy journals without a nonce fall back to mere existence.
        Assert.True(UpdateTransactionCoordinator.IsValidHealthSignalFile(bad, null));
        Assert.False(UpdateTransactionCoordinator.IsValidHealthSignalFile(Path.Combine(_dir, "missing.signal"), nonce));
    }

    [Fact]
    public void IsWritableByUnprivilegedUsers_ProgramFilesProtected_TempRuleDetected()
    {
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        Assert.False(TaskSchedulerService.IsWritableByUnprivilegedUsers(programFiles),
            "Program Files must not be writable by standard users on a standard install.");

        string probeDir = Path.Combine(_dir, "acl-probe");
        Directory.CreateDirectory(probeDir);
        try
        {
            var security = new DirectoryInfo(probeDir).GetAccessControl();
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(WellKnownSidType.WorldSid, null),
                FileSystemRights.Write,
                AccessControlType.Allow));
            new DirectoryInfo(probeDir).SetAccessControl(security);
        }
        catch (UnauthorizedAccessException)
        {
            // Cannot widen a temp ACL in this environment; the refusal check
            // above still pins the guard's negative case.
            return;
        }

        Assert.True(TaskSchedulerService.IsWritableByUnprivilegedUsers(probeDir),
            "An Everyone:Write rule must be detected as unprivileged-writable.");
    }

    [Fact]
    public void IsTrustedUpdaterPath_OnlyProtectedInstallRoots()
    {
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string updaterPath = Path.Combine(programFiles, "Google", "Update", "GoogleUpdate.exe");

        Assert.True(ProcessSmartCleanService.IsTrustedUpdaterPath(updaterPath));
        Assert.False(ProcessSmartCleanService.IsTrustedUpdaterPath(Path.Combine(_dir, "googleupdate.exe")));
        Assert.False(ProcessSmartCleanService.IsTrustedUpdaterPath(null));
        Assert.False(ProcessSmartCleanService.IsTrustedUpdaterPath(string.Empty));
    }

    [Fact]
    public async Task DeepCleanDryRun_EnumeratesOmittedStages_AndGatesPnputilProjection()
    {
        string dir = Path.Combine(_dir, "scope");
        Directory.CreateDirectory(dir);
        var target = new TargetFolderInfo
        {
            Id = "TestScopeXYZ",
            Name = "Test Scope",
            FolderPath = dir
        };

        var result = await DeepCleanEngine.ExecuteDeepCleanAsync(
            dryRun: true,
            targets: new[] { target }, ct: TestContext.Current.CancellationToken);

        Assert.True(result.DryRun);
        Assert.Contains(result.SummaryHighlights, h => h.Contains("Not projected", StringComparison.Ordinal));
        Assert.Contains(result.SummaryHighlights, h => h.Contains("RAM working-set flush", StringComparison.Ordinal));
        Assert.Contains(result.SummaryHighlights, h => h.Contains("pnputil driver removals not projected", StringComparison.Ordinal));
    }

    [Fact]
    public void GetComprehensiveActiveAppKeywords_PreCancelledToken_ReturnsWithoutThrowing()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Vendor/process evidence gathered before the parallel collectors is
        // still returned; the harvest itself must stop, not throw or hang.
        HashSet<string> keywords = OrphanedAppService.GetComprehensiveActiveAppKeywords(cts.Token);

        Assert.NotEmpty(keywords);
    }

    [Fact]
    public void BuildProcessGroupKey_SeparatesPathsAndSessions()
    {
        string chromeA = ProcessOptimizerService.BuildProcessGroupKey(
            "chrome", @"C:\Program Files\Google\Chrome\chrome.exe", 1);
        string chromeACaseVariant = ProcessOptimizerService.BuildProcessGroupKey(
            "Chrome", @"c:\program files\google\chrome\CHROME.EXE", 1);
        string chromeOtherPath = ProcessOptimizerService.BuildProcessGroupKey(
            "chrome", @"D:\Portable\chrome.exe", 1);
        string chromeOtherSession = ProcessOptimizerService.BuildProcessGroupKey(
            "chrome", @"C:\Program Files\Google\Chrome\chrome.exe", 2);

        // Same software, same session: one group (case-insensitive).
        Assert.Equal(chromeA, chromeACaseVariant);
        // Same name, different image path or session: distinct groups, so a
        // group action can never reach across.
        Assert.NotEqual(chromeA, chromeOtherPath);
        Assert.NotEqual(chromeA, chromeOtherSession);
    }
}
