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

/// <summary>Per-file outcome of an offload run.</summary>
public enum OffloadItemStatus
{
    Offloaded,
    CopyFailed,
    VerifyFailed,
    DestinationExists,
    ProtectedRefused,
    RecycleFailedOriginalKept,
    RolledBack,
}

/// <summary>One file's offload outcome, with the hash that was verified.</summary>
public sealed class OffloadItemResult
{
    public string SourcePath { get; set; } = string.Empty;
    public string DestinationPath { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string Sha256Hex { get; set; } = string.Empty;
    public OffloadItemStatus Status { get; set; }
    public string Detail { get; set; } = string.Empty;
}

/// <summary>
/// Result of an offload batch. <see cref="TotalOffloadedBytes"/> counts
/// only files that were copied, verified, AND recycled — a verified
/// copy beside a kept original is not freed space and is not counted.
/// </summary>
public sealed class OffloadResult
{
    public List<OffloadItemResult> Items { get; set; } = new();
    public string? ManifestPath { get; set; }
    public long TotalOffloadedBytes => Items
        .Where(i => i.Status == OffloadItemStatus.Offloaded)
        .Sum(i => i.SizeBytes);
    public int SucceededCount => Items.Count(i => i.Status == OffloadItemStatus.Offloaded);
    public int FailedCount => Items.Count(i => i.Status != OffloadItemStatus.Offloaded);
}

/// <summary>
/// Move-to-another-drive without ever bare-moving: every file is
/// copied first, the copy is verified by reading its SHA-256 back
/// from the destination, a manifest is written — and only then are
/// originals moved to the Recycle Bin through the same
/// safety-revalidated path as every other delete. Any failure
/// before every copy verifies rolls the whole batch back (copies
/// made by this run are deleted, originals untouched).
/// </summary>
public static class OffloadService
{
    public static async Task<OffloadResult> OffloadFilesAsync(
        IReadOnlyList<string> sourceFiles,
        string destinationRoot,
        Func<string, bool>? recycleAction = null,
        Action<string, string>? copyOverride = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sourceFiles);
        if (string.IsNullOrWhiteSpace(destinationRoot))
        {
            throw new ArgumentException("A destination folder is required.", nameof(destinationRoot));
        }

        string destRoot = Path.GetFullPath(destinationRoot.Trim());
        var recycle = recycleAction ?? LargeFileHunterService.MoveToRecycleBin;
        return await Task.Run(
            () => OffloadCore(sourceFiles, destRoot, recycle, copyOverride, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    private static OffloadResult OffloadCore(
        IReadOnlyList<string> sourceFiles,
        string destRoot,
        Func<string, bool> recycle,
        Action<string, string>? copyOverride,
        CancellationToken cancellationToken)
    {
        var result = new OffloadResult();
        Directory.CreateDirectory(destRoot);

        // Phase 1: copy + verify everything. Nothing is recycled yet,
        // so a failure here can still roll the batch back cleanly.
        var createdCopies = new List<OffloadItemResult>();
        OffloadItemResult? failure = null;

        foreach (string source in sourceFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var item = new OffloadItemResult { SourcePath = source };
            result.Items.Add(item);

            failure = TryCopyAndVerify(source, destRoot, copyOverride, item);
            if (failure != null)
            {
                break;
            }

            createdCopies.Add(item);
        }

        if (failure != null)
        {
            foreach (var copy in createdCopies)
            {
                DeleteQuietly(copy.DestinationPath);
                copy.Status = OffloadItemStatus.RolledBack;
                copy.Detail = "Batch rolled back: a sibling file failed before every copy verified.";
            }

            return result;
        }

        // The manifest is written while originals still exist on both
        // sides, so it always describes a recoverable state. It is REWRITTEN after
        // phase 2 with the true per-file statuses: the preliminary copy claims
        // Offloaded (enum default 0) before anything was recycled.
        string manifestPath = Path.Combine(
            destRoot,
            "deltempo-offload-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture) + ".json");
        try
        {
            WriteManifest(result, manifestPath);
            result.ManifestPath = manifestPath;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            foreach (var copy in createdCopies)
            {
                DeleteQuietly(copy.DestinationPath);
                copy.Status = OffloadItemStatus.RolledBack;
                copy.Detail = "Batch rolled back: the offload manifest could not be written.";
            }

            return result;
        }

        // Phase 2: only now recycling. A refusal keeps both copies and
        // says so; it does not strand the files already recycled.
        try
        {
            foreach (var item in createdCopies)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Re-verify the SOURCE still matches the bytes that were copied and
                // hashed. A live file appended between copy and recycle (log, DB,
                // VM image) would otherwise lose its newest bytes to the Recycle Bin
                // while the manifest claims byte-for-byte identity with the copy.
                if (!SourceStillMatchesVerifiedCopy(item))
                {
                    item.Status = OffloadItemStatus.RecycleFailedOriginalKept;
                    item.Detail = "Source changed after its copy was verified; original kept (the verified copy holds the earlier bytes).";
                    continue;
                }

                if (recycle(item.SourcePath))
                {
                    item.Status = OffloadItemStatus.Offloaded;
                    item.Detail = "Copied, verified byte for byte, original moved to the Recycle Bin.";
                }
                else
                {
                    item.Status = OffloadItemStatus.RecycleFailedOriginalKept;
                    item.Detail = "Verified copy kept beside the original, which could not be recycled.";
                }
            }
        }
        finally
        {
            // Record the outcome phase 2 actually reached, even on cancellation.
            try { WriteManifest(result, manifestPath); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.WriteLine($"[Offload] Final manifest rewrite failed: {ex.Message}");
            }
        }

        return result;
    }

    private static void WriteManifest(OffloadResult result, string manifestPath)
    {
        string temp = manifestPath + ".tmp-" + Guid.NewGuid().ToString("N");
        File.WriteAllText(temp, JsonSerializer.Serialize(result.Items, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, manifestPath, overwrite: true);
    }

    private static bool SourceStillMatchesVerifiedCopy(OffloadItemResult item)
    {
        try
        {
            var info = new FileInfo(item.SourcePath);
            if (!info.Exists || info.Length != item.SizeBytes)
            {
                return false;
            }

            return string.Equals(ComputeSha256Hex(item.SourcePath), item.Sha256Hex, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static OffloadItemResult? TryCopyAndVerify(
        string source,
        string destRoot,
        Action<string, string>? copyOverride,
        OffloadItemResult item)
    {
        try
        {
            if (!File.Exists(source))
            {
                item.Status = OffloadItemStatus.CopyFailed;
                item.Detail = "Source file does not exist.";
                return item;
            }

            var info = new FileInfo(source);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                item.Status = OffloadItemStatus.ProtectedRefused;
                item.Detail = "Reparse points are never offloaded.";
                return item;
            }

            if (ProtectionPolicy.IsProtected(source, out string reason))
            {
                item.Status = OffloadItemStatus.ProtectedRefused;
                item.Detail = $"Protected location ({reason}).";
                return item;
            }

            string fullSource = Path.GetFullPath(source);
            string destination = Path.Combine(destRoot, Path.GetFileName(fullSource));
            item.DestinationPath = destination;
            item.SizeBytes = info.Length;

            if (string.Equals(fullSource, destination, StringComparison.OrdinalIgnoreCase) || File.Exists(destination))
            {
                item.Status = OffloadItemStatus.DestinationExists;
                item.Detail = "A file already exists at the destination; nothing is ever overwritten.";
                return item;
            }

            if (copyOverride != null)
            {
                copyOverride(fullSource, destination);
            }
            else
            {
                File.Copy(fullSource, destination, overwrite: false);
            }

            string sourceHash = ComputeSha256Hex(fullSource);
            string destinationHash = ComputeSha256Hex(destination);
            item.Sha256Hex = sourceHash;
            if (!string.Equals(sourceHash, destinationHash, StringComparison.OrdinalIgnoreCase))
            {
                item.Status = OffloadItemStatus.VerifyFailed;
                item.Detail = "The destination copy did not verify against the source hash; the copy was discarded.";
                DeleteQuietly(destination);
                return item;
            }

            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            item.Status = OffloadItemStatus.CopyFailed;
            item.Detail = ex.Message;
            return item;
        }
    }

    private static string ComputeSha256Hex(string path) =>
        WinTempCleaner.Core.Update.PatchIntegrityVerifier.ComputeSha256HexFile(path);

    private static void DeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Rollback is best-effort here; the item detail already
            // states the outcome honestly to the caller.
        }
    }
}
