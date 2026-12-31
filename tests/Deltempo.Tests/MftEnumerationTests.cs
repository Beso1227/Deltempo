using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class MftEnumerationTests : IDisposable
{
    private readonly string _sandboxDir;

    public MftEnumerationTests()
    {
        _sandboxDir = Path.Combine(Path.GetTempPath(), "Deltempo_Mft_" + Guid.NewGuid().ToString("N"));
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

    [Fact]
    public void TryScanFolder_MissingFolderFailsHonestly()
    {
        string missing = Path.Combine(_sandboxDir, "nope");

        bool ok = MftEnumerationService.TryScanFolder(missing, out var snapshot, out string reason, TestContext.Current.CancellationToken);

        Assert.False(ok);
        Assert.Null(snapshot);
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Fact]
    public void TryScanFolder_WithoutAdminRefusesInsteadOfFallingBackSilently()
    {
        string file = Path.Combine(_sandboxDir, "x.bin");
        File.WriteAllBytes(file, new byte[10]);

        bool ok = MftEnumerationService.TryScanFolder(_sandboxDir, out _, out string reason, TestContext.Current.CancellationToken);

        if (ElevationService.IsRunAsAdmin())
        {
            // Elevated test host: the turbo path may genuinely succeed.
            Assert.True(ok || reason.Length > 0);
        }
        else
        {
            Assert.False(ok);
            Assert.Contains("Administrator", reason, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task ScanFolderTurboAsync_MatchesClassicWalkWhenElevated()
    {
        if (!ElevationService.IsRunAsAdmin())
        {
            Assert.Skip("Turbo $MFT scan requires an elevated process; classic walk is the fallback.");
        }

        string sub = Path.Combine(_sandboxDir, "sub");
        Directory.CreateDirectory(sub);
        File.WriteAllBytes(Path.Combine(_sandboxDir, "a.bin"), new byte[111]);
        File.WriteAllBytes(Path.Combine(sub, "b.bin"), new byte[222]);

        var classic = await FolderScanHistoryService.ScanFolderAsync(_sandboxDir, cancellationToken: TestContext.Current.CancellationToken);
        bool ok = MftEnumerationService.TryScanFolder(_sandboxDir, out var turbo, out string reason, TestContext.Current.CancellationToken);

        if (!ok)
        {
            Assert.Skip($"Turbo unavailable on this host: {reason}");
        }

        Assert.Equal(classic.FileCount, turbo!.FileCount);
        Assert.Equal(classic.TotalBytes, turbo.TotalBytes);
        var classicPaths = classic.Entries.Select(e => e.RelativePath).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
        var turboPaths = turbo.Entries.Select(e => e.RelativePath).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
        Assert.Equal(classicPaths, turboPaths);
    }

    [Fact]
    public async Task ScanFolderTurboAsync_RequireTurboThrowsWithReasonWhenUnavailable()
    {
        string missing = Path.Combine(_sandboxDir, "missing");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => MftEnumerationService.ScanFolderTurboAsync(missing, requireTurbo: true, cancellationToken: TestContext.Current.CancellationToken));

        Assert.False(string.IsNullOrWhiteSpace(ex.Message));
    }
}
