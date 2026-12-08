using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WinTempCleaner.Services;

/// <summary>One entry of a growth forecast: a top-level area that grew.</summary>
public sealed class FolderGrowthCulprit
{
    public string Name { get; set; } = string.Empty;
    public long GrowthBytes { get; set; }
}

/// <summary>
/// A disk-full (or budget-breach) forecast projected from snapshot
/// history. When <see cref="HasForecast"/> is false,
/// <see cref="Reason"/> says exactly why no number is offered —
/// too little history, erratic growth, or shrinking usage are all
/// reported instead of an invented date.
/// </summary>
public sealed class FolderGrowthForecast
{
    public bool HasForecast { get; set; }
    public string Reason { get; set; } = string.Empty;
    public double BytesPerDay { get; set; }
    public long CurrentBytes { get; set; }
    public DateTime? ProjectedExhaustionUtc { get; set; }
    public int SnapshotCount { get; set; }
    public double SpanDays { get; set; }
    public List<FolderGrowthCulprit> TopCulprits { get; set; } = new();
}

/// <summary>Used-vs-limit evaluation for one folder budget.</summary>
public sealed class FolderBudgetEvaluation
{
    public string Path { get; set; } = string.Empty;
    public long LimitBytes { get; set; }
    public long UsedBytes { get; set; }
    public double PercentUsed { get; set; }
    public bool IsOverBudget => UsedBytes > LimitBytes;
    public FolderGrowthForecast Forecast { get; set; } = new();
}

/// <summary>
/// Projects growth from scan snapshots with plain linear regression,
/// and refuses honestly: fewer than three snapshots, less than a
/// day of span, shrinking usage, or erratic movement all produce a
/// stated reason instead of a fabricated date.
/// </summary>
public static class FolderForecastService
{
    private const int MinSnapshots = 3;
    private const double MinSpanDays = 1.0;
    private const double MaxResidualFractionOfRange = 0.35;

    public static FolderGrowthForecast ComputeForecast(
        IReadOnlyList<FolderScanSnapshot> snapshots,
        long headroomBytes)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        var ordered = snapshots.OrderBy(s => s.CreatedUtc).ToList();
        if (ordered.Count == 0)
        {
            return Refusal("No snapshots exist yet.", 0, 0);
        }

        var series = ordered
            .Select(s => (s.CreatedUtc, Bytes: s.Entries.Sum(e => e.SizeBytes)))
            .ToList();
        var forecast = ComputeFromSeries(series, headroomBytes);
        forecast.TopCulprits = ComputeCulprits(ordered[0], ordered[^1]);
        return forecast;
    }

    public static FolderGrowthForecast ComputeFromSeries(
        IReadOnlyList<(DateTime Utc, long Bytes)> points,
        long headroomBytes)
    {
        var ordered = points.OrderBy(p => p.Utc).ToList();
        if (ordered.Count == 0)
        {
            return Refusal("No snapshots exist yet.", 0, 0);
        }

        long current = ordered[^1].Bytes;
        double spanDays = (ordered[^1].Utc - ordered[0].Utc).TotalDays;

        if (ordered.Count < MinSnapshots)
        {
            return Refusal(
                $"Too little history ({ordered.Count} snapshot(s)); a forecast needs at least {MinSnapshots}.",
                current, spanDays, ordered.Count);
        }

        if (spanDays < MinSpanDays)
        {
            return Refusal(
                $"Snapshots span only {spanDays:0.0} hour(s); a forecast needs at least a day of history.",
                current, spanDays, ordered.Count);
        }

        double slope = LinearSlopeBytesPerDay(ordered);
        if (slope <= 0)
        {
            return Refusal(
                "Usage is not growing, so there is no date to project.",
                current, spanDays, ordered.Count);
        }

        double rmse = RootMeanSquareResidual(ordered, slope);
        double range = ordered.Max(p => (double)p.Bytes) - ordered.Min(p => (double)p.Bytes);
        if (range > 0 && rmse > MaxResidualFractionOfRange * range)
        {
            return Refusal(
                "Growth is erratic (large swings between scans), so a projection would be a guess.",
                current, spanDays, ordered.Count);
        }

        DateTime lastUtc = ordered[^1].Utc;
        DateTime exhaustion = headroomBytes <= 0
            ? lastUtc
            : lastUtc.AddDays(headroomBytes / slope);

        return new FolderGrowthForecast
        {
            HasForecast = true,
            Reason = string.Empty,
            BytesPerDay = slope,
            CurrentBytes = current,
            ProjectedExhaustionUtc = exhaustion,
            SnapshotCount = ordered.Count,
            SpanDays = spanDays,
        };
    }

    public static FolderBudgetEvaluation EvaluateBudget(
        FolderBudgetSetting budget,
        IReadOnlyList<FolderScanSnapshot> rootSnapshots)
    {
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(rootSnapshots);

        var ordered = rootSnapshots.OrderBy(s => s.CreatedUtc).ToList();
        var evaluation = new FolderBudgetEvaluation
        {
            Path = budget.Path,
            LimitBytes = Math.Max(0, budget.LimitBytes),
        };
        if (ordered.Count == 0)
        {
            evaluation.Forecast = Refusal("No snapshots exist yet.", 0, 0);
            return evaluation;
        }

        string root = Path.GetFullPath(ordered[0].RootPath);
        string budgetFull = Path.GetFullPath(budget.Path);
        string prefix = string.Equals(NormalizeDir(root), NormalizeDir(budgetFull), StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : Path.GetRelativePath(NormalizeDir(root), NormalizeDir(budgetFull));

        var series = ordered.Select(s =>
        {
            long bytes = s.Entries
                .Where(e => prefix.Length == 0 || MatchesPrefix(e.RelativePath, prefix))
                .Sum(e => e.SizeBytes);
            return (s.CreatedUtc, Bytes: bytes);
        }).ToList();

        evaluation.UsedBytes = series[^1].Bytes;
        evaluation.PercentUsed = evaluation.LimitBytes > 0
            ? evaluation.UsedBytes * 100d / evaluation.LimitBytes
            : 0d;
        evaluation.Forecast = ComputeFromSeries(
            series, Math.Max(0, evaluation.LimitBytes - evaluation.UsedBytes));
        return evaluation;
    }

    private static bool MatchesPrefix(string relativePath, string prefix)
    {
        return string.Equals(relativePath, prefix, StringComparison.OrdinalIgnoreCase) ||
            relativePath.StartsWith(prefix + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            relativePath.StartsWith(prefix + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeDir(string path)
    {
        return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    private static List<FolderGrowthCulprit> ComputeCulprits(FolderScanSnapshot first, FolderScanSnapshot last)
    {
        var diff = FolderScanHistoryService.Diff(first, last);
        var byTopLevel = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        void Add(string relativePath, long delta)
        {
            string top = TopSegment(relativePath);
            byTopLevel[top] = byTopLevel.GetValueOrDefault(top) + delta;
        }

        foreach (var added in diff.Added)
        {
            Add(added.RelativePath, added.SizeBytes);
        }

        foreach (var changed in diff.Changed.Where(c => c.SizeDeltaBytes > 0))
        {
            Add(changed.RelativePath, changed.SizeDeltaBytes);
        }

        return byTopLevel
            .Where(kv => kv.Value > 0)
            .OrderByDescending(kv => kv.Value)
            .Take(3)
            .Select(kv => new FolderGrowthCulprit { Name = kv.Key, GrowthBytes = kv.Value })
            .ToList();
    }

    private static string TopSegment(string relativePath)
    {
        string[] parts = relativePath.Split(
            new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
            StringSplitOptions.RemoveEmptyEntries);
        return parts.Length <= 1 ? "(root files)" : parts[0];
    }

    private static double LinearSlopeBytesPerDay(IReadOnlyList<(DateTime Utc, long Bytes)> points)
    {
        DateTime origin = points[0].Utc;
        double meanX = points.Average(p => (p.Utc - origin).TotalDays);
        double meanY = points.Average(p => (double)p.Bytes);
        double numerator = 0;
        double denominator = 0;
        foreach (var point in points)
        {
            double x = (point.Utc - origin).TotalDays - meanX;
            double y = point.Bytes - meanY;
            numerator += x * y;
            denominator += x * x;
        }

        return denominator == 0 ? 0d : numerator / denominator;
    }

    private static double RootMeanSquareResidual(
        IReadOnlyList<(DateTime Utc, long Bytes)> points,
        double slopeBytesPerDay)
    {
        DateTime origin = points[0].Utc;
        double meanX = points.Average(p => (p.Utc - origin).TotalDays);
        double meanY = points.Average(p => (double)p.Bytes);
        double sumSquares = 0;
        foreach (var point in points)
        {
            double x = (point.Utc - origin).TotalDays;
            double predicted = meanY + slopeBytesPerDay * (x - meanX);
            double residual = point.Bytes - predicted;
            sumSquares += residual * residual;
        }

        return Math.Sqrt(sumSquares / points.Count);
    }

    private static FolderGrowthForecast Refusal(string reason, long currentBytes, double spanDays, int snapshotCount = 0)
    {
        return new FolderGrowthForecast
        {
            HasForecast = false,
            Reason = reason,
            CurrentBytes = currentBytes,
            ProjectedExhaustionUtc = null,
            SnapshotCount = snapshotCount,
            SpanDays = spanDays,
        };
    }
}
