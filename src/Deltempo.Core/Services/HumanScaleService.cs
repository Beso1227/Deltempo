using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WinTempCleaner.Services;

public enum MediaKind
{
    Photo,
    Video,
    Audio,
}

/// <summary>Measured human-scale comparison for one folder.</summary>
public sealed class HumanScaleDescription
{
    public MediaKind Kind { get; set; }
    public int Count { get; set; }
    public long AverageBytes { get; set; }
    public long TotalBytes { get; set; }
}

/// <summary>
/// Turns a byte total into a tangible comparison computed from the
/// folder's OWN media (at least ten files of one kind), never from
/// a made-up average. Folders without a comparable kind get no
/// description rather than a fabricated one.
/// </summary>
public static class HumanScaleService
{
    public const int MinimumSamples = 10;

    private static readonly (MediaKind Kind, string[] Extensions)[] Kinds =
    {
        (MediaKind.Photo, new[] { ".jpg", ".jpeg", ".png", ".heic", ".heif", ".webp", ".gif", ".bmp", ".tif", ".tiff" }),
        (MediaKind.Video, new[] { ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".m4v" }),
        (MediaKind.Audio, new[] { ".mp3", ".flac", ".wav", ".aac", ".ogg", ".m4a" }),
    };

    public static MediaKind? Classify(string relativePath)
    {
        string extension = Path.GetExtension(relativePath);
        if (extension.Length == 0)
        {
            return null;
        }

        foreach (var (kind, extensions) in Kinds)
        {
            if (extensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
            {
                return kind;
            }
        }

        return null;
    }

    public static HumanScaleDescription? Describe(IEnumerable<FolderScanEntry> entriesInFolder)
    {
        ArgumentNullException.ThrowIfNull(entriesInFolder);

        var byKind = new Dictionary<MediaKind, (int Count, long Bytes)>();
        foreach (var entry in entriesInFolder)
        {
            if (Classify(entry.RelativePath) is not MediaKind kind)
            {
                continue;
            }

            var current = byKind.GetValueOrDefault(kind);
            byKind[kind] = (current.Count + 1, current.Bytes + entry.SizeBytes);
        }

        HumanScaleDescription? best = null;
        foreach (var (kind, (count, bytes)) in byKind)
        {
            if (count < MinimumSamples)
            {
                continue;
            }

            var candidate = new HumanScaleDescription
            {
                Kind = kind,
                Count = count,
                TotalBytes = bytes,
                AverageBytes = bytes / count,
            };
            if (best == null ||
                candidate.Count > best.Count ||
                (candidate.Count == best.Count && candidate.TotalBytes > best.TotalBytes))
            {
                best = candidate;
            }
        }

        return best;
    }
}
