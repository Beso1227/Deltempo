using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Models;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Guards the deep-clean --dry-run contract. The CLI used to accept the flag and silently
/// ignore it, so a "preview" actually deleted files and flushed memory. Both halves of the
/// fix are pinned here: the CLI must pass the flag, and the engine must honour it.
/// </summary>
public class DeepCleanDryRunGuardTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "deltempo.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir.FullName;
    }

    [Fact]
    public void DeepCleanCli_ParsesDryRunFlagAndPassesItToTheEngine()
    {
        string path = Path.Combine(RepoRoot(), "src", "Deltempo.Core", "Services", "CliRunner.Cleaning.cs");
        string text = File.ReadAllText(path);

        int start = text.IndexOf("HandleDeepCleanAsync", StringComparison.Ordinal);
        Assert.True(start >= 0, "HandleDeepCleanAsync was not found in the CLI source.");

        string method = text[start..];
        int end = method.IndexOf("// ─── RESTORE POINTS", StringComparison.Ordinal);
        if (end > 0) method = method[..end];

        Assert.Contains("HasFlag(args, \"--dry-run\", \"-d\")", method);
        Assert.Contains("dryRun: dryRun", method);

        // A driver-package purge is a real deletion that the file planner cannot see.
        // The preview must project it, and pending-reboot payloads must not be counted
        // as reclaimed bytes before Windows has actually released them.
        string engine = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Deltempo.Core", "Services", "DeepCleanEngine.cs"));
        Assert.Contains("ScanSupersededDriverPackagesAsync", engine);
        Assert.Contains("no driver was touched", engine);
        string driver = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Deltempo.Core", "Services", "WindowsDriverMaintenanceService.cs"));
        Assert.Contains("long reportedFreedBytes", driver);
        Assert.Contains("pending reboot", driver);
    }

    [Fact]
    public async Task DeepCleanEngine_DryRun_DeletesNothingAndFlushesNothing()
    {
        string sandbox = Path.Combine(Path.GetTempPath(), "Deltempo_DeepCleanDry_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sandbox);
        try
        {
            string file = Path.Combine(sandbox, "stale.tmp");
            File.WriteAllText(file, new string('x', 4096));
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow - TimeSpan.FromHours(48));

            var target = new TargetFolderInfo
            {
                Id = "dry_run_test",
                Name = "Dry Run Test",
                Category = "Test Cache",
                FolderPath = sandbox,
                HasAccess = true,
                IsSelected = true,
                IsSafeModeEligible = true
            };

            var result = await DeepCleanEngine.ExecuteDeepCleanAsync(
                dryRun: true,
                skipDism: true,
                targets: new[] { target },
                ct: CancellationToken.None);

            Assert.True(result.DryRun);
            Assert.True(File.Exists(file), "A dry run must never delete a file.");
            // The projection must account for the full file size exactly once, split by
            // mode: permanent deletion counts as freed, a Recycle-Bin move counts as
            // recycled (not freed). Mode-agnostic total, so this holds either way.
            Assert.Equal(4096, result.DiskFreedBytes + result.RecycledBytes);
            Assert.Equal(0, result.RamFreedBytes);
            Assert.False(result.DismCleaned);
            Assert.False(result.RestorePointsCleaned);
            Assert.Contains(result.SummaryHighlights, h => h.Contains("projection", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            try { Directory.Delete(sandbox, true); } catch { }
        }
    }
}
