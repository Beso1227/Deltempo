using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinTempCleaner.Services;

/// <summary>One image inside a near-duplicate group.</summary>
public sealed class NearDuplicateFile
{
    public string FilePath { get; set; } = string.Empty;
    public long SizeBytes { get; set; }

    /// <summary>64-bit difference hash of the image.</summary>
    public ulong DHash { get; set; }

    /// <summary>Hamming distance to the group's first file (the reference).</summary>
    public int HammingToReference { get; set; }
}

/// <summary>A set of images whose difference hashes sit within the threshold.</summary>
public sealed class NearDuplicateGroup
{
    public List<NearDuplicateFile> Files { get; set; } = new();
}

/// <summary>
/// Perceptual near-duplicate detection for images: a resized,
/// re-encoded, or lightly edited copy hashes within a few bits of
/// the original even though its bytes (and SHA-256) differ.
/// Undecodable files yield no hash and are skipped, never guessed.
/// </summary>
public static class NearDuplicateImageService
{
    private static readonly string[] ImageExtensions =
    {
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".tif", ".tiff",
    };

    public static bool IsImagePath(string path)
    {
        string ext = Path.GetExtension(path);
        return ImageExtensions.Any(e => string.Equals(e, ext, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Bit count of differing hash bits (0 = perceptually identical layout).</summary>
    public static int HammingDistance(ulong a, ulong b)
    {
        return BitOperations.PopCount(a ^ b);
    }

    /// <summary>
    /// Computes the 64-bit difference hash: the image is reduced to a
    /// 9x8 grayscale grid and each bit records whether a pixel is
    /// brighter than its right neighbour. Returns null when the file
    /// cannot be decoded as an image.
    /// </summary>
    public static ulong? ComputeDHash(string imagePath)
    {
        try
        {
            using var stream = new FileStream(imagePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0)
            {
                return null;
            }

            var gray = new FormatConvertedBitmap(decoder.Frames[0], PixelFormats.Gray8, null, 0);
            gray.Freeze();
            int width = gray.PixelWidth;
            int height = gray.PixelHeight;
            if (width <= 0 || height <= 0)
            {
                return null;
            }

            var buffer = new byte[width * height];
            gray.CopyPixels(new Int32Rect(0, 0, width, height), buffer, width, 0);

            ulong hash = 0;
            for (int y = 0; y < 8; y++)
            {
                int sy = height == 1 ? 0 : y * (height - 1) / 7;
                for (int x = 0; x < 8; x++)
                {
                    int leftX = width == 1 ? 0 : x * (width - 1) / 8;
                    int rightX = width == 1 ? 0 : (x + 1) * (width - 1) / 8;
                    byte left = buffer[(sy * width) + leftX];
                    byte right = buffer[(sy * width) + rightX];
                    hash <<= 1;
                    if (left > right)
                    {
                        hash |= 1UL;
                    }
                }
            }

            return hash;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidDataException or FileFormatException or System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Groups images whose hashes are within
    /// <paramref name="maxHammingDistance"/> bits. Candidate pairs are
    /// found through 8-bit hash bands (two images within distance 6
    /// must share at least two whole bands), then verified exactly,
    /// so large folders do not need a quadratic all-pairs scan.
    /// </summary>
    public static async Task<List<NearDuplicateGroup>> FindNearDuplicatesAsync(
        IEnumerable<string> imagePaths,
        int maxHammingDistance = 6,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(imagePaths);
        var paths = imagePaths
            .Where(p => !string.IsNullOrWhiteSpace(p) && IsImagePath(p))
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return await Task.Run(() =>
        {
            var hashed = new List<NearDuplicateFile>();
            foreach (string path in paths)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ulong? hash = ComputeDHash(path);
                if (hash == null)
                {
                    continue;
                }

                long size = 0;
                try
                {
                    size = new FileInfo(path).Length;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                hashed.Add(new NearDuplicateFile { FilePath = path, SizeBytes = size, DHash = hash.Value });
            }

            // Union-find over candidate pairs from shared hash bands.
            var parent = Enumerable.Range(0, hashed.Count).ToArray();
            int Find(int i)
            {
                while (parent[i] != i)
                {
                    parent[i] = parent[parent[i]];
                    i = parent[i];
                }

                return i;
            }

            void Union(int a, int b)
            {
                int ra = Find(a), rb = Find(b);
                if (ra != rb)
                {
                    parent[Math.Max(ra, rb)] = Math.Min(ra, rb);
                }
            }

            var candidates = new HashSet<(int, int)>();
            for (int band = 0; band < 8; band++)
            {
                var byBand = new Dictionary<byte, List<int>>();
                for (int i = 0; i < hashed.Count; i++)
                {
                    byte key = (byte)(hashed[i].DHash >> (band * 8));
                    if (!byBand.TryGetValue(key, out var list))
                    {
                        byBand[key] = list = new List<int>();
                    }

                    list.Add(i);
                }

                foreach (var list in byBand.Values)
                {
                    for (int a = 0; a < list.Count; a++)
                    {
                        for (int b = a + 1; b < list.Count; b++)
                        {
                            candidates.Add((list[a], list[b]));
                        }
                    }
                }
            }

            foreach (var (a, b) in candidates)
            {
                if (HammingDistance(hashed[a].DHash, hashed[b].DHash) <= maxHammingDistance)
                {
                    Union(a, b);
                }
            }

            var groups = new Dictionary<int, NearDuplicateGroup>();
            for (int i = 0; i < hashed.Count; i++)
            {
                int root = Find(i);
                if (!groups.TryGetValue(root, out var group))
                {
                    groups[root] = group = new NearDuplicateGroup();
                }

                group.Files.Add(hashed[i]);
            }

            var result = groups.Values.Where(g => g.Files.Count >= 2).ToList();
            foreach (var group in result)
            {
                ulong reference = group.Files[0].DHash;
                foreach (var file in group.Files)
                {
                    file.HammingToReference = HammingDistance(reference, file.DHash);
                }
            }

            result.Sort((x, y) =>
            {
                int byCount = y.Files.Count.CompareTo(x.Files.Count);
                return byCount != 0 ? byCount : string.Compare(x.Files[0].FilePath, y.Files[0].FilePath, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }, cancellationToken).ConfigureAwait(false);
    }
}
