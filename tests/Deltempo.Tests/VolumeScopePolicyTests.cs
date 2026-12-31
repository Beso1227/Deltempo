using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Core.Cleaning;
using WinTempCleaner.Core.Safety;
using WinTempCleaner.Models;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

[Collection("SettingsService")]
public class VolumeScopePolicyTests : IDisposable
{
    private readonly string _sandboxDir;
    private readonly string _volumeRoot;
    private readonly string _otherDriveRoot;

    public VolumeScopePolicyTests()
    {
        string tempBase = ResolveLocalTempBase();
        _sandboxDir = Path.Combine(tempBase, "Deltempo_VolumeScope_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sandboxDir);
        _volumeRoot = Path.GetPathRoot(Path.GetFullPath(_sandboxDir)) ?? "C:\\";
        char current = char.ToUpperInvariant(_volumeRoot[0]);
        char other = current == 'Z' ? 'Y' : 'Z';
        if (current == 'Y' && other == 'Y') other = 'Z';
        _otherDriveRoot = other + ":\\";
    }

    /// <summary>
    /// Volume-scope sandboxes must live on a local drive root that normalizes to a drive letter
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
                failures.Add($"{full}: UNC/network paths cannot host the volume-scoped sandbox");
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
            "Volume-scope tests require a local ready temp directory under a drive-letter root. Checked: " +
            string.Join("; ", failures));
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        TryDelete(_sandboxDir);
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

    private static string CreateOldTempFile(string dir, string name, string content = "stale cache payload")
    {
        string path = Path.Combine(dir, name);
        File.WriteAllText(path, content);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-72));
        return path;
    }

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
        bool actual = VolumeScopePolicy.TryNormalizeVolumeRoot(candidate, out string normalized);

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
        Assert.True(VolumeScopePolicy.IsPathOnVolume("C:\\", "C:\\"));
        Assert.True(VolumeScopePolicy.IsPathOnVolume("C:\\Temp\\file.tmp", "C:\\"));
        Assert.True(VolumeScopePolicy.IsPathOnVolume("c:/temp/file.tmp", "C:\\"));
        Assert.False(VolumeScopePolicy.IsPathOnVolume("D:\\Temp\\file.tmp", "C:\\"));
        Assert.False(VolumeScopePolicy.IsPathOnVolume("\\\\server\\share\\file.tmp", "C:\\"));
        Assert.False(VolumeScopePolicy.IsPathOnVolume(null, "C:\\"));
        Assert.False(VolumeScopePolicy.IsPathOnVolume("C:\\Temp", "not-a-root"));
        Assert.False(VolumeScopePolicy.IsPathInsideAnyRoot("C:\\Temp\\..\\..\\D:\\file.tmp", new[] { "C:\\Temp" }));
    }

    [Fact]
    public void IsPathInsideAnyRoot_RejectsSiblingPrefixAndTraversal()
    {
        Assert.True(VolumeScopePolicy.IsPathInsideAnyRoot("C:\\Temp\\a.tmp", new[] { "C:\\Temp" }));
        Assert.False(VolumeScopePolicy.IsPathInsideAnyRoot("C:\\TempEvil\\a.tmp", new[] { "C:\\Temp" }));
        Assert.False(VolumeScopePolicy.IsPathInsideAnyRoot("C:\\Temp\\..\\Windows\\a.tmp", new[] { "C:\\Temp" }));
        Assert.True(VolumeScopePolicy.IsPathInsideAnyRoot("C:\\Temp\\..\\Temp\\a.tmp", new[] { "C:\\Temp" }));
        Assert.False(VolumeScopePolicy.IsPathInsideAnyRoot("D:\\Temp\\a.tmp", new[] { "C:\\Temp" }));
    }

    [Fact]
    public void FilterDirectoriesForVolume_PreservesOrderAndDeduplicates()
    {
        List<string> filtered = VolumeScopePolicy.FilterDirectoriesForVolume(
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
        Assert.Empty(VolumeScopePolicy.FilterDirectoriesForVolume(new[] { "C:\\Temp" }, "not-a-root"));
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
}
