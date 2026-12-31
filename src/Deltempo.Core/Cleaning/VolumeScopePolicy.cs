using System;
using System.Collections.Generic;
using System.IO;
using WinTempCleaner.Core.Safety;

namespace WinTempCleaner.Core.Cleaning;

/// <summary>
/// Neutral volume-root containment policy shared by the planner, the cleaner and AI Clean.
/// Keeps every scan, plan and execution root inside the drive the user explicitly selected.
/// </summary>
public static class VolumeScopePolicy
{
    /// <summary>
    /// Accepts only a mounted drive root such as <c>C:\</c> or <c>D:\</c> (drive-relative
    /// <c>C:</c> is normalized to <c>C:\</c>). Subdirectories and UNC paths are rejected.
    /// </summary>
    public static bool TryNormalizeVolumeRoot(string? volumeRoot, out string normalizedRoot)
    {
        normalizedRoot = string.Empty;
        if (string.IsNullOrWhiteSpace(volumeRoot))
        {
            return false;
        }

        string candidate = volumeRoot.Trim();
        if (candidate.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            candidate = candidate[4..];
        }

        if (candidate.Length == 2 && char.IsLetter(candidate[0]) && candidate[1] == ':')
        {
            candidate += Path.DirectorySeparatorChar;
        }

        string full = PathSecurity.NormalizeCanonicalPath(candidate);
        if (string.IsNullOrEmpty(full) || PathSecurity.IsNetworkOrUncPath(full))
        {
            return false;
        }

        string? root = Path.GetPathRoot(full);
        if (string.IsNullOrEmpty(root))
        {
            return false;
        }

        string canonicalRoot = PathSecurity.NormalizeCanonicalPath(root);
        if (string.IsNullOrEmpty(canonicalRoot))
        {
            return false;
        }

        // The input must BE the volume root, not a directory below it.
        if (!string.Equals(full, canonicalRoot, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        normalizedRoot = canonicalRoot;
        return true;
    }

    /// <summary>
    /// True when <paramref name="path"/> is on the selected volume. Uses canonical path
    /// containment so <c>C:\Temp\..\..\D:\x</c> and similar aliases cannot escape, and
    /// compares drive roots rather than raw string prefixes.
    /// </summary>
    public static bool IsPathOnVolume(string? path, string? volumeRoot)
    {
        if (!TryNormalizeVolumeRoot(volumeRoot, out string normalizedRoot) ||
            string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        string canonicalPath = PathSecurity.NormalizeCanonicalPath(path);
        if (string.IsNullOrEmpty(canonicalPath) || PathSecurity.IsNetworkOrUncPath(canonicalPath))
        {
            return false;
        }

        return PathSecurity.IsSubpathOfCanonical(canonicalPath, normalizedRoot);
    }

    /// <summary>
    /// Filters resolved scope directories to the selected volume, preserving order and
    /// removing duplicates case-insensitively.
    /// </summary>
    public static List<string> FilterDirectoriesForVolume(IEnumerable<string>? directories, string? volumeRoot)
    {
        var filtered = new List<string>();
        if (directories is null || !TryNormalizeVolumeRoot(volumeRoot, out _))
        {
            return filtered;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string directory in directories)
        {
            if (!IsPathOnVolume(directory, volumeRoot))
            {
                continue;
            }

            string canonical = PathSecurity.NormalizeCanonicalPath(directory);
            if (string.IsNullOrEmpty(canonical) || !seen.Add(canonical))
            {
                continue;
            }

            // A junction/symlink anywhere on the directory path means operations under the
            // lexical path actually act on the link target, which can live on another volume
            // (or outside the selected scope altogether).
            if (PathSecurity.HasReparsePointComponent(canonical))
            {
                continue;
            }

            filtered.Add(canonical);
        }

        return filtered;
    }

    /// <summary>
    /// True when <paramref name="candidatePath"/> is contained by at least one canonical
    /// allowlisted root. Used by plan validation in addition to the volume check.
    /// </summary>
    public static bool IsPathInsideAnyRoot(string? candidatePath, IEnumerable<string>? allowedRoots)
    {
        if (string.IsNullOrWhiteSpace(candidatePath) || allowedRoots is null)
        {
            return false;
        }

        string canonicalCandidate = PathSecurity.NormalizeCanonicalPath(candidatePath);
        if (string.IsNullOrEmpty(canonicalCandidate))
        {
            return false;
        }

        foreach (string root in allowedRoots)
        {
            string canonicalRoot = PathSecurity.NormalizeCanonicalPath(root);
            if (string.IsNullOrEmpty(canonicalRoot))
            {
                continue;
            }

            if (PathSecurity.IsSubpathOfCanonical(canonicalCandidate, canonicalRoot))
            {
                return true;
            }
        }

        return false;
    }
}
