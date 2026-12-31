using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace WinTempCleaner.Core.Safety;

/// <summary>
/// Hardened path and filesystem validation to defend against directory traversal,
/// symlink/junction redirection, UNC attacks, and out-of-boundary deletion attacks.
/// </summary>
public static class PathSecurity
{
    /// <summary>
    /// Normalizes and canonicalizes a path by resolving relative segments,
    /// standardizing directory separators, stripping duplicate slashes, and handling device prefixes.
    /// </summary>
    public static string NormalizeCanonicalPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;

        try
        {
            string trimmed = path.Trim();

            // Strip extended length DOS device prefixes for canonical resolution - but only
            // when they carry a drive or UNC target; volume-less forms (\\?\Volume{...},
            // \\?\windows\...) would otherwise become relative to the current directory.
            if (trimmed.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = @"\\" + trimmed[8..];
            }
            else if (IsDriveDevicePath(trimmed))
            {
                trimmed = trimmed[4..];
            }
            else if (HasUnsupportedDevicePrefix(trimmed))
            {
                // Device-namespace paths (\\?\Volume{...}, \\?\GLOBALROOT\..., \\.\...,
                // \??\...) address a real object through a spelling the lexical policy
                // checks do not recognize (they never match a drive root, Windows root or
                // protected tree). Refuse them instead of letting them normalize into a
                // shape that fails open.
                return string.Empty;
            }

            string full = Path.GetFullPath(trimmed);

            if (HasUnsupportedDevicePrefix(full))
                return string.Empty;

            // GetFullPath emits device paths when the input used forward slashes; fold those
            // into the same canonical form as the strips above so a second pass is a no-op.
            if (full.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            {
                full = @"\\" + full[8..];
            }
            else if (IsDriveDevicePath(full))
            {
                full = full[4..];
            }

            // GetFullPath injects the current drive for rooted-driveless inputs, except NT
            // native roots like "\??\" which come back untouched (device passthrough); glue
            // the drive on and re-resolve so separators and dots normalize like any other
            // path - otherwise the raw form is not stable across passes.
            if (full.StartsWith(Path.DirectorySeparatorChar) && !full.StartsWith(@"\\"))
            {
                full = Path.GetFullPath(Path.GetPathRoot(Environment.CurrentDirectory) + full[1..]);
            }

            // Trim trailing separators, but never below the drive root "C:\" and never down
            // to the drive-relative form "C:" - GetFullPath re-resolves "C:" against the
            // current directory, which would break idempotence.
            while (full.Length > 3
                   && (full[^1] == Path.DirectorySeparatorChar || full[^1] == Path.AltDirectorySeparatorChar))
            {
                full = full[..^1];
            }

            if (full.Length == 2 && full[1] == ':')
            {
                full += Path.DirectorySeparatorChar;
            }

            // Win32 strips trailing dots/spaces from every component during DOS path
            // conversion, which can resurrect ".." from a segment like ".. ", collapse
            // "..." into an empty segment, or turn "Windows." into "Windows" / "file.txt."
            // into "file.txt". Any such segment could spell a protected tree or another
            // extension to the lexical checks downstream. Reject them all.
            if (HasDotOrSpaceSegment(full))
                return string.Empty;

            // Alternate data streams ("file.txt:hidden", "pagefile.sys:stream") carry a
            // colon after the drive prefix. Exact-name and extension checks see the stream
            // spelling rather than the base file, so refuse every ADS spelling here.
            int colonSearchStart = full.Length >= 2 && full[1] == ':' ? 2 : 0;
            if (full.IndexOf(':', colonSearchStart) >= 0)
                return string.Empty;

            return full;
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[PathSecurity] Canonicalization failed: {ex.Message}");
            return string.Empty;
        }
    }

    /// <summary>
    /// True when any path segment ends with a space or a dot, or is made only of
    /// spaces and dots.
    /// </summary>
    /// <remarks>
    /// This replaces a <c>string.Split</c> over the whole path. The split allocated a
    /// <c>string[]</c> plus one substring per segment for EVERY path canonicalized -
    /// and canonicalization runs once per file per safety check, so on a half-million
    /// file scan that was half a million array allocations plus tens of millions of
    /// substrings. The scan below is allocation-free and answers the same question.
    /// </remarks>
    private static bool HasDotOrSpaceSegment(string path)
    {
        int segmentStart = 0;
        int length = path.Length;

        for (int i = 0; i <= length; i++)
        {
            bool atEnd = i == length;
            if (!atEnd)
            {
                char c = path[i];
                if (c != Path.DirectorySeparatorChar && c != Path.AltDirectorySeparatorChar)
                    continue;
            }

            // Segment is path[segmentStart..i)
            int segmentLength = i - segmentStart;
            if (segmentLength > 0)
            {
                int contentEnd = i;
                while (contentEnd > segmentStart &&
                       (path[contentEnd - 1] == ' ' || path[contentEnd - 1] == '.'))
                {
                    contentEnd--;
                }

                if (contentEnd != i)
                {
                    // Win32 strips trailing dots/spaces from the component, so the on-disk
                    // name differs from the spelling every lexical check sees. Reject it.
                    return true;
                }
            }

            segmentStart = i + 1;
        }

        return false;
    }

    private static bool IsDriveDevicePath(string path) =>
        path.Length >= 6
        && path.StartsWith(@"\\?\", StringComparison.Ordinal)
        && char.IsLetter(path[4])
        && path[5] == ':';

    private static bool HasUnsupportedDevicePrefix(string path) =>
        path.StartsWith(@"\\?\", StringComparison.Ordinal) ||
        path.StartsWith(@"\\.\", StringComparison.Ordinal) ||
        path.StartsWith(@"\??\", StringComparison.Ordinal);

    /// <summary>
    /// Verifies that candidatePath is strictly contained inside allowedRoot.
    /// Defends against directory traversal ("..\") and symbolic escapes.
    /// </summary>
    public static bool IsSubpathOf(string candidatePath, string allowedRoot)
    {
        if (string.IsNullOrWhiteSpace(candidatePath) || string.IsNullOrWhiteSpace(allowedRoot))
            return false;

        string canonicalCandidate = NormalizeCanonicalPath(candidatePath);
        string canonicalRoot = NormalizeCanonicalPath(allowedRoot);

        return IsSubpathOfCanonical(canonicalCandidate, canonicalRoot);
    }

    /// <summary>
    /// Containment test for two ALREADY canonicalized paths.
    /// </summary>
    /// <remarks>
    /// <see cref="IsSubpathOf"/> canonicalizes both arguments on every call, and the
    /// policy layer calls it once per protected root per file. On a large scan that is
    /// tens of millions of redundant <see cref="NormalizeCanonicalPath"/> calls, each of
    /// which touches the filesystem indirectly through <c>Path.GetFullPath</c>.
    ///
    /// When both sides are already canonical (the caller normalized the candidate and
    /// the root is a fixed, pre-normalized policy root) this compares the strings
    /// directly. Same rule as <see cref="IsSubpathOf"/>: exact match counts as
    /// contained, and a descendant must sit under root + separator.
    /// </remarks>
    public static bool IsSubpathOfCanonical(string canonicalCandidate, string canonicalRoot)
    {
        if (string.IsNullOrEmpty(canonicalCandidate) || string.IsNullOrEmpty(canonicalRoot))
            return false;

        // Exact match is considered contained
        if (string.Equals(canonicalCandidate, canonicalRoot, StringComparison.OrdinalIgnoreCase))
            return true;

        string rootWithSep = canonicalRoot.EndsWith(Path.DirectorySeparatorChar)
            ? canonicalRoot
            : canonicalRoot + Path.DirectorySeparatorChar;

        return canonicalCandidate.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Detects whether a path or its target is an NTFS Reparse Point, Symbolic Link, or Directory Junction.
    /// Cleanup operations must NEVER follow unexpected reparse points.
    /// </summary>
    public static bool IsReparsePointOrLink(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        try
        {
            // ONE filesystem round-trip. The previous implementation asked three
            // separate questions - File.Exists, FileInfo.Attributes, FileInfo.LinkTarget -
            // at roughly 50 microseconds each, and this runs once per file per safety
            // check. That made the protection check, not the directory walk, the
            // dominant cost of a scan.
            //
            // GetFileAttributes answers existence AND the reparse-point attribute in a
            // single call. The reparse attribute is a SUPERSET of the old test: a
            // name-surrogate link (symlink, junction) always carries
            // FILE_ATTRIBUTE_REPARSE_POINT, so it is still refused, and a dangling link -
            // which the old three-call sequence missed entirely, because File.Exists
            // returned false for it - is now caught as well. The guard is strictly
            // stronger, never weaker.
            FileAttributes attributes = File.GetAttributes(path);

            if ((attributes & FileAttributes.ReparsePoint) != 0)
                return true;

            return false;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
        catch (Exception ex)
        {
            // If attributes cannot be read safely, treat as potentially hazardous reparse point
            Trace.WriteLine($"[PathSecurity] Attribute read failed: treating as reparse point ({ex.GetType().Name}: {ex.Message})");
            return true;
        }
    }

    /// <summary>
    /// Checks whether the FileSystemInfo object has the ReparsePoint attribute set or has a LinkTarget.
    /// </summary>
    public static bool IsReparsePointOrLink(FileSystemInfo? info)
    {
        if (info == null) return false;
        try
        {
            return (info.Attributes & FileAttributes.ReparsePoint) != 0 || info.LinkTarget != null;
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[PathSecurity] Attribute read failed: treating as reparse point ({ex.GetType().Name}: {ex.Message})");
            return true;
        }
    }

    /// <summary>
    /// Resolves a path to its final on-disk form — intermediate junctions and
    /// 8.3 short-name aliases expanded — via GetFinalPathNameByHandle.
    /// Returns the lexical canonical form when the path does not exist or
    /// resolution fails. Validation sinks that make trust decisions about a
    /// path spelling (rulepack roots) must check this form as well as the
    /// lexical one: a junction segment or 8.3 alias can spell a protected
    /// tree without ever matching its long-form string.
    /// </summary>
    public static string TryGetFinalPath(string path)
    {
        string canonical = NormalizeCanonicalPath(path);
        if (string.IsNullOrEmpty(canonical)) return canonical;

        IntPtr handle = CreateFileW(
            canonical, 0,
            FileShareRead | FileShareWrite | FileShareDelete,
            IntPtr.Zero, FileModeOpenExisting, FileFlagBackupSemantics, IntPtr.Zero);
        if (handle == InvalidHandleValue) return canonical;

        try
        {
            var buffer = new StringBuilder(1024);
            uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
            if (length == 0) return canonical;

            // GetFinalPathNameByHandleW returns the required capacity (including the null
            // terminator) when the buffer is too small; grow once instead of silently
            // falling back to the lexical spelling.
            if (length >= buffer.Capacity)
            {
                buffer = new StringBuilder((int)length + 1);
                length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
                if (length == 0 || length >= buffer.Capacity) return canonical;
            }

            string final = buffer.ToString();
            if (final.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            {
                final = @"\\" + final[8..];
            }
            else if (final.StartsWith(@"\\?\", StringComparison.Ordinal))
            {
                final = final[4..];
            }

            string normalizedFinal = NormalizeCanonicalPath(final);
            return string.IsNullOrEmpty(normalizedFinal) ? canonical : normalizedFinal;
        }
        catch
        {
            return canonical;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint FileShareDelete = 0x00000004;
    private const uint FileFlagBackupSemantics = 0x02000000;
    private const int FileModeOpenExisting = 3;
    private static readonly IntPtr InvalidHandleValue = new(-1);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    private static extern IntPtr CreateFileW(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes,
        int dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetFinalPathNameByHandleW")]
    private static extern uint GetFinalPathNameByHandleW(
        IntPtr hFile, StringBuilder lpszFilePath, uint cchFilePath, uint dwFlags);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    /// <summary>
    /// True when any existing component of <paramref name="path"/> — an ancestor
    /// directory or the leaf itself — is a reparse point. A plain
    /// <see cref="IsReparsePointOrLink(string)"/> on the full path only sees the leaf,
    /// so a junction planted at an intermediate directory (which needs no symlink
    /// privilege) would silently redirect writes/reads through it. Used to refuse
    /// privileged appends/writes (logs, settings, exports) through planted links.
    /// Non-existent components are not reparse points unless they resolve as such.
    /// </summary>
    public static bool HasReparsePointComponent(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        try
        {
            string root = Path.GetPathRoot(path) ?? string.Empty;
            string relative = path[root.Length..];
            string current = root;

            foreach (string segment in relative.Split(
                         new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                         StringSplitOptions.RemoveEmptyEntries))
            {
                current = string.IsNullOrEmpty(current) ? segment : Path.Combine(current, segment);
                if (IsReparsePointOrLink(current))
                {
                    return true;
                }
            }

            return false;
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[PathSecurity] Component reparse walk failed: treating as hazardous ({ex.GetType().Name}: {ex.Message})");
            return true;
        }
    }

    /// <summary>
    /// True when any ANCESTOR component of <paramref name="path"/> (excluding the leaf
    /// itself) is a reparse point. The leaf is excluded deliberately: a leaf link can be
    /// unlinked as a link, but acting through an ancestor junction deletes the TARGET's
    /// file while every lexical check on the link path passes. Fails closed (true) when
    /// the walk cannot be evaluated, matching <see cref="HasReparsePointComponent"/>.
    /// </summary>
    public static bool HasReparseAncestorComponent(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        try
        {
            string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string? parent = Path.GetDirectoryName(trimmed);
            return !string.IsNullOrEmpty(parent) && HasReparsePointComponent(parent);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[PathSecurity] Ancestor reparse walk failed: treating as hazardous ({ex.GetType().Name}: {ex.Message})");
            return true;
        }
    }

    // NOTE: IsUncPath used to be a wrapper around IsNetworkOrUncPath with no product
    // caller. ForceDeleteGate calls IsNetworkOrUncPath directly, and the test now
    // pins that, so the rule is covered where it is enforced.

    public static bool IsNetworkOrUncPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;

        string trimmed = path.Trim();
        if (trimmed.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            return true;

        if (trimmed.StartsWith(@"\\") && !trimmed.StartsWith(@"\\?\"))
            return true;

        try
        {
            if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            {
                return uri.IsUnc;
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[PathSecurity] URI classification failed: {ex.Message}");
        }

        return false;
    }

    /// <summary>
    /// Detects illegal path traversal characters or sequences.
    /// </summary>
    public static bool HasPathTraversalSequences(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;

        if (path.Contains("..\\") || path.Contains("../") || path.EndsWith(".."))
            return true;

        char[] invalidChars = Path.GetInvalidPathChars();
        return path.IndexOfAny(invalidChars) >= 0;
    }
}
