using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WinTempCleaner.Services;

/// <summary>Confidence attached to a reclaim score: how much of it was measured.</summary>
public enum ReclaimConfidence
{
    Low,
    Medium,
    High,
}

/// <summary>
/// The six evidence signals behind a reclaim score. Every signal is
/// optional: <c>null</c> means "could not be measured" and is excluded
/// from the score while being named in the result — never silently
/// counted as zero, which would rank an unvouchable file below a file
/// positively known to be worthless.
/// </summary>
public sealed class ReclaimScoreInputs
{
    /// <summary>0.0–1.0 position of this file's size within its scan.</summary>
    public double? SizePercentile { get; set; }

    public DateTime? LastUsedUtc { get; set; }

    /// <summary>True when LastUsedUtc actually holds the last-modified time.</summary>
    public bool LastUsedEstimated { get; set; }

    /// <summary>True when the file regenerates itself (cache/build output).</summary>
    public bool? Regenerable { get; set; }

    /// <summary>True when an identical copy exists elsewhere on disk.</summary>
    public bool? DuplicateExists { get; set; }

    /// <summary>True when the file carries a downloaded-from mark (Zone.Identifier).</summary>
    public bool? Downloaded { get; set; }

    /// <summary>True when a copy provably exists elsewhere (sync folder or git remote).</summary>
    public bool? BackedUpElsewhere { get; set; }
}

/// <summary>Per-signal weights. Zero removes a signal entirely; negatives clamp to zero.</summary>
public sealed class ReclaimScoreWeights
{
    public double Size { get; set; } = 25;
    public double Age { get; set; } = 20;
    public double Regenerable { get; set; } = 20;
    public double Duplicate { get; set; } = 15;
    public double Downloaded { get; set; } = 10;
    public double BackedUp { get; set; } = 10;
}

/// <summary>One signal's contribution, or its named absence.</summary>
public sealed class ReclaimSignalResult
{
    public string Name { get; set; } = string.Empty;

    /// <summary>0–100 sub-score, or null when unmeasured.</summary>
    public int? SubScore { get; set; }

    public double Weight { get; set; }
    public bool IsEstimated { get; set; }
    public string Detail { get; set; } = string.Empty;
}

/// <summary>An advisory ranking score. It sorts and explains; it never selects or deletes.</summary>
public sealed class ReclaimScoreResult
{
    /// <summary>Weighted 0–100 score over measured signals, or null when nothing was measured.</summary>
    public int? Score { get; set; }

    public ReclaimConfidence Confidence { get; set; } = ReclaimConfidence.Low;
    public int MeasuredSignalCount { get; set; }
    public List<ReclaimSignalResult> Signals { get; set; } = new();
    public List<string> MissingSignals { get; set; } = new();
}

/// <summary>
/// Explainable reclaim ranking in the spirit of "how safe AND how
/// worthwhile is removing this", computed only from measured evidence.
/// Deletion safety itself stays with <c>FileSafetyEngine</c> tiers;
/// this score is a sort order with its working shown.
/// </summary>
public static class ReclaimScoreService
{
    public static ReclaimScoreResult Evaluate(
        ReclaimScoreInputs inputs,
        ReclaimScoreWeights? weights = null,
        DateTime? nowUtc = null)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var w = weights ?? new ReclaimScoreWeights();
        DateTime now = nowUtc ?? DateTime.UtcNow;

        var signals = new List<ReclaimSignalResult>
        {
            BuildSizeSignal(inputs, Clamp(w.Size)),
            BuildAgeSignal(inputs, Clamp(w.Age), now),
            BuildBoolSignal("Regenerable", inputs.Regenerable, Clamp(w.Regenerable), 100, 0,
                "It regenerates itself (cache or build output).",
                "No evidence it regenerates itself."),
            BuildBoolSignal("Duplicate copy", inputs.DuplicateExists, Clamp(w.Duplicate), 90, 5,
                "An identical copy exists on this disk.",
                "No identical copy was found."),
            BuildBoolSignal("Downloaded", inputs.Downloaded, Clamp(w.Downloaded), 70, 0,
                "It was downloaded (recorded by Windows), so it can be fetched again.",
                "Windows has no download record for it."),
            BuildBoolSignal("Backed up elsewhere", inputs.BackedUpElsewhere, Clamp(w.BackedUp), 85, 0,
                "A copy exists elsewhere (sync folder or version control).",
                "No copy elsewhere could be found."),
        };

        var result = new ReclaimScoreResult { Signals = signals };
        double totalWeight = signals.Sum(s => s.Weight);
        var measured = signals.Where(s => s.SubScore.HasValue && s.Weight > 0).ToList();
        result.MeasuredSignalCount = measured.Count;
        result.MissingSignals = signals
            .Where(s => s.SubScore == null && s.Weight > 0)
            .Select(s => s.Name)
            .ToList();

        double measuredWeight = measured.Sum(s => s.Weight * (s.IsEstimated ? 0.5 : 1.0));
        double denominator = measured.Sum(s => s.Weight);
        if (denominator <= 0 || totalWeight <= 0)
        {
            result.Score = null;
            result.Confidence = ReclaimConfidence.Low;
            return result;
        }

        double weighted = measured.Sum(s => s.Weight * s.SubScore!.Value) / denominator;
        result.Score = (int)Math.Round(Math.Clamp(weighted, 0, 100));

        double fraction = measuredWeight / totalWeight;
        result.Confidence = fraction >= 0.8
            ? ReclaimConfidence.High
            : fraction >= 0.5
                ? ReclaimConfidence.Medium
                : ReclaimConfidence.Low;
        return result;
    }

    /// <summary>Fraction of scan sizes at or below the given size (0 when the scan is empty).</summary>
    public static double ComputeSizePercentile(IReadOnlyList<long> scanSizes, long sizeBytes)
    {
        ArgumentNullException.ThrowIfNull(scanSizes);
        if (scanSizes.Count == 0)
        {
            return 0d;
        }

        int atOrBelow = scanSizes.Count(s => s <= sizeBytes);
        return (double)atOrBelow / scanSizes.Count;
    }

    /// <summary>
    /// Builds inputs for a real file, measuring what the filesystem can
    /// prove: the Zone.Identifier download mark and a provable copy
    /// elsewhere (sync-folder path, or a .git ancestor with a remote).
    /// Anything unprovable stays null (missing), never guessed.
    /// </summary>
    public static ReclaimScoreInputs CreateInputsForFile(
        string filePath,
        double? sizePercentile,
        DateTime? lastUsedUtc,
        bool lastUsedEstimated,
        bool? regenerable,
        bool? duplicateExists)
    {
        var inputs = new ReclaimScoreInputs
        {
            SizePercentile = sizePercentile,
            LastUsedUtc = lastUsedUtc,
            LastUsedEstimated = lastUsedEstimated,
            Regenerable = regenerable,
            DuplicateExists = duplicateExists,
        };

        try
        {
            inputs.Downloaded = File.Exists(filePath + ":Zone.Identifier");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            inputs.Downloaded = null;
        }

        try
        {
            inputs.BackedUpElsewhere = HasCopyElsewhere(filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            inputs.BackedUpElsewhere = null;
        }

        return inputs;
    }

    private static bool HasCopyElsewhere(string filePath)
    {
        string? dir = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (dir == null)
        {
            return false;
        }

        string[] segments = dir.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (string segment in segments)
        {
            if (string.Equals(segment, "OneDrive", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(segment, "Dropbox", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(segment, "Google Drive", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        // Walk up a bounded number of ancestors looking for a git remote;
        // the bound keeps a stray ".git" near the drive root from
        // crediting every file on the disk.
        for (int level = 0; level < 6 && dir != null; level++)
        {
            string config = Path.Combine(dir, ".git", "config");
            try
            {
                if (File.Exists(config) &&
                    File.ReadAllText(config).Contains("[remote", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }

            dir = Path.GetDirectoryName(dir);
        }

        return false;
    }

    private static double Clamp(double weight)
    {
        return weight < 0 || double.IsNaN(weight) ? 0 : weight;
    }

    private static ReclaimSignalResult BuildSizeSignal(ReclaimScoreInputs inputs, double weight)
    {
        if (inputs.SizePercentile == null)
        {
            return new ReclaimSignalResult
            {
                Name = "Size",
                Weight = weight,
                Detail = "No scan-wide size distribution is available.",
            };
        }

        double percentile = Math.Clamp(inputs.SizePercentile.Value, 0d, 1d);
        return new ReclaimSignalResult
        {
            Name = "Size",
            Weight = weight,
            SubScore = (int)Math.Round(percentile * 100),
            Detail = $"Larger than {(percentile * 100):0}% of the files in this scan.",
        };
    }

    private static ReclaimSignalResult BuildAgeSignal(ReclaimScoreInputs inputs, double weight, DateTime now)
    {
        if (inputs.LastUsedUtc == null)
        {
            return new ReclaimSignalResult
            {
                Name = "Age",
                Weight = weight,
                Detail = "No last-used date could be measured.",
            };
        }

        double ageDays = Math.Max(0, (now - inputs.LastUsedUtc.Value).TotalDays);
        int subScore = (int)Math.Round(Math.Clamp(ageDays / 365d * 100d, 0, 100));
        string basis = inputs.LastUsedEstimated ? "last changed (last-used is unavailable)" : "last used";
        return new ReclaimSignalResult
        {
            Name = "Age",
            Weight = weight,
            SubScore = subScore,
            IsEstimated = inputs.LastUsedEstimated,
            Detail = $"Not touched for {(int)Math.Floor(ageDays)} days ({basis}).",
        };
    }

    private static ReclaimSignalResult BuildBoolSignal(
        string name,
        bool? value,
        double weight,
        int scoreWhenTrue,
        int scoreWhenFalse,
        string detailWhenTrue,
        string detailWhenFalse)
    {
        if (value == null)
        {
            return new ReclaimSignalResult
            {
                Name = name,
                Weight = weight,
                Detail = "Could not be measured.",
            };
        }

        return new ReclaimSignalResult
        {
            Name = name,
            Weight = weight,
            SubScore = value.Value ? scoreWhenTrue : scoreWhenFalse,
            Detail = value.Value ? detailWhenTrue : detailWhenFalse,
        };
    }
}
