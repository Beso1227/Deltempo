using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace WinTempCleaner.Services;

/// <summary>
/// One file row of a folder snapshot. Paths are relative to the scanned
/// root so snapshots stay comparable across machines and drives.
/// </summary>
public sealed class FolderScanEntry
{
    public string RelativePath { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public DateTime LastWriteUtc { get; set; }
    public DateTime LastAccessUtc { get; set; }
}

/// <summary>
/// An immutable inventory of one folder at one moment, plus the honest
/// accounting of what the walk could not read. Refusals are counted and
/// named (up to a storage cap) rather than silently dropped, so totals
/// are never presented as more complete than the walk actually was.
/// </summary>
public sealed class FolderScanSnapshot
{
    public string RootPath { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; }
    public long TotalBytes { get; set; }
    public int FileCount { get; set; }
    public int RefusedCount { get; set; }
    public List<string> RefusedPaths { get; set; } = new();
    public long ScanDurationMs { get; set; }
    public List<FolderScanEntry> Entries { get; set; } = new();
}

/// <summary>One path whose size changed between two snapshots.</summary>
public sealed class FolderScanChange
{
    public string RelativePath { get; set; } = string.Empty;
    public long OldSizeBytes { get; set; }
    public long NewSizeBytes { get; set; }
    public long SizeDeltaBytes => NewSizeBytes - OldSizeBytes;
}

/// <summary>File-level difference between two snapshots of the same root.</summary>
public sealed class FolderScanDiff
{
    public long OldTotalBytes { get; set; }
    public long NewTotalBytes { get; set; }
    public long NetChangeBytes => NewTotalBytes - OldTotalBytes;
    public List<FolderScanEntry> Added { get; set; } = new();
    public List<FolderScanEntry> Removed { get; set; } = new();
    public List<FolderScanChange> Changed { get; set; } = new();
    public int UnchangedCount { get; set; }
}

/// <summary>
/// Folder inventory + snapshot history. The walk never follows reparse
/// points (directory junctions would loop and escape the chosen root) and
/// counts every path it could not read instead of pretending the folder
/// was empty. Snapshots persist as JSON beside the settings file.
/// </summary>
public static class FolderScanHistoryService
{
    private const int MaxStoredRefusals = 50;

    public static string GetDefaultHistoryDirectory()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Deltempo", "scan-history");
    }

    public static async Task<FolderScanSnapshot> ScanFolderAsync(
        string rootPath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            throw new ArgumentException("A folder path is required.", nameof(rootPath));
        }

        string fullRoot = Path.GetFullPath(rootPath.Trim());
        if (!Directory.Exists(fullRoot))
        {
            throw new DirectoryNotFoundException($"Folder not found: {fullRoot}");
        }

        return await Task.Run(() => ScanFolderCore(fullRoot, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
    }

    private static FolderScanSnapshot ScanFolderCore(string fullRoot, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var snapshot = new FolderScanSnapshot
        {
            RootPath = fullRoot,
            CreatedUtc = DateTime.UtcNow,
        };

        var pending = new Stack<string>();
        pending.Push(fullRoot);
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string current = pending.Pop();

            // One enumeration pass per directory (the previous two-pass
            // walk opened every folder twice). DirectoryInfo carries
            // size and timestamps from the enumeration itself, so files
            // need no per-file stat call.
            List<FileSystemInfo> children;
            try
            {
                children = new DirectoryInfo(current).EnumerateFileSystemInfos().ToList();
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                RecordRefusal(snapshot, current);
                continue;
            }

            foreach (FileSystemInfo child in children)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    if ((child.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        RecordRefusal(snapshot, child.FullName);
                        continue;
                    }

                    if (child is DirectoryInfo directory)
                    {
                        pending.Push(directory.FullName);
                        continue;
                    }

                    if (child is FileInfo file)
                    {
                        snapshot.Entries.Add(new FolderScanEntry
                        {
                            RelativePath = Path.GetRelativePath(fullRoot, file.FullName),
                            SizeBytes = file.Length,
                            LastWriteUtc = file.LastWriteTimeUtc,
                            LastAccessUtc = file.LastAccessTimeUtc,
                        });
                        snapshot.TotalBytes += file.Length;
                    }
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    RecordRefusal(snapshot, child.FullName);
                }
            }
        }

        snapshot.Entries.Sort((a, b) => string.Compare(a.RelativePath, b.RelativePath, StringComparison.OrdinalIgnoreCase));
        snapshot.FileCount = snapshot.Entries.Count;
        stopwatch.Stop();
        snapshot.ScanDurationMs = stopwatch.ElapsedMilliseconds;
        return snapshot;
    }

    private static void RecordRefusal(FolderScanSnapshot snapshot, string path)
    {
        snapshot.RefusedCount++;
        if (snapshot.RefusedPaths.Count < MaxStoredRefusals)
        {
            snapshot.RefusedPaths.Add(path);
        }
    }

    /// <summary>Per-root snapshot retention. Every folder scan writes one file; without pruning the history directory (and every load) grows forever.</summary>
    private const int MaxSnapshotsPerRoot = 50;

    /// <summary>Snapshot files larger than this are treated as corrupt/planted and skipped on load.</summary>
    private const long MaxSnapshotFileBytes = 128 * 1024 * 1024;

    private static string RootKeyFor(string rootPath) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rootPath.ToUpperInvariant())))[..16];

    /// <summary>Persists a snapshot atomically (temp file, then replace), then prunes the root's oldest snapshots beyond retention.</summary>
    public static string SaveSnapshot(FolderScanSnapshot snapshot, string? historyDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        string dir = historyDirectory ?? GetDefaultHistoryDirectory();
        Directory.CreateDirectory(dir);

        string rootKey = RootKeyFor(snapshot.RootPath);
        string stamp = snapshot.CreatedUtc.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
        string target = Path.Combine(dir, $"{rootKey}_{stamp}.json");
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";

        File.WriteAllText(temp, JsonSerializer.Serialize(snapshot));
        File.Move(temp, target, overwrite: true);
        PruneSnapshotsForRoot(dir, rootKey);
        return target;
    }

    private static void PruneSnapshotsForRoot(string dir, string rootKey)
    {
        try
        {
            // Stamp format (yyyyMMddHHmmssfff) sorts lexicographically = chronologically.
            var files = Directory.EnumerateFiles(dir, rootKey + "_*.json")
                .OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();
            foreach (string stale in files.Skip(MaxSnapshotsPerRoot))
            {
                try { File.Delete(stale); } catch { }
            }
        }
        catch
        {
            // Pruning is housekeeping; a failure must never fail the save.
        }
    }

    /// <summary>
    /// Loads every readable snapshot for one root, oldest first. Corrupt
    /// or unreadable snapshot files are skipped, never thrown on: history
    /// is advisory and must not break the app that owns it.
    /// </summary>
    public static List<FolderScanSnapshot> LoadSnapshots(string rootPath, string? historyDirectory = null)
    {
        var results = new List<FolderScanSnapshot>();
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            return results;
        }

        string fullRoot = Path.GetFullPath(rootPath.Trim());
        string dir = historyDirectory ?? GetDefaultHistoryDirectory();
        if (!Directory.Exists(dir))
        {
            return results;
        }

        // Filenames already encode the root hash: read ONLY this root's snapshots.
        // Previously every *.json in the directory was slurped whole (any size, any
        // root) and filtered afterwards, so one huge/corrupt snapshot stalled or OOMed
        // every history load (folder scans, Health Report, MCP).
        string rootKey = RootKeyFor(fullRoot);
        foreach (string file in Directory.EnumerateFiles(dir, rootKey + "_*.json"))
        {
            try
            {
                if (new FileInfo(file).Length > MaxSnapshotFileBytes)
                {
                    continue;
                }

                var snapshot = JsonSerializer.Deserialize<FolderScanSnapshot>(File.ReadAllText(file));
                if (snapshot != null &&
                    !string.IsNullOrWhiteSpace(snapshot.RootPath) &&
                    string.Equals(NormalizeRoot(snapshot.RootPath), NormalizeRoot(fullRoot), StringComparison.OrdinalIgnoreCase))
                {
                    results.Add(snapshot);
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                // Skipped by design; see summary. (ArgumentException: a snapshot whose
                // stored root is malformed must not escape - "never thrown on".)
            }
        }

        results.Sort((a, b) => a.CreatedUtc.CompareTo(b.CreatedUtc));
        return results;
    }

    /// <summary>Diffs two snapshots of the same root by relative path.</summary>
    public static FolderScanDiff Diff(FolderScanSnapshot older, FolderScanSnapshot newer)
    {
        ArgumentNullException.ThrowIfNull(older);
        ArgumentNullException.ThrowIfNull(newer);

        var diff = new FolderScanDiff
        {
            OldTotalBytes = older.Entries.Sum(e => e.SizeBytes),
            NewTotalBytes = newer.Entries.Sum(e => e.SizeBytes),
        };

        var oldByPath = older.Entries.ToDictionary(e => e.RelativePath, StringComparer.OrdinalIgnoreCase);
        var newByPath = newer.Entries.ToDictionary(e => e.RelativePath, StringComparer.OrdinalIgnoreCase);

        foreach (var entry in newer.Entries)
        {
            if (!oldByPath.TryGetValue(entry.RelativePath, out var oldEntry))
            {
                diff.Added.Add(entry);
            }
            else if (oldEntry.SizeBytes != entry.SizeBytes)
            {
                diff.Changed.Add(new FolderScanChange
                {
                    RelativePath = entry.RelativePath,
                    OldSizeBytes = oldEntry.SizeBytes,
                    NewSizeBytes = entry.SizeBytes,
                });
            }
            else
            {
                diff.UnchangedCount++;
            }
        }

        foreach (var entry in older.Entries)
        {
            if (!newByPath.ContainsKey(entry.RelativePath))
            {
                diff.Removed.Add(entry);
            }
        }

        return diff;
    }

    private static string NormalizeRoot(string rootPath)
    {
        string full = Path.GetFullPath(rootPath);
        return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}
