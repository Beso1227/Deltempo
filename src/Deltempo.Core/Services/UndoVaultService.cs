using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Core.Safety;

namespace WinTempCleaner.Services;

/// <summary>One protected file inside a vault run.</summary>
public sealed class UndoVaultEntry
{
    public string OriginalPath { get; set; } = string.Empty;

    /// <summary>File name inside the run directory (index-prefixed, collision-free).</summary>
    public string VaultFileName { get; set; } = string.Empty;

    public long SizeBytes { get; set; }
    public string Sha256Hex { get; set; } = string.Empty;
    public DateTime LastWriteUtc { get; set; }
    public DateTime LastAccessUtc { get; set; }
}

/// <summary>One protected batch with its manifest.</summary>
public sealed class UndoVaultRun
{
    public string RunId { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; }
    public List<UndoVaultEntry> Entries { get; set; } = new();
}

public sealed class UndoVaultProtectResult
{
    public bool Success { get; set; }
    public UndoVaultRun? Run { get; set; }
    public long TotalBytes { get; set; }
    public string Detail { get; set; } = string.Empty;
}

public enum UndoVaultRestoreStatus
{
    Restored,
    SkippedExisting,
    Failed,
}

public sealed class UndoVaultRestoreItem
{
    public string OriginalPath { get; set; } = string.Empty;
    public UndoVaultRestoreStatus Status { get; set; }
    public string Detail { get; set; } = string.Empty;
}

public sealed class UndoVaultRestoreResult
{
    public List<UndoVaultRestoreItem> Items { get; set; } = new();
    public int RestoredCount => Items.Count(i => i.Status == UndoVaultRestoreStatus.Restored);
    public int SkippedExistingCount => Items.Count(i => i.Status == UndoVaultRestoreStatus.SkippedExisting);
    public int FailedCount => Items.Count(i => i.Status == UndoVaultRestoreStatus.Failed);
}

/// <summary>
/// Verified copies taken before a batch recycle, so the batch can be
/// put back byte for byte even after the Recycle Bin is emptied.
/// A file too large for the vault cap is left unprotected (and the
/// caller must not recycle it), never silently deleted unprotected.
/// Runs expire by retention and by size cap, oldest first.
/// </summary>
public static class UndoVaultService
{
    private const string ManifestFileName = "manifest.json";

    public static string GetDefaultVaultDirectory()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Deltempo", "undo-vault");
    }

    /// <summary>
    /// Effective cap: an explicit positive cap, otherwise 10% of the
    /// free space on the vault's volume (counting what the vault
    /// already holds, so the vault can never fill the disk).
    /// </summary>
    public static long EffectiveCapBytes(string vaultDirectory, long configuredMaxBytes)
    {
        if (configuredMaxBytes > 0)
        {
            return configuredMaxBytes;
        }

        string root = Path.GetPathRoot(Path.GetFullPath(vaultDirectory)) ?? Path.GetFullPath(vaultDirectory);
        long free = new DriveInfo(root).AvailableFreeSpace;
        return Math.Max(0, free / 10);
    }

    public static long GetVaultTotalBytes(string? vaultDirectory = null)
    {
        return LoadRuns(vaultDirectory).Sum(r => r.Entries.Sum(e => e.SizeBytes));
    }

    public static async Task<UndoVaultProtectResult> ProtectFilesAsync(
        IReadOnlyList<string> files,
        string? vaultDirectory = null,
        long configuredMaxBytes = 0,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        string vault = vaultDirectory ?? GetDefaultVaultDirectory();
        return await Task.Run(
            () => ProtectCore(files, vault, configuredMaxBytes, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    private static UndoVaultProtectResult ProtectCore(
        IReadOnlyList<string> files,
        string vaultDirectory,
        long configuredMaxBytes,
        CancellationToken cancellationToken)
    {
        var fail = (string detail) => new UndoVaultProtectResult { Success = false, Detail = detail };

        Directory.CreateDirectory(vaultDirectory);

        // Prune BEFORE the cap check: expired and over-cap runs are evicted oldest-first
        // so a full vault frees space instead of permanently refusing protection.
        // (PruneExpired existed but had no product caller - the vault filled to its cap
        // and then blocked every subsequent protected recycle, forever.)
        int retentionDays = 30;
        try { retentionDays = SettingsService.Current.UndoVaultRetentionDays; } catch { }
        PruneExpired(vaultDirectory, retentionDays, configuredMaxBytes);

        long cap = EffectiveCapBytes(vaultDirectory, configuredMaxBytes);
        long existingTotal = GetVaultTotalBytes(vaultDirectory);

        string runId = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture)
            + "-" + Guid.NewGuid().ToString("N")[..8];
        string runDir = Path.Combine(vaultDirectory, runId);

        var run = new UndoVaultRun { RunId = runId, CreatedUtc = DateTime.UtcNow };
        long runTotal = 0;
        try
        {
            Directory.CreateDirectory(runDir);
            int index = 0;
            foreach (string file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!File.Exists(file))
                {
                    DeleteRunDirectory(runDir);
                    return fail($"Source file does not exist: {file}");
                }

                var info = new FileInfo(file);
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    DeleteRunDirectory(runDir);
                    return fail($"Reparse points are never vaulted: {file}");
                }

                if (existingTotal + runTotal + info.Length > cap)
                {
                    DeleteRunDirectory(runDir);
                    return fail("Too large to protect within the Undo Vault cap; the file was left undeleted rather than deleted unprotected.");
                }

                string vaultName = $"{index:D3}_{Path.GetFileName(file)}";
                string vaultPath = Path.Combine(runDir, vaultName);
                File.Copy(file, vaultPath, overwrite: false);

                string sourceHash = ComputeSha256Hex(file);
                string vaultHash = ComputeSha256Hex(vaultPath);
                if (!string.Equals(sourceHash, vaultHash, StringComparison.OrdinalIgnoreCase))
                {
                    DeleteRunDirectory(runDir);
                    return fail($"Vault copy did not verify against its source: {file}");
                }

                run.Entries.Add(new UndoVaultEntry
                {
                    OriginalPath = Path.GetFullPath(file),
                    VaultFileName = vaultName,
                    SizeBytes = info.Length,
                    Sha256Hex = sourceHash,
                    LastWriteUtc = info.LastWriteTimeUtc,
                    LastAccessUtc = info.LastAccessTimeUtc,
                });
                runTotal += info.Length;
                index++;
            }

            string manifestTemp = Path.Combine(runDir, ManifestFileName + ".tmp");
            File.WriteAllText(manifestTemp, JsonSerializer.Serialize(run, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(manifestTemp, Path.Combine(runDir, ManifestFileName), overwrite: true);

            return new UndoVaultProtectResult
            {
                Success = true,
                Run = run,
                TotalBytes = runTotal,
                Detail = $"{run.Entries.Count} file(s) protected and verified.",
            };
        }
        catch (OperationCanceledException)
        {
            DeleteRunDirectory(runDir);
            throw;
        }
        catch (Exception ex)
        {
            DeleteRunDirectory(runDir);
            return fail(ex.Message);
        }
    }

    /// <summary>Loads every readable run manifest, newest first.</summary>
    public static List<UndoVaultRun> LoadRuns(string? vaultDirectory = null)
    {
        var runs = new List<UndoVaultRun>();
        string vault = vaultDirectory ?? GetDefaultVaultDirectory();
        if (!Directory.Exists(vault))
        {
            return runs;
        }

        foreach (string manifest in Directory.EnumerateFiles(vault, ManifestFileName, SearchOption.AllDirectories))
        {
            try
            {
                var run = JsonSerializer.Deserialize<UndoVaultRun>(File.ReadAllText(manifest));
                if (run != null && !string.IsNullOrWhiteSpace(run.RunId))
                {
                    runs.Add(run);
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                // Corrupt manifest: the run is invisible rather than fatal.
            }
        }

        runs.Sort((a, b) => b.CreatedUtc.CompareTo(a.CreatedUtc));
        return runs;
    }

    /// <summary>
    /// Restores one run: verified bytes back to their original paths
    /// with timestamps. Never overwrites whatever is at the original
    /// path now; a tampered vault copy fails verification and is not
    /// restored.
    /// </summary>
    public static async Task<UndoVaultRestoreResult> RestoreRunAsync(
        UndoVaultRun run,
        string? vaultDirectory = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        string vault = vaultDirectory ?? GetDefaultVaultDirectory();
        return await Task.Run(() => RestoreCore(run, vault, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
    }

    private static UndoVaultRestoreResult RestoreCore(
        UndoVaultRun run,
        string vaultDirectory,
        CancellationToken cancellationToken)
    {
        var result = new UndoVaultRestoreResult();

        // The run comes from a manifest file: its RunId and per-entry names/paths are
        // attacker-controlled if the vault was tampered with. Restore must never read
        // or write outside the vault run directory, and never restore OVER a protected
        // location (a forged manifest turning restore into an arbitrary write).
        string runDir = Path.Combine(vaultDirectory, run.RunId);
        bool runContained = IsPlainName(run.RunId) && IsInsideDirectory(vaultDirectory, runDir);

        foreach (var entry in run.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var item = new UndoVaultRestoreItem { OriginalPath = entry.OriginalPath };
            result.Items.Add(item);

            if (!runContained)
            {
                item.Status = UndoVaultRestoreStatus.Failed;
                item.Detail = "Run id escapes the vault directory; refusing to restore from a tampered manifest.";
                continue;
            }

            try
            {
                if (!IsPlainName(entry.VaultFileName))
                {
                    item.Status = UndoVaultRestoreStatus.Failed;
                    item.Detail = "Vault file name escapes the run directory; refusing to restore from a tampered manifest.";
                    continue;
                }

                if (!IsRestoreTargetAllowed(entry.OriginalPath))
                {
                    item.Status = UndoVaultRestoreStatus.Failed;
                    item.Detail = "Original path is protected or crosses a junction; refusing to restore over it.";
                    continue;
                }

                string vaultPath = Path.Combine(runDir, entry.VaultFileName);
                if (!File.Exists(vaultPath))
                {
                    item.Status = UndoVaultRestoreStatus.Failed;
                    item.Detail = "Vault copy is missing.";
                    continue;
                }

                string vaultHash = ComputeSha256Hex(vaultPath);
                if (!string.Equals(vaultHash, entry.Sha256Hex, StringComparison.OrdinalIgnoreCase))
                {
                    item.Status = UndoVaultRestoreStatus.Failed;
                    item.Detail = "Vault copy failed verification against its manifest hash; not restored.";
                    continue;
                }

                if (File.Exists(entry.OriginalPath))
                {
                    item.Status = UndoVaultRestoreStatus.SkippedExisting;
                    item.Detail = "Something already exists at the original path; left untouched.";
                    continue;
                }

                string? parent = Path.GetDirectoryName(entry.OriginalPath);
                if (!string.IsNullOrEmpty(parent))
                {
                    Directory.CreateDirectory(parent);
                }

                File.Copy(vaultPath, entry.OriginalPath, overwrite: false);
                string restoredHash = ComputeSha256Hex(entry.OriginalPath);
                if (!string.Equals(restoredHash, entry.Sha256Hex, StringComparison.OrdinalIgnoreCase))
                {
                    item.Status = UndoVaultRestoreStatus.Failed;
                    item.Detail = "Restored copy did not verify; left in place for inspection.";
                    continue;
                }

                File.SetLastWriteTimeUtc(entry.OriginalPath, entry.LastWriteUtc);
                File.SetLastAccessTimeUtc(entry.OriginalPath, entry.LastAccessUtc);
                item.Status = UndoVaultRestoreStatus.Restored;
                item.Detail = "Restored byte for byte with its timestamps.";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                item.Status = UndoVaultRestoreStatus.Failed;
                item.Detail = ex.Message;
            }
        }

        return result;
    }

    /// <summary>
    /// Deletes whole runs that are older than the retention window,
    /// then (oldest first) while the vault exceeds the size cap.
    /// Returns bytes freed. Run directories are only ever deleted
    /// from inside the vault root.
    /// </summary>
    public static (long FreedBytes, int DeletedRuns) PruneExpired(
        string? vaultDirectory = null,
        int retentionDays = 30,
        long configuredMaxBytes = 0)
    {
        string vault = vaultDirectory ?? GetDefaultVaultDirectory();
        if (!Directory.Exists(vault))
        {
            return (0, 0);
        }

        if (retentionDays <= 0)
        {
            retentionDays = 30;
        }

        long cap = EffectiveCapBytes(vault, configuredMaxBytes);
        DateTime cutoff = DateTime.UtcNow.AddDays(-retentionDays);
        var runs = LoadRuns(vault);
        long total = runs.Sum(r => r.Entries.Sum(e => e.SizeBytes));
        long freed = 0;
        int deleted = 0;

        foreach (var run in runs.OrderBy(r => r.CreatedUtc))
        {
            bool expired = run.CreatedUtc < cutoff;
            bool overCap = total > cap;
            if (!expired && !overCap)
            {
                continue;
            }

            string runDir = Path.Combine(vault, run.RunId);
            if (!IsInsideDirectory(vault, runDir) || !Directory.Exists(runDir))
            {
                continue;
            }

            long runBytes = run.Entries.Sum(e => e.SizeBytes);
            if (!DeleteRunDirectory(runDir))
            {
                // Failed deletion must not be reported as reclaimed or subtracted from the
                // vault total; otherwise the cap loop stops while still over cap.
                continue;
            }

            total -= runBytes;
            freed += runBytes;
            deleted++;
        }

        return (freed, deleted);
    }

    private static bool IsPlainName(string? name) =>
        !string.IsNullOrWhiteSpace(name) &&
        string.Equals(Path.GetFileName(name), name, StringComparison.Ordinal) &&
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    /// <summary>
    /// Restore targets come from the manifest: refuse protected locations (system
    /// roots, credential stores, personal libraries), network paths, and anything
    /// routed through a reparse component (the write would land at the link target).
    /// </summary>
    private static bool IsRestoreTargetAllowed(string? originalPath)
    {
        if (string.IsNullOrWhiteSpace(originalPath) ||
            PathSecurity.IsNetworkOrUncPath(originalPath) ||
            ProtectionPolicy.IsProtected(originalPath, out _))
        {
            return false;
        }

        string? parent = Path.GetDirectoryName(Path.GetFullPath(originalPath));
        return string.IsNullOrEmpty(parent) || !PathSecurity.HasReparsePointComponent(parent);
    }

    private static bool IsInsideDirectory(string parent, string child)
    {
        string fullParent = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string fullChild = Path.GetFullPath(child);
        return fullChild.StartsWith(fullParent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static bool DeleteRunDirectory(string runDir)
    {
        try
        {
            if (Directory.Exists(runDir))
            {
                Directory.Delete(runDir, recursive: true);
            }

            return !Directory.Exists(runDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Rollback cleanup is best effort; a leftover run with no
            // manifest is invisible to LoadRuns.
            return false;
        }
    }

    private static string ComputeSha256Hex(string path) =>
        WinTempCleaner.Core.Update.PatchIntegrityVerifier.ComputeSha256HexFile(path);
}
