using System;
using System.Collections.Generic;
using System.Buffers.Binary;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace WinTempCleaner.Services;

/// <summary>
/// Optional turbo enumeration of a volume through the NTFS USN
/// journal (<c>FSCTL_ENUM_USN_DATA</c>): the filesystem's own file
/// table instead of directory-by-directory stat calls. Requires
/// administrator rights and an NTFS volume; every failure mode is
/// reported as unavailable rather than guessed around.
/// </summary>
public static class MftEnumerationService
{
    private const uint FSCTL_ENUM_USN_DATA = 0x000900B3;
    private const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;
    private const uint FILE_ATTRIBUTE_REPARSE_POINT = 0x00000400;

    [StructLayout(LayoutKind.Sequential)]
    private struct MFT_ENUM_DATA_V0
    {
        public ulong StartFileReferenceNumber;
        public ulong LowUsn;
        public ulong HighUsn;
    }

    /// <summary>
    /// One parsed USN_RECORD_V2 (packed wire layout - see <see cref="ParseUsnChunk"/>).
    /// </summary>
    internal sealed class UsnParsedRecord
    {
        public ulong FileReferenceNumber;
        public ulong ParentFileReferenceNumber;
        public long TimeStamp;
        public uint Reason;
        public uint FileAttributes;
        public string Name = string.Empty;
    }

    /// <summary>
    /// Parses one FSCTL_ENUM_USN_DATA output chunk. Empirical layout (verified against
    /// a live NTFS volume): an 8-byte next-start-FRN qword, then packed
    /// USN_RECORD_V2 structures with a 60-byte fixed header:
    /// RecordLength u32@0, MajorVersion u16@4, MinorVersion u16@6,
    /// FileReferenceNumber u64@8, ParentFileReferenceNumber u64@16, Usn u64@24,
    /// TimeStamp i64@32, Reason u32@40, SourceInfo u32@44, SecurityId u32@48,
    /// FileAttributes u32@52, FileNameLength u16@56, FileNameOffset u16@58,
    /// UTF-16LE name at recordStart+FileNameOffset (60 in practice).
    ///
    /// Turbo scan never worked before: records were read from offset 16 (skipping
    /// into the first record), the USN bounds were 0..u64.MaxValue (the FS returns
    /// instant EOF outside the journal's valid range), the start FRN was 0 (also
    /// instant EOF - the NTFS root directory is FRN 5), and the volume handle path
    /// was a UNC string instead of \\.\X:. Fallback to the normal walk hid all of it.
    /// Only MajorVersion 2 records are parsed; anything else is skipped by
    /// RecordLength or stops the chunk. Internal so tests can pin the layout.
    /// </summary>
    internal static (ulong NextStart, List<UsnParsedRecord> Records) ParseUsnChunk(ReadOnlySpan<byte> chunk)
    {
        var records = new List<UsnParsedRecord>();
        if (chunk.Length < 8)
        {
            return (0, records);
        }

        ulong nextStart = BinaryPrimitives.ReadUInt64LittleEndian(chunk);
        int offset = 8;

        while (offset + 60 <= chunk.Length)
        {
            uint recordLength = BinaryPrimitives.ReadUInt32LittleEndian(chunk.Slice(offset));
            // Compare in ulong: a corrupt recordLength above int.MaxValue would overflow
            // offset + (int)recordLength to negative and bypass the bounds check.
            if (recordLength < 60 || (ulong)offset + recordLength > (ulong)chunk.Length)
            {
                break;
            }

            ushort majorVersion = BinaryPrimitives.ReadUInt16LittleEndian(chunk.Slice(offset + 4));
            if (majorVersion == 2)
            {
                ushort nameLength = BinaryPrimitives.ReadUInt16LittleEndian(chunk.Slice(offset + 56));
                ushort nameOffset = BinaryPrimitives.ReadUInt16LittleEndian(chunk.Slice(offset + 58));
                string name = string.Empty;
                long nameStart = (long)offset + nameOffset;
                if (nameLength > 0 && nameOffset >= 60 &&
                    nameStart + nameLength <= offset + recordLength &&
                    nameStart + nameLength <= chunk.Length)
                {
                    name = System.Text.Encoding.Unicode.GetString(
                        chunk.Slice((int)nameStart, nameLength));
                }

                records.Add(new UsnParsedRecord
                {
                    FileReferenceNumber = BinaryPrimitives.ReadUInt64LittleEndian(chunk.Slice(offset + 8)),
                    ParentFileReferenceNumber = BinaryPrimitives.ReadUInt64LittleEndian(chunk.Slice(offset + 16)),
                    TimeStamp = BinaryPrimitives.ReadInt64LittleEndian(chunk.Slice(offset + 32)),
                    Reason = BinaryPrimitives.ReadUInt32LittleEndian(chunk.Slice(offset + 40)),
                    FileAttributes = BinaryPrimitives.ReadUInt32LittleEndian(chunk.Slice(offset + 52)),
                    Name = name,
                });
            }

            offset += (int)recordLength;
        }

        return (nextStart, records);
    }

    private sealed class RawEntry
    {
        public ulong Id;
        public ulong ParentId;
        public string Name = string.Empty;
        public long Size;
        public DateTime LastWriteUtc;
        public bool IsDirectory;
        public bool IsReparse;
    }

    /// <summary>
    /// True when this process runs elevated and the volume root is
    /// NTFS — the two preconditions for a $MFT/USN walk.
    /// </summary>
    public static bool IsAvailableFor(string volumeRoot)
    {
        try
        {
            if (!ElevationService.IsRunAsAdmin())
            {
                return false;
            }

            string root = Path.GetPathRoot(Path.GetFullPath(volumeRoot)) ?? volumeRoot;
            var drive = new DriveInfo(root);
            return drive.IsReady &&
                string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    public static bool TryScanFolder(
        string rootPath,
        out FolderScanSnapshot? snapshot,
        out string unavailableReason,
        CancellationToken cancellationToken = default)
    {
        snapshot = null;
        unavailableReason = string.Empty;

        if (!ElevationService.IsRunAsAdmin())
        {
            unavailableReason = "Administrator rights are required for $MFT enumeration.";
            return false;
        }

        string fullRoot;
        try
        {
            fullRoot = Path.GetFullPath(rootPath);
        }
        catch (Exception ex) when (ex is ArgumentException or PathTooLongException)
        {
            unavailableReason = ex.Message;
            return false;
        }

        if (!Directory.Exists(fullRoot))
        {
            unavailableReason = "Folder does not exist.";
            return false;
        }

        string volumeRoot = Path.GetPathRoot(fullRoot) ?? fullRoot;
        try
        {
            var drive = new DriveInfo(volumeRoot);
            if (!drive.IsReady || !string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
            {
                unavailableReason = "Turbo enumeration requires an NTFS volume.";
                return false;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            unavailableReason = ex.Message;
            return false;
        }

        try
        {
            snapshot = ScanVolumeViaUsn(fullRoot, volumeRoot, cancellationToken);
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException)
        {
            unavailableReason = ex.Message;
            snapshot = null;
            return false;
        }
    }

    public static async Task<FolderScanSnapshot> ScanFolderTurboAsync(
        string rootPath,
        CancellationToken cancellationToken = default,
        bool requireTurbo = false)
    {
        return await Task.Run(() =>
        {
            if (TryScanFolder(rootPath, out var snapshot, out string reason, cancellationToken))
            {
                return snapshot!;
            }

            if (requireTurbo)
            {
                throw new InvalidOperationException(reason);
            }

            return FolderScanHistoryService.ScanFolderAsync(rootPath, cancellationToken)
                .GetAwaiter().GetResult();
        }, cancellationToken).ConfigureAwait(false);
    }

    private static FolderScanSnapshot ScanVolumeViaUsn(string fullRoot, string volumeRoot, CancellationToken ct = default)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        string volumeHandlePath = volumeRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        using var handle = CreateFileHandle(volumeHandlePath);
        if (handle.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Opening the volume for USN enumeration failed.");
        }

        var all = new Dictionary<ulong, RawEntry>();
        var recordBuffer = new byte[64 * 1024];

        // FSCTL_ENUM_USN_DATA returns instant EOF (ERROR_HANDLE_EOF) when HighUsn
        // exceeds the journal's MaxUsn or the start FRN is 0 - verified empirically
        // against a live volume. The working combination is: start at the NTFS root
        // directory (FRN 5), bounds = journal LowestValidUsn..MaxUsn (the full MFT,
        // so parent chains for path reconstruction are complete).
        var (lowUsn, highUsn) = QueryUsnJournalBounds(handle);
        var enumData = new MFT_ENUM_DATA_V0 { StartFileReferenceNumber = 5, LowUsn = lowUsn, HighUsn = highUsn };
        int dataSize = Marshal.SizeOf<MFT_ENUM_DATA_V0>();

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            IntPtr dataPtr = Marshal.AllocHGlobal(dataSize);
            try
            {
                Marshal.StructureToPtr(enumData, dataPtr, false);
                bool ok = DeviceIoControl(
                    handle,
                    FSCTL_ENUM_USN_DATA,
                    dataPtr,
                    dataSize,
                    recordBuffer,
                    recordBuffer.Length,
                    out uint bytesReturned,
                    IntPtr.Zero);
                int error = ok ? 0 : Marshal.GetLastWin32Error();
                if (!ok)
                {
                    if (error == 38)
                    {
                        break;
                    }

                    throw new Win32Exception(error, "FSCTL_ENUM_USN_DATA failed.");
                }

                if (bytesReturned < 8)
                {
                    break;
                }

                var (nextStart, parsedRecords) = ParseUsnChunk(recordBuffer.AsSpan(0, (int)bytesReturned));
                foreach (var record in parsedRecords)
                {
                    ct.ThrowIfCancellationRequested();
                    // FSCTL_ENUM_USN_DATA returns one current record per file. Do not filter
                    // on USN Reason bits (the previous constant was actually RENAME_NEW_NAME);
                    // later records for the same FRN simply overwrite earlier ones.
                    all[record.FileReferenceNumber] = new RawEntry
                    {
                        Id = record.FileReferenceNumber,
                        ParentId = record.ParentFileReferenceNumber,
                        Name = record.Name,
                        Size = 0,
                        LastWriteUtc = DateTime.FromFileTimeUtc(record.TimeStamp),
                        IsDirectory = (record.FileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0,
                        IsReparse = (record.FileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) != 0,
                    };
                }

                if (nextStart == enumData.StartFileReferenceNumber)
                {
                    break;
                }

                enumData.StartFileReferenceNumber = nextStart;
            }
            finally
            {
                Marshal.FreeHGlobal(dataPtr);
            }
        }

        // File sizes are not in the USN record; fill them from the
        // assembled paths (directories still need no stat).
        var snapshot = new FolderScanSnapshot
        {
            RootPath = fullRoot,
            CreatedUtc = DateTime.UtcNow,
        };

        foreach (var entry in all.Values)
        {
            ct.ThrowIfCancellationRequested();
            if (entry.IsDirectory)
            {
                continue;
            }

            string? fullPath = ReconstructPath(entry, all, volumeRoot);
            if (fullPath == null)
            {
                snapshot.RefusedCount++;
                if (snapshot.RefusedPaths.Count < 50)
                {
                    snapshot.RefusedPaths.Add(volumeRoot + entry.Name);
                }

                continue;
            }

            if (!IsUnderRoot(fullPath, fullRoot))
            {
                continue;
            }

            if (entry.IsReparse)
            {
                snapshot.RefusedCount++;
                if (snapshot.RefusedPaths.Count < 50)
                {
                    snapshot.RefusedPaths.Add(fullPath);
                }

                continue;
            }

            long size = 0;
            DateTime lastAccess = entry.LastWriteUtc;
            try
            {
                var info = new FileInfo(fullPath);
                if (!info.Exists)
                {
                    // Removed between the MFT snapshot and the stat: do not record a
                    // phantom zero-byte entry.
                    continue;
                }

                size = info.Length;
                lastAccess = info.LastAccessTimeUtc;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                snapshot.RefusedCount++;
                continue;
            }

            snapshot.Entries.Add(new FolderScanEntry
            {
                RelativePath = Path.GetRelativePath(fullRoot, fullPath),
                SizeBytes = size,
                LastWriteUtc = entry.LastWriteUtc,
                LastAccessUtc = lastAccess,
            });
            snapshot.TotalBytes += size;
        }

        snapshot.Entries.Sort((a, b) => string.Compare(a.RelativePath, b.RelativePath, StringComparison.OrdinalIgnoreCase));
        snapshot.Entries = snapshot.Entries
            .GroupBy(e => e.RelativePath, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(e => e.RelativePath, StringComparer.OrdinalIgnoreCase)
            .ToList();
        snapshot.FileCount = snapshot.Entries.Count;
        snapshot.TotalBytes = snapshot.Entries.Sum(e => e.SizeBytes);
        stopwatch.Stop();
        snapshot.ScanDurationMs = stopwatch.ElapsedMilliseconds;
        return snapshot;
    }

    private static string? ReconstructPath(RawEntry entry, Dictionary<ulong, RawEntry> all, string volumeRoot)
    {
        var parts = new List<string>();
        var current = entry;
        int guard = 0;
        while (current != null && guard++ < 256)
        {
            if (current.Name.Length == 0)
            {
                return null;
            }

            parts.Add(current.Name);
            if (!all.TryGetValue(current.ParentId, out var parent))
            {
                // A missing parent means the chain is incomplete and the relative path would
                // be truncated onto the volume root (e.g. C:\file). Never return a guess that
                // could point at a different real file.
                return null;
            }

            if (parent.ParentId == parent.Id)
            {
                break;
            }

            current = parent;
        }

        if (guard >= 256)
        {
            return null;
        }

        parts.Reverse();
        string relative = string.Join(Path.DirectorySeparatorChar.ToString(), parts);
        try
        {
            // GetFullPath collapses the root record's "." segment ("C:\.\Users\...")
            // which would otherwise fail every IsUnderRoot prefix check downstream.
            return Path.GetFullPath(Path.Combine(volumeRoot, relative));
        }
        catch (Exception ex) when (ex is ArgumentException or PathTooLongException)
        {
            return null;
        }
    }

    private static bool IsUnderRoot(string fullPath, string fullRoot)
    {
        string root = fullRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return string.Equals(fullPath, root, StringComparison.OrdinalIgnoreCase) ||
            fullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private const uint FSCTL_QUERY_USN_JOURNAL = 0x000900F4;

    /// <summary>
    /// Reads USN_JOURNAL_DATA_V0 and returns the (FirstUsn, MaxUsn) bounds the
    /// enumeration must stay inside. Throws Win32Exception when the journal cannot
    /// be queried (no journal, access denied) - the caller reports turbo unavailable.
    /// </summary>
    private static (ulong LowUsn, ulong HighUsn) QueryUsnJournalBounds(SafeFileHandle handle)
    {
        // USN_JOURNAL_DATA_V0: JournalID@0, FirstUsn@8, NextUsn@16, LowestValidUsn@24,
        // MaxUsn@32, MaximumSize@40, AllocationDelta@48 (all 8-byte fields, 56 total).
        // Enumeration bounds are LowestValidUsn..MaxUsn: a HighUsn above MaxUsn (e.g.
        // u64.MaxValue) makes FSCTL_ENUM_USN_DATA return instant EOF.
        byte[] buffer = new byte[56];
        bool ok = DeviceIoControl(handle, FSCTL_QUERY_USN_JOURNAL, IntPtr.Zero, 0, buffer, buffer.Length, out uint returned, IntPtr.Zero);
        if (!ok || returned < 56)
        {
            throw new Win32Exception(
                ok ? 87 : Marshal.GetLastWin32Error(),
                "FSCTL_QUERY_USN_JOURNAL failed; the volume has no queryable USN journal.");
        }

        ulong lowestValidUsn = BinaryPrimitives.ReadUInt64LittleEndian(buffer.AsSpan(24));
        ulong maxUsn = BinaryPrimitives.ReadUInt64LittleEndian(buffer.AsSpan(32));
        if (maxUsn <= lowestValidUsn)
        {
            throw new InvalidOperationException("USN journal reports an empty valid USN range.");
        }

        return (lowestValidUsn, maxUsn);
    }

    private static SafeFileHandle CreateFileHandle(string volumePath)
    {
        // Volume device path: \\.\C: (the previous construction produced \\C:\ -
        // a UNC path to a host literally named "C:" - so the open always failed
        // and turbo enumeration never ran anywhere).
        return CreateFile(
            @"\\.\" + volumePath,
            0x80000000,
            FileShare.ReadWrite | FileShare.Delete,
            IntPtr.Zero,
            FileMode.Open,
            0,
            IntPtr.Zero);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(
        string lpFileName,
        uint dwDesiredAccess,
        FileShare dwShareMode,
        IntPtr lpSecurityAttributes,
        FileMode dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        IntPtr lpInBuffer,
        int nInBufferSize,
        byte[] lpOutBuffer,
        int nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);
}
