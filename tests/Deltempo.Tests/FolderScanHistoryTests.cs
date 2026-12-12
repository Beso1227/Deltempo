using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class FolderScanHistoryTests : IDisposable
{
    private readonly string _sandboxDir;
    private readonly string _historyDir;

    public FolderScanHistoryTests()
    {
        _sandboxDir = Path.Combine(Path.GetTempPath(), "Deltempo_ScanHist_" + Guid.NewGuid().ToString("N"));
        _historyDir = Path.Combine(Path.GetTempPath(), "Deltempo_ScanHistStore_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sandboxDir);
        Directory.CreateDirectory(_historyDir);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        DeleteQuietly(_sandboxDir);
        DeleteQuietly(_historyDir);
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // Best-effort sandbox cleanup.
        }
    }

    private void WriteFile(string relativePath, int bytes)
    {
        string full = Path.Combine(_sandboxDir, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, new byte[bytes]);
    }

    [Fact]
    public async Task Scan_CapturesNestedFilesWithSizesAndRelativePaths()
    {
        WriteFile("a.txt", 100);
        WriteFile(Path.Combine("sub", "b.bin"), 250);
        WriteFile(Path.Combine("sub", "deep", "c.bin"), 50);

        var snapshot = await FolderScanHistoryService.ScanFolderAsync(_sandboxDir, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(3, snapshot.FileCount);
        Assert.Equal(400, snapshot.TotalBytes);
        Assert.Equal(0, snapshot.RefusedCount);
        Assert.Contains(snapshot.Entries, e => e.RelativePath == "a.txt" && e.SizeBytes == 100);
        Assert.Contains(snapshot.Entries, e => e.RelativePath.EndsWith("b.bin", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Scan_MissingRootThrowsInsteadOfInventingAnEmptyFolder()
    {
        string missing = Path.Combine(_sandboxDir, "does-not-exist");
        await Assert.ThrowsAsync<DirectoryNotFoundException>(
            () => FolderScanHistoryService.ScanFolderAsync(missing, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Scan_SkipsReparseDirectoryAndCountsTheRefusal()
    {
        WriteFile("real.txt", 10);
        string linkDir = Path.Combine(_sandboxDir, "linked");
        try
        {
            Directory.CreateSymbolicLink(linkDir, _sandboxDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("Symbolic link creation is not permitted in this test environment.");
        }

        var snapshot = await FolderScanHistoryService.ScanFolderAsync(_sandboxDir, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, snapshot.FileCount);
        Assert.True(snapshot.RefusedCount >= 1, "The junction must be counted as refused, never walked.");
    }

    [Fact]
    public async Task SaveAndLoad_RoundTripsOnlySnapshotsForTheSameRoot()
    {
        WriteFile("a.txt", 10);
        var snapshot = await FolderScanHistoryService.ScanFolderAsync(_sandboxDir, cancellationToken: TestContext.Current.CancellationToken);
        FolderScanHistoryService.SaveSnapshot(snapshot, _historyDir);

        var otherRoot = new FolderScanSnapshot
        {
            RootPath = Path.Combine(_sandboxDir, "elsewhere"),
            CreatedUtc = DateTime.UtcNow,
            Entries = new(),
        };
        FolderScanHistoryService.SaveSnapshot(otherRoot, _historyDir);

        var loaded = FolderScanHistoryService.LoadSnapshots(_sandboxDir, _historyDir);

        var only = Assert.Single(loaded);
        Assert.Equal(snapshot.FileCount, only.FileCount);
        Assert.Equal(snapshot.TotalBytes, only.TotalBytes);
        Assert.Equal(snapshot.Entries[0].RelativePath, only.Entries[0].RelativePath);
    }

    [Fact]
    public async Task LoadSnapshots_SkipsCorruptFiles()
    {
        WriteFile("a.txt", 10);
        var snapshot = await FolderScanHistoryService.ScanFolderAsync(_sandboxDir, cancellationToken: TestContext.Current.CancellationToken);
        FolderScanHistoryService.SaveSnapshot(snapshot, _historyDir);
        File.WriteAllText(Path.Combine(_historyDir, "corrupt.json"), "{not json");

        var loaded = FolderScanHistoryService.LoadSnapshots(_sandboxDir, _historyDir);

        Assert.Single(loaded);
    }

    [Fact]
    public void Diff_ReportsAddedRemovedAndChangedBySize()
    {
        var older = new FolderScanSnapshot
        {
            Entries = new()
            {
                new FolderScanEntry { RelativePath = "keep.txt", SizeBytes = 100 },
                new FolderScanEntry { RelativePath = "gone.txt", SizeBytes = 40 },
                new FolderScanEntry { RelativePath = "grew.txt", SizeBytes = 10 },
            },
        };
        var newer = new FolderScanSnapshot
        {
            Entries = new()
            {
                new FolderScanEntry { RelativePath = "keep.txt", SizeBytes = 100 },
                new FolderScanEntry { RelativePath = "grew.txt", SizeBytes = 60 },
                new FolderScanEntry { RelativePath = "new.txt", SizeBytes = 5 },
            },
        };

        var diff = FolderScanHistoryService.Diff(older, newer);

        Assert.Equal(150, diff.OldTotalBytes);
        Assert.Equal(165, diff.NewTotalBytes);
        Assert.Equal(15, diff.NetChangeBytes);
        Assert.Equal(1, diff.UnchangedCount);
        Assert.Contains(diff.Added, e => e.RelativePath == "new.txt");
        Assert.Contains(diff.Removed, e => e.RelativePath == "gone.txt");
        var change = Assert.Single(diff.Changed);
        Assert.Equal("grew.txt", change.RelativePath);
        Assert.Equal(50, change.SizeDeltaBytes);
    }

    [Fact]
    public void Diff_IdenticalSnapshotsReportNoChange()
    {
        var snapshot = new FolderScanSnapshot
        {
            Entries = new()
            {
                new FolderScanEntry { RelativePath = "a.txt", SizeBytes = 7 },
            },
        };

        var diff = FolderScanHistoryService.Diff(snapshot, snapshot);

        Assert.Empty(diff.Added);
        Assert.Empty(diff.Removed);
        Assert.Empty(diff.Changed);
        Assert.Equal(1, diff.UnchangedCount);
        Assert.Equal(0, diff.NetChangeBytes);
    }
}
