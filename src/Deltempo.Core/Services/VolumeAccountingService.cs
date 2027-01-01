using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace WinTempCleaner.Services;

/// <summary>
/// One line of a volume accounting statement. A null
/// <see cref="Bytes"/> means "could not be measured" and is never
/// rendered as zero. Lines that would double-count measured bytes
/// (the hardlinked component store) are informational only and are
/// excluded from the balancing sum via <see cref="CountedInBalance"/>.
/// </summary>
public sealed class VolumeAccountingLine
{
    public string Name { get; set; } = string.Empty;
    public long? Bytes { get; set; }
    public string Note { get; set; } = string.Empty;
    public bool CountedInBalance { get; set; } = true;
    public bool IsMeasured => Bytes.HasValue;
}

/// <summary>
/// A receipt that balances: measured lines plus the named
/// <see cref="UnaccountedBytes"/> gap sum exactly to the volume's
/// used space. The gap is never folded into another line to look
/// tidy, and a negative gap (measured lines overlap) is flagged
/// instead of hidden.
/// </summary>
public sealed class VolumeAccountingStatement
{
    public string RootPath { get; set; } = string.Empty;
    public long TotalBytes { get; set; }
    public long FreeBytes { get; set; }
    public long UsedBytes => Math.Max(0, TotalBytes - FreeBytes);
    public List<VolumeAccountingLine> Lines { get; set; } = new();
    public long UnaccountedBytes { get; set; }
    public bool HasNegativeGap => UnaccountedBytes < 0;
    public bool Balances => Lines
        .Where(l => l.CountedInBalance && l.Bytes.HasValue && l.Name != VolumeAccountingService.UnaccountedLineName)
        .Sum(l => l.Bytes!.Value) + UnaccountedBytes == UsedBytes;
}

/// <summary>
/// Answers "the drive says 180 GB used but I can only find 150 GB of
/// files" as an accounting statement: files the scan walked, kernel
/// memory files, the Recycle Bin, shadow copies on the system
/// volume, and whatever remains — named, with the reason where one
/// is known (refused paths, hardlink overlap).
/// </summary>
public static class VolumeAccountingService
{
    public const string UnaccountedLineName = "Unaccounted (system files, reserved space, and anything the walk was refused)";

    public static VolumeAccountingStatement BuildStatement(
        string rootPath,
        long totalBytes,
        long freeBytes,
        IEnumerable<VolumeAccountingLine> lines)
    {
        var statement = new VolumeAccountingStatement
        {
            RootPath = rootPath,
            TotalBytes = totalBytes,
            FreeBytes = freeBytes,
            Lines = lines.ToList(),
        };

        long measuredCounted = statement.Lines
            .Where(l => l.CountedInBalance && l.Bytes.HasValue)
            .Sum(l => l.Bytes!.Value);
        statement.UnaccountedBytes = statement.UsedBytes - measuredCounted;
        statement.Lines.Add(new VolumeAccountingLine
        {
            Name = UnaccountedLineName,
            Bytes = statement.UnaccountedBytes,
            Note = statement.HasNegativeGap
                ? "Measured lines overlap (hardlinks counted by more than one line); the overlap is shown, not hidden."
                : "Everything else the volume reports as used.",
        });
        return statement;
    }

    /// <summary>
    /// Probes one volume. <paramref name="scannedEntries"/> supplies
    /// the file-walk total (typically a folder scan snapshot of the
    /// volume root); without it that line is honestly unknown.
    /// </summary>
    public static VolumeAccountingStatement ProbeVolume(
        string rootPath,
        IReadOnlyList<FolderScanEntry>? scannedEntries = null,
        int scannedRefusedCount = 0)
    {
        string fullRoot = Path.GetFullPath(rootPath);
        string volumeRoot = Path.GetPathRoot(fullRoot) ?? fullRoot;
        var drive = new DriveInfo(volumeRoot);
        long total = drive.TotalSize;
        long free = drive.AvailableFreeSpace;

        var lines = new List<VolumeAccountingLine>();

        if (scannedEntries != null)
        {
            lines.Add(new VolumeAccountingLine
            {
                Name = "Files the scan walked",
                Bytes = scannedEntries.Sum(e => e.SizeBytes),
                Note = scannedRefusedCount > 0
                    ? $"{scannedRefusedCount} paths could not be read and are inside the unaccounted gap."
                    : string.Empty,
            });
        }
        else
        {
            lines.Add(new VolumeAccountingLine
            {
                Name = "Files the scan walked",
                Bytes = null,
                Note = "No scan of this volume was supplied, so this line cannot be measured.",
            });
        }

        lines.Add(ProbeKernelMemoryFiles(volumeRoot));
        lines.Add(ProbeRecycleBin(volumeRoot));

        bool isSystemVolume = string.Equals(
            Path.GetPathRoot(Environment.SystemDirectory) ?? string.Empty,
            volumeRoot,
            StringComparison.OrdinalIgnoreCase);
        if (isSystemVolume)
        {
            lines.Add(ProbeShadowCopies());
            lines.Add(ProbeComponentStore());
        }

        return BuildStatement(volumeRoot, total, free, lines);
    }

    private static VolumeAccountingLine ProbeKernelMemoryFiles(string volumeRoot)
    {
        long sum = 0;
        int found = 0;
        foreach (string name in new[] { "pagefile.sys", "hiberfil.sys", "swapfile.sys" })
        {
            try
            {
                var info = new FileInfo(Path.Combine(volumeRoot, name));
                if (info.Exists)
                {
                    sum += info.Length;
                    found++;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Treated as absent below; the line still reports the
                // files that could be measured.
            }
        }

        return new VolumeAccountingLine
        {
            Name = "Kernel memory files (pagefile, hiberfil, swap)",
            Bytes = sum,
            Note = found == 0 ? "None present on this volume." : $"{found} file(s) present.",
        };
    }

    private static VolumeAccountingLine ProbeRecycleBin(string volumeRoot)
    {
        string bin = Path.Combine(volumeRoot, "$Recycle.Bin");
        if (!Directory.Exists(bin))
        {
            return new VolumeAccountingLine
            {
                Name = "Recycle Bin",
                Bytes = 0,
                Note = "No Recycle Bin folder on this volume.",
            };
        }

        var (bytes, refused) = SumDirectoryBestEffort(bin);
        return new VolumeAccountingLine
        {
            Name = "Recycle Bin",
            Bytes = bytes,
            Note = refused > 0 ? $"{refused} items could not be read (other users' bins)." : string.Empty,
        };
    }

    private static VolumeAccountingLine ProbeShadowCopies()
    {
        try
        {
            var (used, count) = CleanerService.QueryShadowStorageInfo();
            return new VolumeAccountingLine
            {
                Name = "System restore / shadow copies",
                Bytes = used,
                Note = count > 0 ? $"{count} snapshot(s)." : string.Empty,
            };
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return new VolumeAccountingLine
            {
                Name = "System restore / shadow copies",
                Bytes = null,
                Note = "Volume Shadow Copy storage could not be queried.",
            };
        }
    }

    private static VolumeAccountingLine ProbeComponentStore()
    {
        try
        {
            if (CleanerService.TryLoadComponentStoreCache(
                    CleanerService.GetComponentStoreCachePath(),
                    out var analysis,
                    out var measuredUtc) &&
                analysis != null &&
                analysis.HasData)
            {
                return new VolumeAccountingLine
                {
                    Name = "Windows component store (WinSxS)",
                    Bytes = analysis.ActualSizeBytes,
                    CountedInBalance = false,
                    Note = $"Measured {measuredUtc.ToLocalTime():yyyy-MM-dd}. Hardlinked payload is already inside the walked files, so this line is informational and excluded from the balance.",
                };
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // Falls through to the unknown line below.
        }

        return new VolumeAccountingLine
        {
            Name = "Windows component store (WinSxS)",
            Bytes = null,
            CountedInBalance = false,
            Note = "No cached DISM measurement is available.",
        };
    }

    private static (long Bytes, int Refused) SumDirectoryBestEffort(string root)
    {
        long total = 0;
        int refused = 0;
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            string current = pending.Pop();
            try
            {
                foreach (string file in Directory.EnumerateFiles(current))
                {
                    try
                    {
                        total += new FileInfo(file).Length;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        refused++;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                refused++;
            }

            try
            {
                foreach (string sub in Directory.EnumerateDirectories(current))
                {
                    pending.Push(sub);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                refused++;
            }
        }

        return (total, refused);
    }

    /// <summary>Renders the statement as a plain-text receipt.</summary>
    public static string FormatReceipt(VolumeAccountingStatement statement)
    {
        ArgumentNullException.ThrowIfNull(statement);
        var lines = new List<string>
        {
            $"{statement.RootPath} — {FormatBytes(statement.TotalBytes)} total, {FormatBytes(statement.FreeBytes)} free, {FormatBytes(statement.UsedBytes)} used",
            string.Empty,
        };

        foreach (var line in statement.Lines)
        {
            string value = line.Bytes.HasValue ? FormatBytes(line.Bytes.Value) : "unknown";
            string counted = line.CountedInBalance ? string.Empty : " (not counted in balance)";
            string note = line.Note.Length > 0 ? $" — {line.Note}" : string.Empty;
            lines.Add($"{line.Name}: {value}{counted}{note}");
        }

        return string.Join("\n", lines);
    }

    private static string FormatBytes(long bytes)
    {
        string sign = bytes < 0 ? "-" : string.Empty;
        long absolute = Math.Abs(bytes);
        string[] units = { "B", "KiB", "MiB", "GiB", "TiB" };
        double value = absolute;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024d;
            unit++;
        }

        string number = unit == 0
            ? absolute.ToString(CultureInfo.InvariantCulture)
            : value.ToString("0.0", CultureInfo.InvariantCulture);
        return $"{sign}{number} {units[unit]}";
    }
}
