using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Pins scan-history persistence bounds: per-root pruning on save, root-scoped loads
/// that skip corrupt/oversize/null-root snapshots instead of throwing on them.
/// </summary>
public class ScanHistoryPersistenceTests : IDisposable
{
    private readonly string _dir;
    private readonly string _root;

    public ScanHistoryPersistenceTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "deltempo-history-tests-" + Guid.NewGuid().ToString("N"));
        _root = Path.Combine(_dir, "scanned-root");
        Directory.CreateDirectory(_root);
        Directory.CreateDirectory(Path.Combine(_dir, "history"));
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private string HistoryDir => Path.Combine(_dir, "history");

    private static string RootKeyFor(string rootPath) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rootPath.ToUpperInvariant())))[..16];

    [Fact]
    public void SaveSnapshot_PrunesOldestBeyondFiftyPerRoot()
    {
        var baseTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        for (int i = 0; i < 55; i++)
        {
            FolderScanHistoryService.SaveSnapshot(new FolderScanSnapshot
            {
                RootPath = _root,
                CreatedUtc = baseTime.AddSeconds(i),
                FileCount = i,
            }, HistoryDir);
        }

        var files = Directory.EnumerateFiles(HistoryDir, RootKeyFor(_root) + "_*.json").ToList();
        Assert.Equal(50, files.Count);

        var loaded = FolderScanHistoryService.LoadSnapshots(_root, HistoryDir);
        Assert.Equal(50, loaded.Count);
        Assert.Equal(54, loaded[^1].FileCount);
        Assert.DoesNotContain(loaded, s => s.FileCount < 5);
    }

    [Fact]
    public void LoadSnapshots_SkipsCorruptNullRootAndOversizeFiles()
    {
        FolderScanHistoryService.SaveSnapshot(new FolderScanSnapshot
        {
            RootPath = _root,
            CreatedUtc = DateTime.UtcNow,
            FileCount = 7,
        }, HistoryDir);

        string key = RootKeyFor(_root);

        // Corrupt JSON with this root's prefix.
        File.WriteAllText(Path.Combine(HistoryDir, key + "_20990101000000000.json"), "{not json");

        // Valid JSON whose stored root is garbage (NormalizeRoot would throw).
        var garbage = new FolderScanSnapshot { RootPath = "\0invalid", CreatedUtc = DateTime.UtcNow };
        File.WriteAllText(
            Path.Combine(HistoryDir, key + "_20990101000000001.json"),
            JsonSerializer.Serialize(garbage));

        // Oversize file (sparse): must be skipped without being read.
        string oversize = Path.Combine(HistoryDir, key + "_20990101000000002.json");
        using (var fs = new FileStream(oversize, FileMode.CreateNew))
        {
            fs.SetLength(129 * 1024 * 1024);
        }

        // Another root's snapshot must never leak into this root's load.
        FolderScanHistoryService.SaveSnapshot(new FolderScanSnapshot
        {
            RootPath = Path.Combine(_dir, "other-root"),
            CreatedUtc = DateTime.UtcNow,
            FileCount = 99,
        }, HistoryDir);

        var loaded = FolderScanHistoryService.LoadSnapshots(_root, HistoryDir);

        Assert.Single(loaded);
        Assert.Equal(7, loaded[0].FileCount);
    }
}
