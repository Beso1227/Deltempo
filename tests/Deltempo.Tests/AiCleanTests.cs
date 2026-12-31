using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Core.AiClean;
using WinTempCleaner.Core.Cleaning;
using WinTempCleaner.Core.Safety;
using WinTempCleaner.Models;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

[Collection("SettingsService")]
public class AiCleanTests : IDisposable
{
    private readonly string _sandboxDir;
    private readonly string _reportsDir;
    private readonly string _volumeRoot;
    private readonly string _otherDriveRoot;

    public AiCleanTests()
    {
        string tempBase = ResolveLocalTempBase();
        _sandboxDir = Path.Combine(tempBase, "Deltempo_AiClean_" + Guid.NewGuid().ToString("N"));
        _reportsDir = Path.Combine(tempBase, "Deltempo_AiCleanReports_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sandboxDir);
        _volumeRoot = Path.GetPathRoot(Path.GetFullPath(_sandboxDir)) ?? "C:\\";
        char current = char.ToUpperInvariant(_volumeRoot[0]);
        char other = current == 'Z' ? 'Y' : 'Z';
        if (current == 'Y' && other == 'Y') other = 'Z';
        _otherDriveRoot = other + ":\\";
    }

    /// <summary>
    /// AI Clean sandboxes must live on a local drive root that normalizes to a drive letter
    /// (for example C:\). A redirected %TEMP% on a UNC share, mapped network drive, or
    /// unavailable volume would make the volume-scoped planner reject every sandbox. Validate
    /// %TEMP% first, fall back to %LOCALAPPDATA%\Temp, and fail with a clear diagnostic instead
    /// of letting tests fail later with a confusing "outside the selected volume" error.
    /// </summary>
    private static string ResolveLocalTempBase()
    {
        var failures = new List<string>();
        var candidates = new List<string?>
        {
            Environment.GetEnvironmentVariable("TEMP"),
            Environment.GetEnvironmentVariable("TMP"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp")
        };

        foreach (string? candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            string full;
            try
            {
                full = Path.GetFullPath(candidate);
            }
            catch (Exception ex)
            {
                failures.Add($"{candidate}: Path.GetFullPath failed ({ex.Message})");
                continue;
            }

            if (full.StartsWith(@"\\", StringComparison.Ordinal) || full.StartsWith("//", StringComparison.Ordinal))
            {
                failures.Add($"{full}: UNC/network paths cannot host the AI Clean volume-scoped sandbox");
                continue;
            }

            string? root = Path.GetPathRoot(full);
            if (string.IsNullOrWhiteSpace(root) || root.Length < 2 || !char.IsLetter(root[0]) || root[1] != ':')
            {
                failures.Add($"{full}: not under a local drive-letter root");
                continue;
            }

            try
            {
                var drive = new DriveInfo(root);
                if (!drive.IsReady ||
                    (drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable))
                {
                    failures.Add($"{full}: drive {root} is {(drive.IsReady ? drive.DriveType.ToString() : "not ready")} (must be a ready local fixed or removable drive)");
                    continue;
                }

                Directory.CreateDirectory(full);
                return full;
            }
            catch (Exception ex)
            {
                failures.Add($"{full}: {ex.Message}");
            }
        }

        throw new InvalidOperationException(
            "AI Clean tests require a local ready temp directory under a drive-letter root. Checked: " +
            string.Join("; ", failures));
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        TryDelete(_sandboxDir);
        TryDelete(_reportsDir);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"[Deltempo] Suppressed exception: {ex.Message}");
        }
    }

    private static AiCleanDriveInfo DriveFor(string root) => new(
        root,
        root.TrimEnd('\\') + " - Test Drive",
        "Test Drive",
        "NTFS",
        DriveType.Fixed,
        IsReady: true,
        TotalBytes: 100L * 1024 * 1024 * 1024,
        FreeBytes: 40L * 1024 * 1024 * 1024,
        UsedBytes: 60L * 1024 * 1024 * 1024,
        IsSystemDrive: false,
        UnavailableReason: null);

    private static TargetFolderInfo SandboxTarget(string dir, string id = "SandboxTest", string name = "Sandbox Test Scope")
        => new()
        {
            Id = id,
            Name = name,
            Category = "User Cache",
            FolderPath = dir,
            IsSafeModeEligible = true,
            HasAccess = true,
            RequiresAdmin = false
        };

    private static AiCleanAiSettings OfflineSettings(bool sendToRecycleBin = false) => new()
    {
        Enabled = false,
        ConsentGranted = false,
        Provider = "BuiltIn",
        SendToRecycleBin = sendToRecycleBin
    };

    private static AiCleanAiSettings OnlineSettings(
        bool consent = true,
        bool enabled = true,
        string provider = "Gemini",
        string apiKey = "test-key",
        string model = "",
        bool sendToRecycleBin = false) => new()
        {
            Enabled = enabled,
            ConsentGranted = consent,
            Provider = provider,
            ApiKey = apiKey,
            ModelName = model,
            OllamaEndpoint = string.Empty,
            SendToRecycleBin = sendToRecycleBin
        };

    private static string CreateOldTempFile(string dir, string name, string content = "stale cache payload")
    {
        string path = Path.Combine(dir, name);
        File.WriteAllText(path, content);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-72));
        return path;
    }

    private static string CreateRecentTempFile(string dir, string name, string content = "recent cache payload")
    {
        string path = Path.Combine(dir, name);
        File.WriteAllText(path, content);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-5));
        return path;
    }

    private static string CreateProtectedFile(string dir, string name = "id_rsa")
    {
        string path = Path.Combine(dir, name);
        File.WriteAllText(path, "-----BEGIN OPENSSH " + "PRIVATE KEY-----"); // DevSkim: ignore DS173238
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-72));
        return path;
    }

    // Tests must not depend on the machine's live volume free space. The default deterministic
    // probe keeps before/after arithmetic reproducible; individual tests can override it.
    private AiCleanService CreateService(
        IEnumerable<TargetFolderInfo> targets,
        IAiCleanCompletionClient? client = null,
        Func<AiCleanAiSettings>? settings = null,
        Func<bool>? busy = null,
        Func<IReadOnlyList<AiCleanDriveInfo>>? drives = null,
        TimeSpan? greetingBudget = null,
        TimeSpan? narrationTimeout = null,
        AiCleanReportStore? store = null,
        Func<CancellationToken, Task<IReadOnlyList<TargetFolderInfo>>>? dynamicTargetLoader = null,
        Func<string, long?>? freeSpaceProbe = null) => new(
            driveProvider: drives ?? (() => new[] { DriveFor(_volumeRoot) }),
            targetProvider: () => targets.ToList(),
            settingsProvider: settings ?? (() => OfflineSettings()),
            aiClient: client ?? new FakeCompletionClient(),
            reportStore: store ?? new AiCleanReportStore(_reportsDir),
            externalBusyPredicate: busy ?? (() => false),
            greetingBudget: greetingBudget,
            narrationTimeout: narrationTimeout,
            dynamicTargetLoader: dynamicTargetLoader,
            freeSpaceProbe: freeSpaceProbe ?? (_ => 1_000_000_000L));

    private async Task<(AiCleanService Service, AiCleanScanResult Scan, TargetFolderInfo Target)> ScanSandboxAsync(
        CancellationToken ct,
        AiCleanAiSettings? settings = null,
        IAiCleanCompletionClient? client = null,
        AiCleanReportStore? store = null)
    {
        TargetFolderInfo target = SandboxTarget(_sandboxDir);
        AiCleanService service = CreateService(
            new[] { target },
            client: client,
            settings: settings is null ? null : () => settings,
            store: store);
        AiCleanScanResult scan = await service.ScanAsync(_volumeRoot, null, ct);
        return (service, scan, target);
    }

    private sealed class FakeCompletionClient : IAiCleanCompletionClient
    {
        public int Calls;
        public Func<AiChatRequest, CancellationToken, Task<string>> Handler { get; set; } =
            (_, _) => Task.FromResult("{}");

        public Func<AiChatRequest, CancellationToken, Task<string>>? SyncHandler { get; set; }

        public Task<string> CompleteAsync(AiChatRequest request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            if (SyncHandler is not null)
            {
                return SyncHandler(request, ct);
            }

            return Handler(request, ct);
        }
    }

    private sealed class RecordingProgress : List<AiCleanProgress>
    {
        public void Report(AiCleanProgress value) => Add(value);
    }

    // -----------------------------------------------------------------
    // Volume scoping
    // -----------------------------------------------------------------

    [Theory]
    [InlineData("C:\\", true)]
    [InlineData("c:/", true)]
    [InlineData("C:", true)]
    [InlineData("C:\\Temp", false)]
    [InlineData("C:\\Temp\\nested", false)]
    [InlineData("temp", false)]
    [InlineData("", false)]
    [InlineData("\\\\.\\C:\\", true)]
    [InlineData("\\\\server\\share\\", false)]
    public void TryNormalizeVolumeRoot_AcceptsOnlyMountedDriveRoots(string candidate, bool expected)
    {
        bool actual = VolumeScopeFilter.TryNormalizeVolumeRoot(candidate, out string normalized);

        Assert.Equal(expected, actual);
        if (expected)
        {
            Assert.EndsWith(":\\", normalized, StringComparison.Ordinal);
            Assert.Equal(3, normalized.Length);
        }
        else
        {
            Assert.Equal(string.Empty, normalized);
        }
    }

    [Fact]
    public void IsPathOnVolume_UsesDriveBoundaryNotStringPrefix()
    {
        Assert.True(VolumeScopeFilter.IsPathOnVolume("C:\\", "C:\\"));
        Assert.True(VolumeScopeFilter.IsPathOnVolume("C:\\Temp\\file.tmp", "C:\\"));
        Assert.True(VolumeScopeFilter.IsPathOnVolume("c:/temp/file.tmp", "C:\\"));
        Assert.False(VolumeScopeFilter.IsPathOnVolume("D:\\Temp\\file.tmp", "C:\\"));
        Assert.False(VolumeScopeFilter.IsPathOnVolume("\\\\server\\share\\file.tmp", "C:\\"));
        Assert.False(VolumeScopeFilter.IsPathOnVolume(null, "C:\\"));
        Assert.False(VolumeScopeFilter.IsPathOnVolume("C:\\Temp", "not-a-root"));
        Assert.False(VolumeScopeFilter.IsPathInsideAnyRoot("C:\\Temp\\..\\..\\D:\\file.tmp", new[] { "C:\\Temp" }));
    }

    [Fact]
    public void IsPathInsideAnyRoot_RejectsSiblingPrefixAndTraversal()
    {
        Assert.True(VolumeScopeFilter.IsPathInsideAnyRoot("C:\\Temp\\a.tmp", new[] { "C:\\Temp" }));
        Assert.False(VolumeScopeFilter.IsPathInsideAnyRoot("C:\\TempEvil\\a.tmp", new[] { "C:\\Temp" }));
        Assert.False(VolumeScopeFilter.IsPathInsideAnyRoot("C:\\Temp\\..\\Windows\\a.tmp", new[] { "C:\\Temp" }));
        Assert.True(VolumeScopeFilter.IsPathInsideAnyRoot("C:\\Temp\\..\\Temp\\a.tmp", new[] { "C:\\Temp" }));
        Assert.False(VolumeScopeFilter.IsPathInsideAnyRoot("D:\\Temp\\a.tmp", new[] { "C:\\Temp" }));
    }

    [Fact]
    public void FilterDirectoriesForVolume_PreservesOrderAndDeduplicates()
    {
        List<string> filtered = VolumeScopeFilter.FilterDirectoriesForVolume(
            new[]
            {
                "C:\\Temp",
                "D:\\Other",
                "c:\\temp",
                "C:\\Temp\\nested",
                "C:\\"
            },
            "C:\\");

        Assert.Equal(new[] { "C:\\Temp", "C:\\Temp\\nested", "C:\\" }, filtered);
        Assert.Empty(VolumeScopeFilter.FilterDirectoriesForVolume(new[] { "C:\\Temp" }, "not-a-root"));
    }

    [Fact]
    public void CleanupPlanner_WithOtherVolumeRoot_ReturnsEmptyPlanAndIgnoresDirectories()
    {
        string oldFile = CreateOldTempFile(_sandboxDir, "planner_scope.tmp");
        CancellationToken ct = TestContext.Current.CancellationToken;

        CleanupPlan plan = CleanupPlanner.CreatePlan(
            scopeId: "PlannerScope",
            scopeName: "Planner Scope",
            directories: new[] { _sandboxDir },
            category: "User Cache",
            apply24HourShield: true,
            sendToRecycleBin: false,
            ct: ct,
            volumeRoot: _otherDriveRoot);

        Assert.Empty(plan.Actions);
        Assert.True(File.Exists(oldFile));
    }

    [Fact]
    public async Task CleanFolderAsync_VolumeOverload_RefusesOtherVolumeAndSpecialScopes()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string oldFile = CreateOldTempFile(_sandboxDir, "volume_overload.tmp");

        var target = SandboxTarget(_sandboxDir);
        var cleaner = new CleanerService();
        var otherVolumeResult = await cleaner.CleanFolderAsync(
            target,
            safeMode24Hours: true,
            logAction: (_, _) => { },
            progressReport: _ => { },
            ct,
            _otherDriveRoot);

        Assert.Equal((0L, 0, 0, 0, 0), otherVolumeResult);
        Assert.True(File.Exists(oldFile));

        foreach (string specialId in new[] { "RecycleBin", "SystemRestorePoints", "WinUpdateCleanup", "DeviceDriverPackages" })
        {
            var special = SandboxTarget(_sandboxDir, specialId, specialId);
            special.ResolvedDirectoriesOverride = new List<string> { _sandboxDir };
            var result = await cleaner.CleanFolderAsync(
                special,
                safeMode24Hours: true,
                logAction: (_, _) => { },
                progressReport: _ => { },
                ct,
                _volumeRoot);
            Assert.Equal((0L, 0, 0, 0, 0), result);
        }

        Assert.True(File.Exists(oldFile));
    }

    [Fact]
    public async Task CleanFolderAsync_ExistingUnscopedOverload_StillCleansOldFiles()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string oldFile = CreateOldTempFile(_sandboxDir, "unscoped.tmp");
        var target = SandboxTarget(_sandboxDir);

        var result = await new CleanerService().CleanFolderAsync(
            target,
            safeMode24Hours: true,
            logAction: (_, _) => { },
            progressReport: _ => { },
            ct);

        Assert.True(result.freedBytes > 0);
        Assert.False(File.Exists(oldFile));
    }

    // -----------------------------------------------------------------
    // Read-only scanning and drive facts
    // -----------------------------------------------------------------

    [Fact]
    public async Task ScanAsync_IsReadOnly_FiltersScopesAndReportsBoundedProgress()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string oldFile = CreateOldTempFile(_sandboxDir, "scan_old.tmp");
        string recentFile = CreateRecentTempFile(_sandboxDir, "scan_recent.tmp");
        string protectedFile = CreateProtectedFile(_sandboxDir);

        var special = new TargetFolderInfo
        {
            Id = "RecycleBin",
            Name = "Recycle Bin",
            Category = "System",
            FolderPath = _sandboxDir,
            IsSpecialShellTarget = true,
            HasAccess = true,
            IsSafeModeEligible = true
        };
        var adminOnly = new TargetFolderInfo
        {
            Id = "AdminOnly",
            Name = "Admin Only",
            Category = "System",
            FolderPath = _sandboxDir,
            HasAccess = false,
            RequiresAdmin = true,
            IsSafeModeEligible = true
        };
        var offVolume = new TargetFolderInfo
        {
            Id = "OffVolume",
            Name = "Off Volume",
            Category = "User Cache",
            FolderPath = Path.Combine(_otherDriveRoot, "elsewhere"),
            IsSafeModeEligible = true,
            HasAccess = true,
            ResolvedDirectoriesOverride = new List<string> { Path.Combine(_otherDriveRoot, "elsewhere") }
        };
        var sandbox = SandboxTarget(_sandboxDir);

        var progress = new RecordingProgress();
        AiCleanService service = CreateService(new[] { special, adminOnly, offVolume, sandbox });
        AiCleanScanResult scan = await service.ScanAsync(_volumeRoot, progress.Report, ct);

        Assert.True(File.Exists(oldFile), "Read-only scan must not delete files.");
        Assert.True(File.Exists(recentFile));
        Assert.True(File.Exists(protectedFile));

        AiCleanScanScope scope = Assert.Single(scan.Scopes);
        Assert.Equal("SandboxTest", scope.ScopeId);
        Assert.Equal(new FileInfo(oldFile).Length, scope.EligibleBytes);
        Assert.Equal(1, scope.EligibleCount);
        Assert.Equal(new FileInfo(recentFile).Length, scope.ReviewRequiredBytes);
        Assert.Equal(1, scope.ReviewRequiredCount);
        Assert.True(scope.ProtectedBytes >= new FileInfo(protectedFile).Length);
        string resolvedSandbox = Assert.Single(scope.ResolvedDirectories);
        Assert.Equal(PathSecurity.NormalizeCanonicalPath(_sandboxDir), resolvedSandbox, ignoreCase: true);
        Assert.All(scope.ResolvedDirectories, dir => Assert.True(VolumeScopeFilter.IsPathOnVolume(dir, _volumeRoot)));

        Assert.Equal(3, scan.SkippedScopes.Count);
        Assert.Contains(scan.SkippedScopes, s => s.ScopeId == "RecycleBin" && !string.IsNullOrWhiteSpace(s.Reason));
        Assert.Contains(scan.SkippedScopes, s => s.ScopeId == "AdminOnly" && !string.IsNullOrWhiteSpace(s.Reason));
        Assert.Contains(scan.SkippedScopes, s => s.ScopeId == "OffVolume" && !string.IsNullOrWhiteSpace(s.Reason));

        Assert.True(scan.SafetyShieldEnabled);
        Assert.False(AiCleanService.IsRunning);

        Assert.NotEmpty(progress);
        Assert.True(progress.Count <= 6, $"Expected bounded per-scope progress, got {progress.Count} callbacks.");
        Assert.Equal(progress.Select(p => p.Completed).OrderBy(c => c), progress.Select(p => p.Completed));
        AiCleanProgress last = progress[^1];
        Assert.Equal(AiCleanStage.Agent, last.Stage);
        Assert.Equal(4, last.Completed);
        Assert.Equal(4, last.Total);
        Assert.Equal(1, last.Fraction, 3);
        Assert.All(progress, p => Assert.InRange(p.Fraction, 0, 1));
    }

    [Fact]
    public async Task ScanAsync_AppendsDynamicRulepackTargets_AndRecordsSkipReasons()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        CreateOldTempFile(_sandboxDir, "rulepack_old.tmp");
        var builtIn = SandboxTarget(_sandboxDir, id: "SandboxTest");
        var ruleTarget = SandboxTarget(_sandboxDir, id: "rule-123", name: "Rulepack Scope");
        var duplicateTarget = SandboxTarget(_sandboxDir, id: "rule-123", name: "Duplicate Rulepack");
        var excludedRule = new TargetFolderInfo
        {
            Id = "rule-recycle",
            Name = "Rulepack Recycle",
            Category = "System",
            FolderPath = _sandboxDir,
            IsSpecialShellTarget = true,
            IsSafeModeEligible = true,
            HasAccess = true
        };
        var unshieldedRule = new TargetFolderInfo
        {
            Id = "rule-noshield",
            Name = "Rulepack Unshielded",
            Category = "User Cache",
            FolderPath = _sandboxDir,
            IsSafeModeEligible = false,
            HasAccess = true
        };
        var service = CreateService(
            new[] { builtIn },
            dynamicTargetLoader: _ => Task.FromResult<IReadOnlyList<TargetFolderInfo>>(
                new[] { duplicateTarget, ruleTarget, excludedRule, unshieldedRule }));

        AiCleanScanResult scan = await service.ScanAsync(_volumeRoot, null, ct);

        Assert.Equal(2, scan.Scopes.Count);
        AiCleanScanScope ruleScope = Assert.Single(scan.Scopes, s => s.ScopeId == "rule-123");
        Assert.True(ruleScope.EligibleBytes > 0);
        Assert.Contains(scan.SkippedScopes, s => s.ScopeId == "rule-recycle" && !string.IsNullOrWhiteSpace(s.Reason));
        Assert.Contains(scan.SkippedScopes, s => s.ScopeId == "rule-noshield" && !string.IsNullOrWhiteSpace(s.Reason));

        AiCleanPlanValidationResult confirmation = service.ConfirmPlan(scan, new[] { "rule-123" });
        Assert.True(confirmation.IsValid);
        Assert.NotNull(confirmation.Plan);
        Assert.Equal("rule-123", Assert.Single(confirmation.Plan!.Scopes).ScopeId);
    }

    [Fact]
    public async Task ScanAsync_WithCancelledToken_ReleasesGuardAndThrows()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        TargetFolderInfo target = SandboxTarget(_sandboxDir);
        var service = CreateService(new[] { target });

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.ScanAsync(_volumeRoot, null, cts.Token));

        Assert.False(AiCleanService.IsRunning);
        AiCleanScanResult scan = await service.ScanAsync(_volumeRoot, null, ct);
        Assert.Single(scan.Scopes);
    }

    [Fact]
    public async Task GetDrivesAsync_UsesMeasuredDriveSnapshot()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        AiCleanDriveInfo drive = DriveFor(_volumeRoot);
        var service = CreateService(Array.Empty<TargetFolderInfo>(), drives: () => new[] { drive });

        IReadOnlyList<AiCleanDriveInfo> drives = await service.GetDrivesAsync(ct);

        AiCleanDriveInfo actual = Assert.Single(drives);
        Assert.Equal(_volumeRoot, actual.RootPath);
        Assert.Equal(drive.TotalBytes, actual.TotalBytes);
        Assert.Equal(drive.FreeBytes, actual.FreeBytes);
        Assert.True(actual.IsAvailable);
    }

    // -----------------------------------------------------------------
    // AI gate, timeout, fallback, grounding
    // -----------------------------------------------------------------

    [Fact]
    public async Task Narration_WithoutConsentOrSettings_FallsBackLocallyWithoutCallingClient()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string oldFile = CreateOldTempFile(_sandboxDir, "gate_old.tmp");
        Assert.False(string.IsNullOrEmpty(oldFile));

        var cases = new (AiCleanAiSettings Settings, AiCleanFallbackReason Reason)[]
        {
            (OnlineSettings(consent: false), AiCleanFallbackReason.ConsentRequired),
            (OnlineSettings(enabled: false), AiCleanFallbackReason.Disabled),
            (OnlineSettings(provider: "BuiltIn"), AiCleanFallbackReason.BuiltInProvider),
            (OnlineSettings(provider: "Gemini", apiKey: ""), AiCleanFallbackReason.InvalidSettings)
        };

        foreach ((AiCleanAiSettings settings, AiCleanFallbackReason expectedReason) in cases)
        {
            var client = new FakeCompletionClient();
            (AiCleanService service, AiCleanScanResult scan, _) = await ScanSandboxAsync(ct, settings, client);

            AiCleanNarration narration = await service.RequestNarrationAsync(scan, ct);

            Assert.Equal(AiCleanProvenance.Local, narration.Provenance);
            Assert.Equal(expectedReason, narration.FallbackReason);
            Assert.Equal(0, client.Calls);
            Assert.False(string.IsNullOrWhiteSpace(narration.Headline));
            Assert.False(string.IsNullOrWhiteSpace(narration.Narration));
            Assert.Same(narration, scan.Narration);
        }
    }

    [Fact]
    public async Task Narration_ValidGroundedResponse_IsAttachedByScopeIdAndDoesNotChangePlan()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        CreateOldTempFile(_sandboxDir, "grounded_old.tmp");
        var client = new FakeCompletionClient
        {
            Handler = (_, _) => Task.FromResult(
                "{\"headline\":\"Cleanup overview ready\",\"narration\":\"Review the ranked scopes before you confirm.\"," +
                "\"priorities\":[{\"scopeId\":\"SandboxTest\",\"rank\":1,\"reason\":\"Largest measured opportunity\"}]}")
        };
        (AiCleanService service, AiCleanScanResult scan, _) = await ScanSandboxAsync(ct, OnlineSettings(), client);

        int actionCountBefore = scan.Scopes[0].Plan.Actions.Count;
        long eligibleBefore = scan.EligibleBytes;
        AiCleanNarration narration = await service.RequestNarrationAsync(scan, ct);

        Assert.Equal(1, client.Calls);
        Assert.Equal(AiCleanProvenance.Ai, narration.Provenance);
        Assert.Equal(AiCleanFallbackReason.None, narration.FallbackReason);
        Assert.Contains("Gemini", narration.ProviderUsed, StringComparison.Ordinal);
        Assert.Equal("Cleanup overview ready", narration.Headline);
        AiCleanPlanPriority priority = Assert.Single(narration.Priorities);
        Assert.Equal("SandboxTest", priority.ScopeId);
        Assert.Equal(1, priority.Rank);

        Assert.Equal(actionCountBefore, scan.Scopes[0].Plan.Actions.Count);
        Assert.Equal(eligibleBefore, scan.EligibleBytes);

        AiCleanPlanValidationResult confirmation = service.ConfirmPlan(scan, new[] { "SandboxTest" });
        Assert.True(confirmation.IsValid);
        Assert.NotNull(confirmation.Plan);
        Assert.Same(narration, confirmation.Plan!.Narration);
        Assert.Equal(actionCountBefore, confirmation.Plan.Scopes[0].Plan.Actions.Count);
    }

    [Fact]
    public async Task Narration_ProviderFailuresTimeoutAndMalformedJson_FallBackLocally()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        CreateOldTempFile(_sandboxDir, "failure_old.tmp");

        var cases = new (Func<AiChatRequest, CancellationToken, Task<string>> Handler, AiCleanFallbackReason Reason)[]
        {
            ((_, _) => Task.FromResult("not json"), AiCleanFallbackReason.MalformedResponse),
            ((_, _) => Task.FromResult("{\"headline\":\"Free 5 GB\",\"narration\":\"Ready.\",\"priorities\":[]}"), AiCleanFallbackReason.MalformedResponse),
            ((_, _) => Task.FromResult("{\"headline\":\"Ready\",\"narration\":\"Ready.\",\"priorities\":[{\"scopeId\":\"UnknownScope\",\"rank\":1,\"reason\":\"Invented\"}]}"), AiCleanFallbackReason.MalformedResponse),
            ((_, _) => Task.FromException<string>(new AiProviderException(AiFailureKind.RateLimited, "slow down")), AiCleanFallbackReason.ProviderFailure),
            ((_, _) => new TaskCompletionSource<string>().Task, AiCleanFallbackReason.Timeout)
        };

        foreach ((var handler, AiCleanFallbackReason expectedReason) in cases)
        {
            var client = new FakeCompletionClient { Handler = handler };
            AiCleanAiSettings settings = OnlineSettings(apiKey: "super-secret-test-key");
            AiCleanService service = CreateService(
                new[] { SandboxTarget(_sandboxDir) },
                client: client,
                settings: () => settings,
                narrationTimeout: TimeSpan.FromMilliseconds(40));
            AiCleanScanResult scan = await service.ScanAsync(_volumeRoot, null, ct);

            AiCleanNarration narration = await service.RequestNarrationAsync(scan, ct);

            Assert.Equal(AiCleanProvenance.Local, narration.Provenance);
            Assert.Equal(expectedReason, narration.FallbackReason);
            Assert.DoesNotContain("super-secret-test-key", narration.Headline + narration.Narration, StringComparison.Ordinal);
            Assert.NotEmpty(narration.Priorities);
            Assert.All(narration.Priorities, p => Assert.Equal("SandboxTest", p.ScopeId));
        }
    }

    [Fact]
    public async Task Greeting_RespectsGateAndShortBudget()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var context = new AiCleanGreetingContext(_volumeRoot, "Test Drive", HasDrive: true);

        var blockedClient = new FakeCompletionClient();
        var blocked = CreateService(Array.Empty<TargetFolderInfo>(), blockedClient, () => OfflineSettings());
        AiCleanGreeting noConsent = await blocked.GenerateGreetingAsync(context, ct);
        Assert.Equal(AiCleanProvenance.Local, noConsent.Provenance);
        Assert.Equal(AiCleanFallbackReason.ConsentRequired, noConsent.FallbackReason);
        Assert.Equal(0, blockedClient.Calls);

        var validClient = new FakeCompletionClient
        {
            Handler = (_, _) => Task.FromResult("{\"greeting\":\"Welcome. Let us review your drive together.\"}")
        };
        var validService = CreateService(Array.Empty<TargetFolderInfo>(), validClient, () => OnlineSettings());
        AiCleanGreeting valid = await validService.GenerateGreetingAsync(context, ct);
        Assert.Equal(AiCleanProvenance.Ai, valid.Provenance);
        Assert.Equal("Welcome. Let us review your drive together.", valid.Text);

        var slowClient = new FakeCompletionClient
        {
            Handler = (_, _) => new TaskCompletionSource<string>().Task
        };
        var slowService = CreateService(
            Array.Empty<TargetFolderInfo>(),
            slowClient,
            () => OnlineSettings(),
            greetingBudget: TimeSpan.FromMilliseconds(40));
        AiCleanGreeting timedOut = await slowService.GenerateGreetingAsync(context, ct);
        Assert.Equal(AiCleanProvenance.Local, timedOut.Provenance);
        Assert.Equal(AiCleanFallbackReason.Timeout, timedOut.FallbackReason);
        Assert.False(string.IsNullOrWhiteSpace(timedOut.Text));
        Assert.Equal(TimeSpan.FromSeconds(2), AiCleanService.DefaultGreetingBudget);

        var badClient = new FakeCompletionClient
        {
            Handler = (_, _) => Task.FromResult("{\"greeting\":\"Ready 3\"}")
        };
        var badService = CreateService(Array.Empty<TargetFolderInfo>(), badClient, () => OnlineSettings());
        AiCleanGreeting malformed = await badService.GenerateGreetingAsync(context, ct);
        Assert.Equal(AiCleanProvenance.Local, malformed.Provenance);
        Assert.Equal(AiCleanFallbackReason.MalformedResponse, malformed.FallbackReason);
    }

    [Fact]
    public async Task DigestAndPrompt_ContainNoPathsOrFileNames()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string oldFile = CreateOldTempFile(_sandboxDir, "secret_filename_alpha.tmp");
        string fileName = Path.GetFileName(oldFile);
        var client = new FakeCompletionClient
        {
            Handler = (_, _) => Task.FromResult(
                "{\"headline\":\"Ready\",\"narration\":\"Review the scopes.\",\"priorities\":[{\"scopeId\":\"SandboxTest\",\"rank\":1,\"reason\":\"Largest area\"}]}")
        };
        (AiCleanService service, AiCleanScanResult scan, _) = await ScanSandboxAsync(ct, OnlineSettings(), client);

        AiCleanDigest digest = AiCleanDigestBuilder.Build(scan);
        string serialized = AiCleanDigestBuilder.SerializeForPrompt(digest);
        string? capturedPrompt = null;
        client.Handler = (request, _) =>
        {
            capturedPrompt = request.SystemPrompt + "\n" + request.UserPrompt;
            return Task.FromResult(
                "{\"headline\":\"Ready\",\"narration\":\"Review the scopes.\",\"priorities\":[{\"scopeId\":\"SandboxTest\",\"rank\":1,\"reason\":\"Largest area\"}]}");
        };

        await service.RequestNarrationAsync(scan, ct);

        string prompt = capturedPrompt ?? string.Empty;
        foreach (string haystack in new[] { serialized, prompt })
        {
            Assert.DoesNotContain(_sandboxDir, haystack, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(fileName, haystack, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("secret_filename_alpha", haystack, StringComparison.OrdinalIgnoreCase);
        }
        Assert.Contains("SandboxTest", serialized, StringComparison.Ordinal);
    }

    // -----------------------------------------------------------------
    // Strict parser
    // -----------------------------------------------------------------

    [Fact]
    public void Parser_AcceptsValidNarrationAndOrdersPrioritiesByRank()
    {
        bool ok = AiCleanResponseParser.TryParseNarration(
            "{\"headline\":\"Cleanup overview ready\",\"narration\":\"Review the ranked scopes before you confirm.\"," +
            "\"priorities\":[{\"scopeId\":\"UserTemp\",\"rank\":2,\"reason\":\"Steady cache growth\"}," +
            "{\"scopeId\":\"BrowserCaches\",\"rank\":1,\"reason\":\"Broad browser cache\"}]}",
            new[] { "UserTemp", "BrowserCaches" },
            out AiCleanParsedNarration? parsed,
            out string error);

        Assert.True(ok, error);
        Assert.NotNull(parsed);
        Assert.Equal("Cleanup overview ready", parsed!.Headline);
        Assert.Equal(2, parsed.Priorities.Count);
        Assert.Equal("BrowserCaches", parsed.Priorities[0].ScopeId);
        Assert.Equal(1, parsed.Priorities[0].Rank);
        Assert.Equal("UserTemp", parsed.Priorities[1].ScopeId);
    }

    [Theory]
    [InlineData("{\"headline\":\"Ready\",\"narration\":\"Review the scopes.\",\"priorities\":[],\"actions\":[\"delete\"]}")]
    [InlineData("{\"headline\":\"Ready\",\"narration\":\"Review the scopes.\",\"priorities\":[{\"scopeId\":\"UnknownScope\",\"rank\":1,\"reason\":\"Invented\"}]}")]
    [InlineData("{\"headline\":\"Ready\",\"narration\":\"Review the scopes.\",\"priorities\":[{\"scopeId\":\"UserTemp\",\"rank\":1,\"reason\":\"First\"},{\"scopeId\":\"UserTemp\",\"rank\":2,\"reason\":\"Again\"}]}")]
    [InlineData("{\"headline\":\"Ready\",\"narration\":\"Review the scopes.\",\"priorities\":[{\"scopeId\":\"UserTemp\",\"rank\":1,\"reason\":\"First\"},{\"scopeId\":\"BrowserCaches\",\"rank\":1,\"reason\":\"Same rank\"}]}")]
    [InlineData("{\"headline\":\"Ready\",\"narration\":\"Free 5 GB now\",\"priorities\":[]}")]
    [InlineData("{\"headline\":\"Ready\",\"narration\":\"Review C:\\\\Temp first\",\"priorities\":[]}")]
    [InlineData("{\"headline\":\"Ready\",\"narration\":\"Discount 50% off\",\"priorities\":[]}")]
    [InlineData("{\"headline\":\"Ready\",\"narration\":\"Review\\u0001the scopes\",\"priorities\":[]}")]
    [InlineData("{\"headline\":\"Ready\",\"narration\":\"Review the scopes.\",\"priorities\":[{\"scopeId\":\"UserTemp\",\"rank\":0,\"reason\":\"Bad rank\"}]}")]
    [InlineData("{\"headline\":\"Ready\",\"narration\":\"Review the scopes.\",\"priorities\":[{\"scopeId\":\"UserTemp\",\"rank\":1,\"reason\":\"Extra\",\"extra\":\"x\"}]}")]
    [InlineData("{\"headline\":\"Ready\",\"narration\":\"Review the scopes.\"} trailing words")]
    [InlineData("not json at all")]
    [InlineData("")]
    public void Parser_RejectsUngroundedNumericPathlikeOrMalformedNarration(string raw)
    {
        bool ok = AiCleanResponseParser.TryParseNarration(
            raw,
            new[] { "UserTemp", "BrowserCaches" },
            out AiCleanParsedNarration? parsed,
            out string error);

        Assert.False(ok);
        Assert.Null(parsed);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void Parser_AcceptsGroundedIdentifierScopeIdsWithDigitsAndHyphen()
    {
        bool ok = AiCleanResponseParser.TryParseNarration(
            "{\"headline\":\"Cleanup overview ready\",\"narration\":\"Review the ranked scopes before you confirm.\"," +
            "\"priorities\":[{\"scopeId\":\"rule-123\",\"rank\":1,\"reason\":\"Largest measured opportunity\"}]}",
            new[] { "rule-123" },
            out AiCleanParsedNarration? parsed,
            out string error);

        Assert.True(ok, error);
        Assert.NotNull(parsed);
        AiCleanPlanPriority priority = Assert.Single(parsed!.Priorities);
        Assert.Equal("rule-123", priority.ScopeId);

        Assert.True(AiCleanResponseParser.IsSafeIdentifier("rule-123", 96));
        Assert.True(AiCleanResponseParser.IsSafeIdentifier("Scope_1.a-b", 96));
        Assert.False(AiCleanResponseParser.IsSafeIdentifier("../evil", 96));
        Assert.False(AiCleanResponseParser.IsSafeIdentifier("rule/123", 96));
        Assert.False(AiCleanResponseParser.IsSafeIdentifier("rule\\123", 96));
        Assert.False(AiCleanResponseParser.IsSafeIdentifier("rule:123", 96));
        Assert.False(AiCleanResponseParser.IsSafeIdentifier("rule 123", 96));
        Assert.False(AiCleanResponseParser.IsSafeIdentifier("rule\u0001id", 96));
        Assert.False(AiCleanResponseParser.IsSafeIdentifier(new string('a', 97), 96));
        Assert.False(AiCleanResponseParser.IsSafeIdentifier("", 96));
    }

    [Theory]
    [InlineData("../evil")]
    [InlineData("rule/123")]
    [InlineData("rule\\123")]
    [InlineData("rule 123")]
    [InlineData("rule:123")]
    [InlineData("rule\u0001id")]
    public void Parser_RejectsUnsafePriorityScopeIdentifiers(string badScopeId)
    {
        string raw = "{\"headline\":\"Ready\",\"narration\":\"Review the scopes.\",\"priorities\":[{\"scopeId\":" +
                     JsonSerializer.Serialize(badScopeId) +
                     ",\"rank\":1,\"reason\":\"Reasonable\"}]}";

        Assert.False(AiCleanResponseParser.TryParseNarration(raw, new[] { badScopeId }, out _, out _));
    }

    [Fact]
    public void Parser_RejectsOverlongText()
    {
        string longText = new('a', 400);
        string raw = "{\"headline\":\"Ready\",\"narration\":\"" + longText + "\",\"priorities\":[]}";

        Assert.False(AiCleanResponseParser.TryParseNarration(
            raw, new[] { "UserTemp" }, out _, out _));

        string longGreeting = "{\"greeting\":\"" + new string('b', 200) + "\"}";
        Assert.False(AiCleanResponseParser.TryParseGreeting(longGreeting, out _, out _));
    }

    [Fact]
    public void Parser_Greeting_AcceptOnlySingleAllowlistedTextField()
    {
        Assert.True(AiCleanResponseParser.TryParseGreeting(
            "{\"greeting\":\"Welcome. Let us review your drive together.\"}",
            out string greeting,
            out string error));
        Assert.Equal("Welcome. Let us review your drive together.", greeting);
        Assert.Equal(string.Empty, error);

        Assert.False(AiCleanResponseParser.TryParseGreeting("{\"greeting\":\"Hi\",\"extra\":\"x\"}", out _, out _));
        Assert.False(AiCleanResponseParser.TryParseGreeting("{\"greeting\":\"Ready 3\"}", out _, out _));
        Assert.False(AiCleanResponseParser.TryParseGreeting("{\"greeting\":\"C:\\\\Temp\"}", out _, out _));
    }

    // -----------------------------------------------------------------
    // Plan confirmation and validation
    // -----------------------------------------------------------------

    [Fact]
    public async Task ConfirmPlan_RequiresNonEmptyAllowlistedDistinctScopes()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        CreateOldTempFile(_sandboxDir, "confirm_old.tmp");
        (AiCleanService service, AiCleanScanResult scan, _) = await ScanSandboxAsync(ct);

        Assert.False(service.ConfirmPlan(scan, null).IsValid);
        Assert.False(service.ConfirmPlan(scan, Array.Empty<string>()).IsValid);
        Assert.False(service.ConfirmPlan(scan, new[] { "UnknownScope" }).IsValid);
        Assert.False(service.ConfirmPlan(scan, new[] { "SandboxTest", "SandboxTest" }).IsValid);
        Assert.False(service.ConfirmPlan(scan, new[] { "SandboxTest", " " }).IsValid);

        AiCleanPlanValidationResult valid = service.ConfirmPlan(scan, new[] { "SandboxTest" });
        Assert.True(valid.IsValid);
        Assert.NotNull(valid.Plan);
        Assert.Equal(_volumeRoot, valid.Plan!.VolumeRoot);
        Assert.True(valid.Plan.SafetyShieldEnabled);
        Assert.Single(valid.Plan.Scopes);
        Assert.All(valid.Plan.AllowedRoots, dir => Assert.True(VolumeScopeFilter.IsPathOnVolume(dir, _volumeRoot)));
        Assert.True(service.ValidateConfirmedPlan(valid.Plan, out string error), error);
    }

    [Fact]
    public async Task ConfirmPlan_SubsetSelection_LimitsAllowedRootsAndSelectedTotals()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string secondDir = Path.Combine(_sandboxDir, "second");
        Directory.CreateDirectory(secondDir);
        CreateOldTempFile(_sandboxDir, "first_old.tmp", "first scope payload");
        CreateOldTempFile(secondDir, "second_old.tmp", "second scope payload which is longer");

        var first = SandboxTarget(_sandboxDir, "FirstScope", "First Scope");
        var second = SandboxTarget(secondDir, "SecondScope", "Second Scope");
        AiCleanService service = CreateService(new[] { first, second });
        AiCleanScanResult scan = await service.ScanAsync(_volumeRoot, null, ct);
        Assert.Equal(2, scan.Scopes.Count);

        AiCleanPlanValidationResult result = service.ConfirmPlan(scan, new[] { "SecondScope" });

        Assert.True(result.IsValid);
        AiCleanConfirmedPlan plan = result.Plan!;
        AiCleanScanScope only = Assert.Single(plan.Scopes);
        Assert.Equal("SecondScope", only.ScopeId);
        Assert.Equal(only.EligibleBytes, plan.SelectedEligibleBytes);
        Assert.All(plan.AllowedRoots, dir => Assert.StartsWith(secondDir, dir, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ConfirmPlan_RejectsScanContainingOutOfVolumeOrOutOfScopeAction()
    {
        var outOfVolumeTarget = SandboxTarget(_sandboxDir, "ForgedOutside");
        outOfVolumeTarget.ResolvedDirectoriesOverride = new List<string> { Path.Combine(_otherDriveRoot, "evil") };
        var outOfVolumePlan = new CleanupPlan { ScopeId = "ForgedOutside", ScopeName = "Forged", Actions = new List<PlannedFileAction>() };
        var outOfVolumeScan = new AiCleanScanResult
        {
            VolumeRoot = _volumeRoot,
            SafetyShieldEnabled = true,
            Scopes = new[]
            {
                new AiCleanScanScope { Target = outOfVolumeTarget, Plan = outOfVolumePlan }
            }
        };
        AiCleanService service = CreateService(Array.Empty<TargetFolderInfo>());

        AiCleanPlanValidationResult outsideResult = service.ConfirmPlan(outOfVolumeScan, new[] { "ForgedOutside" });
        Assert.False(outsideResult.IsValid);
        Assert.Contains("outside", outsideResult.Error, StringComparison.OrdinalIgnoreCase);

        string canonicalDir = PathSecurity.NormalizeCanonicalPath(_sandboxDir);
        var actionTarget = SandboxTarget(_sandboxDir, "ForgedAction");
        actionTarget.ResolvedDirectoriesOverride = new List<string> { canonicalDir };
        var actionPlan = new CleanupPlan
        {
            ScopeId = "ForgedAction",
            ScopeName = "Forged Action",
            Actions = new List<PlannedFileAction>
            {
                new()
                {
                    FilePath = Path.Combine(_otherDriveRoot, "outside.tmp"),
                    FileName = "outside.tmp",
                    SizeBytes = 10,
                    Action = IntendedCleanupAction.DeletePermanently,
                    SafetyTier = SafetyRiskTier.Safe
                }
            }
        };
        var actionScan = new AiCleanScanResult
        {
            VolumeRoot = _volumeRoot,
            SafetyShieldEnabled = true,
            Scopes = new[]
            {
                new AiCleanScanScope { Target = actionTarget, Plan = actionPlan }
            }
        };

        AiCleanPlanValidationResult actionResult = service.ConfirmPlan(actionScan, new[] { "ForgedAction" });
        Assert.False(actionResult.IsValid);
        Assert.Contains("outside", actionResult.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ExecuteAsync_RejectsTamperedPlanAndLeavesFileUntouched()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string oldFile = CreateOldTempFile(_sandboxDir, "tamper_old.tmp");
        (AiCleanService service, AiCleanScanResult scan, _) = await ScanSandboxAsync(ct);
        AiCleanPlanValidationResult valid = service.ConfirmPlan(scan, new[] { "SandboxTest" });
        Assert.True(valid.IsValid);
        AiCleanConfirmedPlan original = valid.Plan!;

        var tampered = new AiCleanConfirmedPlan(
            original.VolumeRoot,
            original.Drive,
            original.ConfirmedUtc,
            original.Scopes,
            original.AllowedRoots,
            "0000000000000000000000000000000000000000000000000000000000000000",
            original.SafetyShieldEnabled,
            original.SendToRecycleBin,
            original.Narration,
            original.ScannedDiscoveredBytes,
            original.ScannedDiscoveredCount,
            original.ScannedEligibleBytes,
            original.ScannedEligibleCount,
            original.ScannedProtectedBytes,
            original.ScannedReviewRequiredBytes,
            original.ScannedUnknownBytes);

        Assert.False(service.ValidateConfirmedPlan(tampered, out string tamperError));
        Assert.Contains("fingerprint", tamperError, StringComparison.OrdinalIgnoreCase);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ExecuteAsync(tampered, null, ct));
        Assert.True(File.Exists(oldFile));
        Assert.False(AiCleanService.IsRunning);

        string canonicalDir = PathSecurity.NormalizeCanonicalPath(_sandboxDir);
        var forgedTarget = SandboxTarget(_sandboxDir, "ForgedDir");
        forgedTarget.ResolvedDirectoriesOverride = new List<string> { canonicalDir, Path.Combine(_otherDriveRoot, "escape") };
        var forgedScope = new AiCleanScanScope
        {
            Target = forgedTarget,
            Plan = new CleanupPlan { ScopeId = "ForgedDir", ScopeName = "Forged", Actions = new List<PlannedFileAction>() }
        };
        var forgedPlan = new AiCleanConfirmedPlan(
            _volumeRoot,
            original.Drive,
            original.ConfirmedUtc,
            new[] { forgedScope },
            new[] { canonicalDir, Path.Combine(_otherDriveRoot, "escape") },
            original.Fingerprint,
            true,
            original.SendToRecycleBin,
            null,
            0,
            0,
            0,
            0,
            0,
            0,
            0);

        Assert.False(service.ValidateConfirmedPlan(forgedPlan, out _));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ExecuteAsync(forgedPlan, null, ct));
        Assert.True(File.Exists(oldFile));
        Assert.False(AiCleanService.IsRunning);
    }

    // -----------------------------------------------------------------
    // Execution and truthful report
    // -----------------------------------------------------------------

    [Fact]
    public async Task ExecuteAsync_UsesExistingPipelineAndPersistsTruthfulReportWithoutPaths()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        bool originalRecycle = SettingsService.Current.SendToRecycleBin;
        SettingsService.Update(s => s.SendToRecycleBin = false);
        try
        {
            string oldFile = CreateOldTempFile(_sandboxDir, "stale_cache.tmp");
            string recentFile = CreateRecentTempFile(_sandboxDir, "recent_active.tmp");
            string protectedFile = CreateProtectedFile(_sandboxDir);
            long oldSize = new FileInfo(oldFile).Length;

            (AiCleanService service, AiCleanScanResult scan, _) = await ScanSandboxAsync(ct, OfflineSettings(sendToRecycleBin: false));
            AiCleanPlanValidationResult confirmation = service.ConfirmPlan(scan, new[] { "SandboxTest" });
            Assert.True(confirmation.IsValid);
            AiCleanConfirmedPlan plan = confirmation.Plan!;

            AiCleanReport report = await service.ExecuteAsync(plan, null, ct);

            Assert.False(File.Exists(oldFile), "Old temp file should be permanently deleted by the existing pipeline.");
            Assert.True(File.Exists(recentFile), "Recent file must be preserved by the 24h shield.");
            Assert.True(File.Exists(protectedFile), "Protected file must never be deleted.");

            Assert.Equal(AiCleanReportStatus.Completed, report.Status);
            Assert.False(report.WasCancelled);
            Assert.Null(report.ErrorMessage);
            Assert.True(report.SafetyShieldEnabled);
            Assert.Equal(oldSize, report.VerifiedReclaimedBytes);
            Assert.Equal(0, report.RecycledBytes);
            Assert.Equal(1, report.FilesDeleted);
            Assert.Equal(1, report.TotalFilesRecentShielded);
            Assert.Equal(1, report.TotalFilesPolicyProtected);
            Assert.Equal(0, report.FilesFailed);
            Assert.Equal(AiCleanProvenance.Local, report.AiProvenance);

            Assert.True(report.VolumeFreeSpaceBeforeBytes.HasValue);
            Assert.True(report.VolumeFreeSpaceAfterBytes.HasValue);
            Assert.Equal(
                report.VolumeFreeSpaceAfterBytes.Value - report.VolumeFreeSpaceBeforeBytes.Value,
                report.VolumeFreeSpaceDeltaBytes!.Value);
            Assert.Null(report.VolumeFreeSpaceError);

            AiCleanScopeOutcome outcome = Assert.Single(report.Scopes);
            Assert.Equal("SandboxTest", outcome.ScopeId);
            Assert.True(outcome.Attempted);
            Assert.True(outcome.Completed);
            Assert.Equal(oldSize, outcome.VerifiedReclaimedBytes);
            Assert.True(outcome.FilesRecentShielded >= 1);
            Assert.True(outcome.FilesPolicyProtected >= 1);
            Assert.DoesNotContain(_sandboxDir, outcome.StatusMessage, StringComparison.OrdinalIgnoreCase);

            Assert.Null(report.PersistenceError);
            Assert.True(File.Exists(report.PersistedPath));
            string json = File.ReadAllText(report.PersistedPath!);
            using (JsonDocument document = JsonDocument.Parse(json))
            {
                Assert.Equal(JsonValueKind.Object, document.RootElement.ValueKind);
            }

            Assert.DoesNotContain(_sandboxDir, json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("stale_cache.tmp", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("recent_active.tmp", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("id_rsa", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("PersistedPath", json, StringComparison.OrdinalIgnoreCase);

            string[] storedReports = Directory.GetFiles(_reportsDir);
            Assert.Single(storedReports);
            Assert.Empty(Directory.GetFiles(_reportsDir, "*.tmp-*"));

            string auditText = AiCleanReportBuilder.BuildAuditText(report);
            Assert.Contains("AI CLEAN REPORT SUMMARY", auditText, StringComparison.Ordinal);
            Assert.Contains("Verified Reclaimed", auditText, StringComparison.Ordinal);
            Assert.Contains("Moved to Recycle Bin", auditText, StringComparison.Ordinal);
            Assert.Contains("DELTEMPO SYSTEM PURGE & AUDIT REPORT", auditText, StringComparison.Ordinal);
        }
        finally
        {
            SettingsService.Update(s => s.SendToRecycleBin = originalRecycle);
        }
    }

    [Fact]
    public void CleanupPlanner_AllowedFilePaths_ExcludesUnconfirmedFiles()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string allowed = CreateOldTempFile(_sandboxDir, "confirmed_old.tmp");
        string unconfirmed = CreateOldTempFile(_sandboxDir, "unconfirmed_old.tmp");
        var allowedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            PathSecurity.NormalizeCanonicalPath(allowed)
        };

        CleanupPlan plan = CleanupPlanner.CreatePlan(
            "AllowlistScope", "Allowlist", new[] { _sandboxDir }, "Temp",
            apply24HourShield: true,
            sendToRecycleBin: false,
            ct: ct,
            volumeRoot: _volumeRoot,
            allowedFilePaths: allowedSet);

        Assert.Single(plan.Actions);
        Assert.Equal(PathSecurity.NormalizeCanonicalPath(allowed), plan.Actions[0].FilePath, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(plan.Actions, a => a.FilePath.EndsWith("unconfirmed_old.tmp", StringComparison.OrdinalIgnoreCase));
        Assert.True(File.Exists(unconfirmed));
    }

    [Fact]
    public async Task ExecuteAsync_UsesConfirmedRecycleModeAndPinnedActions()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        bool originalRecycle = SettingsService.Current.SendToRecycleBin;
        SettingsService.Update(s => s.SendToRecycleBin = false);
        try
        {
            string oldFile = CreateOldTempFile(_sandboxDir, "confirmed_recycle.tmp");
            long oldSize = new FileInfo(oldFile).Length;
            (AiCleanService service, AiCleanScanResult scan, _) =
                await ScanSandboxAsync(ct, OfflineSettings(sendToRecycleBin: true));
            AiCleanPlanValidationResult confirmation = service.ConfirmPlan(scan, new[] { "SandboxTest" });
            Assert.True(confirmation.IsValid);
            AiCleanConfirmedPlan plan = confirmation.Plan!;
            Assert.True(plan.SendToRecycleBin);

            string addedAfterConfirm = CreateOldTempFile(_sandboxDir, "added_after_confirm.tmp");
            AiCleanReport report = await service.ExecuteAsync(plan, null, ct);

            Assert.False(File.Exists(oldFile), "Confirmed old file should have been recycled.");
            Assert.True(File.Exists(addedAfterConfirm), "A file added after confirmation must not be touched.");
            Assert.True(report.SendToRecycleBin);
            Assert.Equal(oldSize, report.RecycledBytes);
            Assert.Equal(1, report.FilesRecycled);
            Assert.Equal(0, report.VerifiedReclaimedBytes);
            Assert.Equal(0, report.FilesDeleted);
            Assert.Equal(AiCleanReportStatus.Completed, report.Status);
            Assert.Null(report.PersistenceError);
            Assert.True(File.Exists(report.PersistedPath));
            string json = File.ReadAllText(report.PersistedPath!);
            Assert.Contains("\"SendToRecycleBin\": true", json, StringComparison.Ordinal);
            Assert.Contains("\"Status\": \"Completed\"", json, StringComparison.Ordinal);
            Assert.DoesNotContain(_sandboxDir, json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("confirmed_recycle.tmp", json, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            SettingsService.Update(s => s.SendToRecycleBin = originalRecycle);
        }
    }

    [Fact]
    public async Task ExecuteAsync_FingerprintCoversPerActionMetadata()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        CreateOldTempFile(_sandboxDir, "fingerprint_old.tmp");
        (AiCleanService service, AiCleanScanResult scan, _) = await ScanSandboxAsync(ct);
        AiCleanConfirmedPlan plan = service.ConfirmPlan(scan, new[] { "SandboxTest" }).Plan!;
        Assert.True(service.ValidateConfirmedPlan(plan, out _));

        PlannedFileAction action = Assert.Single(plan.Scopes[0].Plan.Actions);
        action.SizeBytes += 1;
        Assert.False(service.ValidateConfirmedPlan(plan, out string error));
        Assert.Contains("fingerprint", error, StringComparison.OrdinalIgnoreCase);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ExecuteAsync(plan, null, ct));
    }

    [Fact]
    public async Task ExecuteAsync_WithCancelledToken_PersistsCancelledReportAndDeletesNothing()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string oldFile = CreateOldTempFile(_sandboxDir, "cancel_old.tmp");
        (AiCleanService service, AiCleanScanResult scan, _) = await ScanSandboxAsync(ct);
        AiCleanConfirmedPlan plan = service.ConfirmPlan(scan, new[] { "SandboxTest" }).Plan!;

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        AiCleanReport report = await service.ExecuteAsync(plan, null, cts.Token);

        Assert.True(File.Exists(oldFile));
        Assert.Equal(AiCleanReportStatus.Cancelled, report.Status);
        Assert.True(report.WasCancelled);
        Assert.Equal(0, report.VerifiedReclaimedBytes);
        Assert.Equal(0, report.FilesDeleted);
        AiCleanScopeOutcome outcome = Assert.Single(report.Scopes);
        Assert.False(outcome.Attempted);
        Assert.False(outcome.Completed);
        Assert.Equal(AiCleanScopeStatus.NotStarted, outcome.Status);
        Assert.Equal(LocalizationService.Get("AiCleanScopeStatusNotStarted"), outcome.StatusMessage);
        Assert.Null(report.PersistenceError);
        Assert.True(File.Exists(report.PersistedPath));
        Assert.Contains("\"Status\": \"Cancelled\"", File.ReadAllText(report.PersistedPath!), StringComparison.Ordinal);
        Assert.False(AiCleanService.IsRunning);
    }

    [Fact]
    public async Task ExecuteAsync_ReportStoreFailure_IsSurfacedOnReturnedReport()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using var storeRoot = new TempFileDisposable();
        string storeFilePath = Path.Combine(storeRoot.Directory, "existing-file");
        File.WriteAllText(storeFilePath, "not a directory");
        var failingStore = new AiCleanReportStore(storeFilePath);

        CreateOldTempFile(_sandboxDir, "store_fail_old.tmp");
        (AiCleanService service, AiCleanScanResult scan, _) = await ScanSandboxAsync(ct, store: failingStore);
        AiCleanConfirmedPlan plan = service.ConfirmPlan(scan, new[] { "SandboxTest" }).Plan!;

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        AiCleanReport report = await service.ExecuteAsync(plan, null, cts.Token);

        Assert.Equal(AiCleanReportStatus.Cancelled, report.Status);
        Assert.Null(report.PersistedPath);
        Assert.False(string.IsNullOrWhiteSpace(report.PersistenceError));
    }

    [Fact]
    public async Task ExecuteAsync_SuccessfulRunWithFailingReportStore_SurfacesPersistenceError()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using var storeRoot = new TempFileDisposable();
        string storeFilePath = Path.Combine(storeRoot.Directory, "existing-file");
        File.WriteAllText(storeFilePath, "not a directory");
        var failingStore = new AiCleanReportStore(storeFilePath);

        CreateOldTempFile(_sandboxDir, "store_fail_success.tmp");
        (AiCleanService service, AiCleanScanResult scan, _) = await ScanSandboxAsync(ct, store: failingStore);
        service.ScopeExecutor = (executable, _, _, _, _) =>
        {
            executable.LastTransactionResult = new CleanupTransactionResult
            {
                ScopeId = executable.Id,
                ScopeName = executable.Name,
                DeletedCount = 1,
                DeletedBytes = 10
            };
            executable.StatusMessage = "Completed";
            return Task.CompletedTask;
        };
        AiCleanConfirmedPlan plan = service.ConfirmPlan(scan, new[] { "SandboxTest" }).Plan!;

        AiCleanReport report = await service.ExecuteAsync(plan, null, ct);

        Assert.Equal(AiCleanReportStatus.Completed, report.Status);
        Assert.Equal(0, report.FilesFailed);
        Assert.Null(report.PersistedPath);
        Assert.False(string.IsNullOrWhiteSpace(report.PersistenceError));
        Assert.False(AiCleanService.IsRunning);
    }

    [Fact]
    public async Task ExecuteAsync_UnavailableFreeSpaceProbe_ReportsErrorWithoutThrowing()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        CreateOldTempFile(_sandboxDir, "freespace_unknown.tmp");
        var service = CreateService(
            new[] { SandboxTarget(_sandboxDir) },
            freeSpaceProbe: _ => null);
        AiCleanScanResult scan = await service.ScanAsync(_volumeRoot, null, ct);
        service.ScopeExecutor = (executable, _, _, _, _) =>
        {
            executable.LastTransactionResult = new CleanupTransactionResult
            {
                ScopeId = executable.Id,
                ScopeName = executable.Name,
                DeletedCount = 1,
                DeletedBytes = 10
            };
            executable.StatusMessage = "Completed";
            return Task.CompletedTask;
        };
        AiCleanConfirmedPlan plan = service.ConfirmPlan(scan, new[] { "SandboxTest" }).Plan!;

        AiCleanReport report = await service.ExecuteAsync(plan, null, ct);

        Assert.Equal(AiCleanReportStatus.Completed, report.Status);
        Assert.Null(report.VolumeFreeSpaceBeforeBytes);
        Assert.Null(report.VolumeFreeSpaceAfterBytes);
        Assert.Null(report.VolumeFreeSpaceDeltaBytes);
        Assert.False(string.IsNullOrWhiteSpace(report.VolumeFreeSpaceError));
        Assert.Null(report.PersistenceError);
        Assert.True(File.Exists(report.PersistedPath));
    }

    [Fact]
    public async Task ExecuteAsync_SettingsDriftBetweenConfirmAndExecute_ThrowsAndLeavesFileUntouched()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string oldFile = CreateOldTempFile(_sandboxDir, "drift_old.tmp");
        AiCleanAiSettings current = OfflineSettings(sendToRecycleBin: false);
        var service = CreateService(
            new[] { SandboxTarget(_sandboxDir) },
            settings: () => current);
        AiCleanScanResult scan = await service.ScanAsync(_volumeRoot, null, ct);
        AiCleanConfirmedPlan plan = service.ConfirmPlan(scan, new[] { "SandboxTest" }).Plan!;
        Assert.False(plan.SendToRecycleBin);

        // Toggling the recycle-bin setting after confirmation must fail closed before
        // any mutation and release the shared guard.
        current = OfflineSettings(sendToRecycleBin: true);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ExecuteAsync(plan, null, ct));

        Assert.True(File.Exists(oldFile));
        Assert.False(AiCleanService.IsRunning);
    }

    [Fact]
    public async Task ExecuteAsync_PerScopeFailure_ReportsFailedPersistsReportAndReleasesGuard()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        CreateOldTempFile(_sandboxDir, "failure_old.tmp");
        (AiCleanService service, AiCleanScanResult scan, _) = await ScanSandboxAsync(ct);
        service.ScopeExecutor = (_, _, _, _, _) =>
            throw new InvalidOperationException($"Simulated failure at {_sandboxDir}");
        AiCleanConfirmedPlan plan = service.ConfirmPlan(scan, new[] { "SandboxTest" }).Plan!;

        AiCleanReport report = await service.ExecuteAsync(plan, null, ct);

        Assert.Equal(AiCleanReportStatus.Failed, report.Status);
        Assert.False(report.WasCancelled);
        Assert.NotNull(report.ErrorMessage);
        Assert.Contains("SandboxTest", report.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("InvalidOperationException", report.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("[redacted]", report.ErrorMessage, StringComparison.Ordinal);
        Assert.DoesNotContain(_sandboxDir, report.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("failure_old.tmp", report.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(report.ErrorMessage, Assert.Single(report.Scopes).ErrorMessage);
        Assert.Null(report.PersistenceError);
        Assert.True(File.Exists(report.PersistedPath));
        string json = File.ReadAllText(report.PersistedPath!);
        Assert.Contains("\"Status\": \"Failed\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain(_sandboxDir, json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("failure_old.tmp", json, StringComparison.OrdinalIgnoreCase);
        Assert.False(AiCleanService.IsRunning);
    }

    [Fact]
    public async Task ExecuteAsync_FilesFailed_ReportsCompletedWithWarnings()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        CreateOldTempFile(_sandboxDir, "warning_old.tmp");
        (AiCleanService service, AiCleanScanResult scan, _) = await ScanSandboxAsync(ct);
        service.ScopeExecutor = (executable, _, _, _, _) =>
        {
            executable.LastTransactionResult = new CleanupTransactionResult
            {
                ScopeId = executable.Id,
                ScopeName = executable.Name,
                FailedCount = 1,
                FailedBytes = 10
            };
            executable.StatusMessage = "Completed with warnings";
            return Task.CompletedTask;
        };
        AiCleanConfirmedPlan plan = service.ConfirmPlan(scan, new[] { "SandboxTest" }).Plan!;

        AiCleanReport report = await service.ExecuteAsync(plan, null, ct);

        Assert.Equal(AiCleanReportStatus.CompletedWithWarnings, report.Status);
        Assert.Null(report.ErrorMessage);
        Assert.Equal(1, report.FilesFailed);
        Assert.Equal(0, report.FilesDeleted);
        Assert.Null(report.PersistenceError);
        Assert.True(File.Exists(report.PersistedPath));
        Assert.Contains(
            "\"Status\": \"CompletedWithWarnings\"",
            File.ReadAllText(report.PersistedPath!),
            StringComparison.Ordinal);
        AiCleanScopeOutcome outcome = Assert.Single(report.Scopes);
        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.FilesFailed);
        Assert.False(AiCleanService.IsRunning);
    }

    private sealed class TempFileDisposable : IDisposable
    {
        public string Directory { get; } = Path.Combine(
            Path.GetTempPath(),
            "Deltempo_AiCleanStore_" + Guid.NewGuid().ToString("N"));

        public TempFileDisposable()
        {
            System.IO.Directory.CreateDirectory(Directory);
        }

        public void Dispose()
        {
            TryDelete(Directory);
        }
    }

    [Fact]
    public void ReportBuilder_KeepsVerifiedReclaimRecycledBytesAndFreeDeltaSeparate()
    {
        var report = new AiCleanReport
        {
            VolumeRoot = "C:\\",
            DriveDisplayName = "C: - Test",
            Status = AiCleanReportStatus.CompletedWithWarnings,
            SafetyShieldEnabled = true,
            VerifiedReclaimedBytes = 1024,
            RecycledBytes = 8192,
            FilesDeleted = 1,
            FilesRecycled = 2,
            VolumeFreeSpaceBeforeBytes = 10000,
            VolumeFreeSpaceAfterBytes = 15000,
            VolumeFreeSpaceDeltaBytes = 5000,
            ElapsedMilliseconds = 1500,
            Scopes = new List<AiCleanScopeOutcome>
            {
                new()
                {
                    ScopeId = "UserTemp",
                    Name = "User Temp",
                    Category = "User Cache",
                    Attempted = true,
                    Completed = true,
                    StatusMessage = "Reclaimed"
                }
            }
        };

        string audit = AiCleanReportBuilder.BuildAuditText(report);

        Assert.Contains("Verified Reclaimed", audit, StringComparison.Ordinal);
        Assert.Contains("not counted as freed", audit, StringComparison.Ordinal);
        Assert.Contains("may include unrelated system activity", audit, StringComparison.Ordinal);
        Assert.Contains("1,024 bytes", audit, StringComparison.Ordinal);
        Assert.Contains("8,192 bytes", audit, StringComparison.Ordinal);
    }

    // -----------------------------------------------------------------
    // Concurrency guard
    // -----------------------------------------------------------------

    [Fact]
    public async Task ScanAsync_RejectsConcurrentRunAndReleasesGuardAfterCompletion()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new AiCleanService(
            driveProvider: () =>
            {
                entered.TrySetResult();
                release.Task.GetAwaiter().GetResult();
                return new[] { DriveFor(_volumeRoot) };
            },
            targetProvider: () => Array.Empty<TargetFolderInfo>(),
            settingsProvider: () => OfflineSettings(),
            aiClient: new FakeCompletionClient(),
            reportStore: new AiCleanReportStore(_reportsDir),
            externalBusyPredicate: () => false);

        Task<AiCleanScanResult> first = Task.Run(() => service.ScanAsync(_volumeRoot, null, ct), ct);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
        try
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ScanAsync(_volumeRoot, null, ct));
            Assert.True(AiCleanService.IsRunning);
        }
        finally
        {
            release.TrySetResult();
        }

        AiCleanScanResult scan = await first;
        Assert.Empty(scan.Scopes);
        Assert.False(AiCleanService.IsRunning);
    }

    [Fact]
    public async Task ExternalBusyAndFailure_BlockAndReleaseGuard()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        bool busy = true;
        var drives = new List<AiCleanDriveInfo> { DriveFor(_volumeRoot) };
        var service = new AiCleanService(
            driveProvider: () => drives.ToList(),
            targetProvider: () => Array.Empty<TargetFolderInfo>(),
            settingsProvider: () => OfflineSettings(),
            aiClient: new FakeCompletionClient(),
            reportStore: new AiCleanReportStore(_reportsDir),
            externalBusyPredicate: () => busy);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ScanAsync(_volumeRoot, null, ct));
        Assert.False(AiCleanService.IsRunning);

        busy = false;
        drives.Clear();
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ScanAsync(_volumeRoot, null, ct));
        Assert.False(AiCleanService.IsRunning);

        drives.Add(DriveFor(_volumeRoot));
        AiCleanScanResult scan = await service.ScanAsync(_volumeRoot, null, ct);
        Assert.NotNull(scan);
        Assert.False(AiCleanService.IsRunning);
    }

    [Fact]
    public async Task NarrationAndGreeting_WhenAutoCleanHoldsCoordinator_SkipProviderAndReturnLocalFallback()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var client = new FakeCompletionClient();
        (AiCleanService service, AiCleanScanResult scan, _) =
            await ScanSandboxAsync(ct, settings: OnlineSettings(), client: client);
        Assert.Equal(0, client.Calls);

        Assert.True(CleanupRunCoordinator.TryEnter(CleanupRunKind.AutoClean, out CleanupRunLease autoLease));
        using (autoLease)
        {
            AiCleanNarration narration = await service.RequestNarrationAsync(scan, ct);
            Assert.Equal(AiCleanProvenance.Local, narration.Provenance);
            Assert.Equal(AiCleanFallbackReason.CleanupRunning, narration.FallbackReason);
            Assert.Equal(0, client.Calls);
            Assert.Same(narration, scan.Narration);

            AiCleanGreeting greeting = await service.GenerateGreetingAsync(
                new AiCleanGreetingContext(string.Empty, string.Empty, HasDrive: false), ct);
            Assert.Equal(AiCleanProvenance.Local, greeting.Provenance);
            Assert.Equal(AiCleanFallbackReason.CleanupRunning, greeting.FallbackReason);
            Assert.Equal(0, client.Calls);

            // An AI Clean scan cannot enter while AutoClean owns the shared coordinator slot.
            InvalidOperationException scanError = await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.ScanAsync(_volumeRoot, null, ct));
            Assert.Contains("Another cleanup operation", scanError.Message, StringComparison.Ordinal);
            Assert.False(AiCleanService.IsRunning);
        }

        // Once the sweep releases the slot the interactive path reaches the provider again.
        AiCleanNarration after = await service.RequestNarrationAsync(scan, ct);
        Assert.Equal(1, client.Calls);
        Assert.Equal(AiCleanFallbackReason.MalformedResponse, after.FallbackReason);
        Assert.False(AiCleanService.IsRunning);
    }

    // -----------------------------------------------------------------
    // Settings + localization seams
    // -----------------------------------------------------------------

    [Fact]
    public void AppSettings_AiCleanConsent_DefaultsOffAndRoundTrips()
    {
        var defaults = new AppSettings();
        Assert.False(defaults.AiCleanConsentGranted);

        var settings = new AppSettings { AiCleanConsentGranted = true };
        Assert.True(settings.AiCleanConsentGranted);

        AppSettings? emptyFile = JsonSerializer.Deserialize<AppSettings>("{}");
        Assert.NotNull(emptyFile);
        Assert.False(emptyFile!.AiCleanConsentGranted);
    }

    [Fact]
    public void SettingsService_AiCleanConsent_RoundTripsThroughHermeticStore()
    {
        string activePath = SettingsService.ActiveSettingsFilePath;
        Assert.StartsWith(Path.GetTempPath(), activePath, StringComparison.OrdinalIgnoreCase);
        bool original = SettingsService.Current.AiCleanConsentGranted;
        try
        {
            SettingsService.Update(s => s.AiCleanConsentGranted = false);
            SettingsService.LoadSettings();
            Assert.False(SettingsService.Current.AiCleanConsentGranted);

            SettingsService.Update(s => s.AiCleanConsentGranted = true);
            string json = File.ReadAllText(activePath);
            Assert.Contains("\"AiCleanConsentGranted\": true", json, StringComparison.Ordinal);

            SettingsService.LoadSettings();
            Assert.True(SettingsService.Current.AiCleanConsentGranted);
        }
        finally
        {
            SettingsService.Update(s => s.AiCleanConsentGranted = original);
            SettingsService.LoadSettings();
        }
    }

    [Fact]
    public void AiCleanAiSettings_FromSettings_MapsGatesAndRequiresConsent()
    {
        var app = new AppSettings
        {
            EnableOnlineAiSafety = true,
            AiCleanConsentGranted = false,
            AiProvider = "Gemini",
            AiModelName = "gemini-2.5-flash",
            AiOllamaEndpoint = "http://localhost:11434",
            SendToRecycleBin = true
        };
        app.SetAiApiKey("Gemini", "gemini-key");

        AiCleanAiSettings mapped = AiCleanAiSettings.FromSettings(app);
        Assert.True(mapped.Enabled);
        Assert.False(mapped.ConsentGranted);
        Assert.Equal("Gemini", mapped.Provider);
        Assert.Equal("gemini-2.5-flash", mapped.ModelName);
        Assert.Equal("gemini-key", mapped.ApiKey);
        Assert.Equal("http://localhost:11434", mapped.OllamaEndpoint);
        Assert.True(mapped.SendToRecycleBin);

        Assert.Equal(AiCleanAiAvailability.ConsentRequired, mapped.GetAvailability(out _));

        app.AiCleanConsentGranted = true;
        AiCleanAiSettings consented = AiCleanAiSettings.FromSettings(app);
        Assert.True(consented.ConsentGranted);
        Assert.Equal(AiCleanAiAvailability.Available, consented.GetAvailability(out string explanation));
        Assert.True(string.IsNullOrEmpty(explanation));

        app.EnableOnlineAiSafety = false;
        Assert.Equal(AiCleanAiAvailability.Disabled, AiCleanAiSettings.FromSettings(app).GetAvailability(out _));

        app.EnableOnlineAiSafety = true;
        app.AiProvider = "BuiltIn";
        Assert.Equal(AiCleanAiAvailability.BuiltInProvider, AiCleanAiSettings.FromSettings(app).GetAvailability(out _));

        app.AiProvider = "Gemini";
        app.SetAiApiKey("Gemini", string.Empty);
        Assert.Equal(AiCleanAiAvailability.InvalidSettings, AiCleanAiSettings.FromSettings(app).GetAvailability(out _));
    }

    [Fact]
    public void AiCleanLocalizationKeys_ResolveFromEnglishDictionary()
    {
        string[] keys =
        {
            "AiCleanWelcomeGreeting",
            "AiCleanLocalHeadline",
            "AiCleanLocalNarration",
            "AiCleanLocalNarrationNoScopes",
            "AiCleanLocalPriorityReason",
            "AiCleanSkipSpecial",
            "AiCleanSkipUnshielded",
            "AiCleanSkipAdmin",
            "AiCleanSkipNoLocations",
            "AiCleanSkipOffVolume"
        };

        foreach (string key in keys)
        {
            Assert.True(LocalizationService.ContainsKey(key), $"Missing localization key '{key}'.");
            Assert.False(string.IsNullOrWhiteSpace(LocalizationService.Get(key)));
        }
    }

    [Fact]
    public async Task Prompts_RequestCurrentUiLanguage_ForNarrationAndGreetingWithoutLeakingData()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string originalLanguage = LocalizationService.CurrentLanguage;
        try
        {
            LocalizationService.CurrentLanguage = "fr";
            string oldFile = CreateOldTempFile(_sandboxDir, "secret_filename_language.tmp");
            string fileName = Path.GetFileName(oldFile);
            AiChatRequest? narrationRequest = null;
            AiChatRequest? greetingRequest = null;
            var client = new FakeCompletionClient
            {
                Handler = (request, _) =>
                {
                    if (request.SystemPrompt == AiCleanPromptBuilder.GreetingSystemPrompt)
                    {
                        greetingRequest = request;
                        return Task.FromResult("{\"greeting\":\"Bonjour.\"}");
                    }

                    narrationRequest = request;
                    return Task.FromResult(
                        "{\"headline\":\"Prêt\",\"narration\":\"Examinez les portées.\",\"priorities\":[{\"scopeId\":\"SandboxTest\",\"rank\":1,\"reason\":\"Zone la plus grande\"}]}");
                }
            };

            (AiCleanService service, AiCleanScanResult scan, _) =
                await ScanSandboxAsync(ct, OnlineSettings(), client);
            await service.RequestNarrationAsync(scan, ct);
            await service.GenerateGreetingAsync(
                new AiCleanGreetingContext(string.Empty, string.Empty, HasDrive: false), ct);

            Assert.NotNull(narrationRequest);
            Assert.NotNull(greetingRequest);
            foreach (AiChatRequest request in new[] { narrationRequest!, greetingRequest! })
            {
                Assert.Contains("Write all user-facing text in French (fr).", request.UserPrompt, StringComparison.Ordinal);
                Assert.DoesNotContain(_sandboxDir, request.UserPrompt, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(fileName, request.UserPrompt, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("secret_filename_language", request.UserPrompt, StringComparison.OrdinalIgnoreCase);
            }
        }
        finally
        {
            LocalizationService.CurrentLanguage = originalLanguage;
        }
    }

    [Fact]
    public async Task LocalizedStatusAndErrors_FollowCurrentLanguage()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string originalLanguage = LocalizationService.CurrentLanguage;
        try
        {
            LocalizationService.CurrentLanguage = "de";
            CreateOldTempFile(_sandboxDir, "localized_status.tmp");
            (AiCleanService service, AiCleanScanResult scan, _) = await ScanSandboxAsync(ct);

            AiCleanPlanValidationResult invalid = service.ConfirmPlan(scan, Array.Empty<string>());
            Assert.False(invalid.IsValid);
            Assert.Equal(LocalizationService.Get("AiCleanErrorSelectScope"), invalid.Error);
            Assert.NotEqual("Select at least one scope to clean.", invalid.Error);

            AiCleanConfirmedPlan plan = service.ConfirmPlan(scan, new[] { "SandboxTest" }).Plan!;
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            AiCleanReport cancelledReport = await service.ExecuteAsync(plan, null, cts.Token);
            AiCleanScopeOutcome outcome = Assert.Single(cancelledReport.Scopes);
            Assert.Equal(AiCleanScopeStatus.NotStarted, outcome.Status);
            Assert.Equal(LocalizationService.Get("AiCleanScopeStatusNotStarted"), outcome.StatusMessage);
            Assert.NotEqual("Not started", outcome.StatusMessage);

            var progress = new RecordingProgress();
            AiCleanScanResult rescanned = await service.ScanAsync(_volumeRoot, progress.Report, ct);
            Assert.Contains(progress, p => p.Message == LocalizationService.Get("AiCleanProgressScanning"));
            Assert.Contains(progress, p => p.Message == LocalizationService.Get("AiCleanProgressScanComplete"));

            AiCleanConfirmedPlan executedPlan = service.ConfirmPlan(rescanned, new[] { "SandboxTest" }).Plan!;
            service.ScopeExecutor = (executable, _, _, _, _) =>
            {
                executable.LastTransactionResult = new CleanupTransactionResult
                {
                    ScopeId = executable.Id,
                    ScopeName = executable.Name,
                    DeletedCount = 1,
                    DeletedBytes = 10
                };
                return Task.CompletedTask;
            };
            var reportProgress = new RecordingProgress();
            AiCleanReport completedReport = await service.ExecuteAsync(executedPlan, reportProgress.Report, ct);
            Assert.Equal(AiCleanReportStatus.Completed, completedReport.Status);
            Assert.Contains(reportProgress, p => p.Message == LocalizationService.Get("AiCleanProgressReportReady"));
            Assert.Equal(
                LocalizationService.Get("AiCleanReportStatusCompleted"),
                Assert.Single(completedReport.Scopes).StatusMessage);

            Assert.True(CleanupRunCoordinator.TryEnter(CleanupRunKind.AutoClean, out CleanupRunLease lease));
            using (lease)
            {
                InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(
                    () => service.ScanAsync(_volumeRoot, null, ct));
                Assert.Equal(LocalizationService.Get("AiCleanErrorAnotherCleanupRunning"), error.Message);
                Assert.NotEqual(LocalizationService.Get("AiCleanStatusScanning"), error.Message);
            }
        }
        finally
        {
            LocalizationService.CurrentLanguage = originalLanguage;
        }
    }
}
