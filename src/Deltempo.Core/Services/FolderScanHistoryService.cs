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

            List<string> subdirectories;
            try
            {
                subdirectories = Directory.EnumerateDirectories(current).ToList();
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                RecordRefusal(snapshot, current);
                continue;
            }

            foreach (string subdir in subdirectories)
            {
                try
                {
                    if ((File.GetAttributes(subdir) & FileAttributes.ReparsePoint) != 0)
                    {
                        RecordRefusal(snapshot, subdir);
                    }
                    else
                    {
                        pending.Push(subdir);
                    }
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    RecordRefusal(snapshot, subdir);
                }
            }

            List<string> files;
            try
            {
                files = Directory.EnumerateFiles(current).ToList();
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                RecordRefusal(snapshot, current);
                continue;
            }

            foreach (string file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var info = new FileInfo(file);
                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        RecordRefusal(snapshot, file);
                        continue;
                    }

                    snapshot.Entries.Add(new FolderScanEntry
                    {
                        RelativePath = Path.GetRelativePath(fullRoot, file),
                        SizeBytes = info.Length,
                        LastWriteUtc = info.LastWriteTimeUtc,
                        LastAccessUtc = info.LastAccessTimeUtc,
                    });
                    snapshot.TotalBytes += info.Length;
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    RecordRefusal(snapshot, file);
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

    /// <summary>Persists a snapshot atomically (temp file, then replace).</summary>
    public static string SaveSnapshot(FolderScanSnapshot snapshot, string? historyDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        string dir = historyDirectory ?? GetDefaultHistoryDirectory();
        Directory.CreateDirectory(dir);

        string rootKey = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(snapshot.RootPath.ToUpperInvariant())))[..16];
        string stamp = snapshot.CreatedUtc.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
        string target = Path.Combine(dir, $"{rootKey}_{stamp}.json");
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";

        File.WriteAllText(temp, JsonSerializer.Serialize(snapshot));
        File.Move(temp, target, overwrite: true);
        return target;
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

        foreach (string file in Directory.EnumerateFiles(dir, "*.json"))
        {
            try
            {
                var snapshot = JsonSerializer.Deserialize<FolderScanSnapshot>(File.ReadAllText(file));
                if (snapshot != null &&
                    string.Equals(NormalizeRoot(snapshot.RootPath), NormalizeRoot(fullRoot), StringComparison.OrdinalIgnoreCase))
                {
                    results.Add(snapshot);
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                // Skipped by design; see summary.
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
