using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WinTempCleaner.Services;

/// <summary>One credential-named file found outside the folder it belongs in.</summary>
public sealed class MisplacedCredential
{
    public string RelativePath { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string MatchedBy { get; set; } = string.Empty;
}

public sealed class MisplacedCredentialMoveResult
{
    public bool Success { get; set; }
    public string? DestinationPath { get; set; }
    public string Detail { get; set; } = string.Empty;
}

/// <summary>
/// Finds keys and credentials sitting outside the folder they belong
/// in — an <c>id_rsa</c> in Downloads, a <c>.env</c> in a shared
/// folder — matched on NAME AND LOCATION ONLY. No file is ever
/// opened: contents are not read, stored, or shown, and there is
/// deliberately no delete operation anywhere in this service. The
/// single remedy is a rename into the credential's home folder.
/// </summary>
public static class MisplacedCredentialService
{
    private static readonly HashSet<string> CredentialFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "id_rsa",
        "id_ed25519",
        "id_ecdsa",
        "id_dsa",
        ".env",
        ".htpasswd",
        "wallet.dat",
    };

    private static readonly HashSet<string> CredentialExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pem",
        ".key",
        ".pfx",
        ".p12",
        ".ppk",
    };

    /// <summary>Folder segment names that ARE a credential's proper home.</summary>
    private static readonly HashSet<string> ProperHomeSegments = new(StringComparer.OrdinalIgnoreCase)
    {
        ".ssh",
        ".gnupg",
        ".aws",
        ".kube",
        ".docker",
    };

    /// <summary>Segments whose own credential files are the OS's business, not findings.</summary>
    private static readonly HashSet<string> SystemSegments = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows",
        "Program Files",
        "Program Files (x86)",
        "System Volume Information",
    };

    public static bool IsCredentialFileName(string fileName)
    {
        if (CredentialFileNames.Contains(fileName))
        {
            return true;
        }

        string extension = Path.GetExtension(fileName);
        return extension.Length > 0 && CredentialExtensions.Contains(extension);
    }

    public static bool IsInProperHome(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        return SplitSegments(relativePath).Any(s => ProperHomeSegments.Contains(s));
    }

    public static List<MisplacedCredential> FindMisplaced(FolderScanSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var results = new List<MisplacedCredential>();

        foreach (var entry in snapshot.Entries)
        {
            string fileName = Path.GetFileName(entry.RelativePath);
            if (!IsCredentialFileName(fileName))
            {
                continue;
            }

            string[] segments = SplitSegments(entry.RelativePath);
            if (segments.Any(s => ProperHomeSegments.Contains(s)) ||
                segments.Any(s => SystemSegments.Contains(s)))
            {
                continue;
            }

            results.Add(new MisplacedCredential
            {
                RelativePath = entry.RelativePath,
                FileName = fileName,
                SizeBytes = entry.SizeBytes,
                MatchedBy = CredentialFileNames.Contains(fileName) ? "known credential file name" : "credential file extension",
            });
        }

        results.Sort((a, b) => string.Compare(a.RelativePath, b.RelativePath, StringComparison.OrdinalIgnoreCase));
        return results;
    }

    /// <summary>
    /// Renames one credential file into its home folder. Both ends
    /// must be inside the folders the caller scanned / designated,
    /// the destination must be free, and the move must stay on one
    /// volume — a cross-volume "rename" would be a copy, which this
    /// service never performs.
    /// </summary>
    public static MisplacedCredentialMoveResult MoveToHome(
        string sourceFile,
        string scannedRoot,
        string homeDirectory)
    {
        var fail = (string detail) => new MisplacedCredentialMoveResult { Success = false, Detail = detail };

        if (!File.Exists(sourceFile))
        {
            return fail("Source file does not exist.");
        }

        string fullSource = Path.GetFullPath(sourceFile);
        string fullRoot = Path.GetFullPath(scannedRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!fullSource.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return fail("Source file is outside the scanned folder.");
        }

        string fullHome = Path.GetFullPath(homeDirectory);
        string sourceVolume = Path.GetPathRoot(fullSource) ?? string.Empty;
        string homeVolume = Path.GetPathRoot(fullHome) ?? string.Empty;
        if (!string.Equals(sourceVolume, homeVolume, StringComparison.OrdinalIgnoreCase))
        {
            return fail("Moving across volumes is not offered; move it within the same drive instead.");
        }

        string destination = Path.Combine(fullHome, Path.GetFileName(fullSource));
        if (File.Exists(destination))
        {
            return fail("A file with that name already exists in the home folder; nothing was moved.");
        }

        try
        {
            Directory.CreateDirectory(fullHome);
            File.Move(fullSource, destination);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return fail(ex.Message);
        }

        return new MisplacedCredentialMoveResult
        {
            Success = true,
            DestinationPath = destination,
            Detail = "Renamed into its home folder.",
        };
    }

    private static string[] SplitSegments(string relativePath)
    {
        return relativePath.Split(
            new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
            StringSplitOptions.RemoveEmptyEntries);
    }
}
