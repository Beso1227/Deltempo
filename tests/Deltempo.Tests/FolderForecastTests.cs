using System;
using System.Collections.Generic;
using System.Linq;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class FolderForecastTests
{
    private const long GB = 1024L * 1024 * 1024;
    private static readonly DateTime Day0 = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    private static FolderScanSnapshot SnapshotAt(int day, params (string Path, long Size)[] entries)
    {
        var snapshot = new FolderScanSnapshot
        {
            RootPath = @"C:\data",
            CreatedUtc = Day0.AddDays(day),
        };
        foreach (var (path, size) in entries)
        {
            snapshot.Entries.Add(new FolderScanEntry { RelativePath = path, SizeBytes = size });
        }

        return snapshot;
    }

    private static List<FolderScanSnapshot> SteadyGrowth()
    {
        // +2 GB/day, all of it in sub\game.bin.
        return new List<FolderScanSnapshot>
        {
            SnapshotAt(0, ("sub\\game.bin", 10 * GB)),
            SnapshotAt(1, ("sub\\game.bin", 12 * GB)),
            SnapshotAt(2, ("sub\\game.bin", 14 * GB)),
            SnapshotAt(3, ("sub\\game.bin", 16 * GB)),
        };
    }

    [Fact]
    public void ComputeForecast_SteadyGrowthProjectsExhaustionAndNamesCulprit()
    {
        var forecast = FolderForecastService.ComputeForecast(SteadyGrowth(), headroomBytes: 20 * GB);

        Assert.True(forecast.HasForecast, forecast.Reason);
        Assert.True(Math.Abs(forecast.BytesPerDay - 2d * GB) < GB * 0.05,
            $"Expected ~2 GB/day, got {forecast.BytesPerDay}.");
        Assert.NotNull(forecast.ProjectedExhaustionUtc);
        // 20 GB headroom at 2 GB/day from day 3 -> day 13.
        double days = (forecast.ProjectedExhaustionUtc!.Value - Day0.AddDays(3)).TotalDays;
        Assert.True(Math.Abs(days - 10d) < 0.6, $"Expected ~10 days to exhaustion, got {days}.");

        var culprit = Assert.Single(forecast.TopCulprits);
        Assert.Equal("sub", culprit.Name);
        Assert.Equal(6 * GB, culprit.GrowthBytes);
    }

    [Fact]
    public void ComputeForecast_TooFewSnapshotsRefusesHonestly()
    {
        var snapshots = SteadyGrowth().Take(2).ToList();

        var forecast = FolderForecastService.ComputeForecast(snapshots, headroomBytes: 20 * GB);

        Assert.False(forecast.HasForecast);
        Assert.Contains("Too little history", forecast.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.Null(forecast.ProjectedExhaustionUtc);
    }

    [Fact]
    public void ComputeForecast_SubDaySpanRefusesHonestly()
    {
        var snapshots = new List<FolderScanSnapshot>
        {
            SnapshotAt(0, ("a.bin", 1 * GB)),
            new FolderScanSnapshot { RootPath = @"C:\data", CreatedUtc = Day0.AddHours(1), Entries = { new FolderScanEntry { RelativePath = "a.bin", SizeBytes = 2 * GB } } },
            new FolderScanSnapshot { RootPath = @"C:\data", CreatedUtc = Day0.AddHours(2), Entries = { new FolderScanEntry { RelativePath = "a.bin", SizeBytes = 3 * GB } } },
        };

        var forecast = FolderForecastService.ComputeForecast(snapshots, headroomBytes: 20 * GB);

        Assert.False(forecast.HasForecast);
        Assert.Contains("at least a day", forecast.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ComputeForecast_ShrinkingUsageRefusesHonestly()
    {
        var snapshots = new List<FolderScanSnapshot>
        {
            SnapshotAt(0, ("a.bin", 40 * GB)),
            SnapshotAt(1, ("a.bin", 35 * GB)),
            SnapshotAt(2, ("a.bin", 30 * GB)),
            SnapshotAt(3, ("a.bin", 25 * GB)),
        };

        var forecast = FolderForecastService.ComputeForecast(snapshots, headroomBytes: 20 * GB);

        Assert.False(forecast.HasForecast);
        Assert.Contains("not growing", forecast.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ComputeForecast_ErraticGrowthRefusesHonestly()
    {
        var snapshots = new List<FolderScanSnapshot>
        {
            SnapshotAt(0, ("a.bin", 0)),
            SnapshotAt(1, ("a.bin", 10 * GB)),
            SnapshotAt(2, ("a.bin", 1 * GB)),
            SnapshotAt(3, ("a.bin", 11 * GB)),
        };

        var forecast = FolderForecastService.ComputeForecast(snapshots, headroomBytes: 20 * GB);

        Assert.False(forecast.HasForecast);
        Assert.Contains("erratic", forecast.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EvaluateBudget_UsedPercentAndBreachProjection()
    {
        var budget = new FolderBudgetSetting { Path = @"C:\data\sub", LimitBytes = 20 * GB };

        var evaluation = FolderForecastService.EvaluateBudget(budget, SteadyGrowth());

        Assert.Equal(16 * GB, evaluation.UsedBytes);
        Assert.Equal(80d, evaluation.PercentUsed, 6);
        Assert.False(evaluation.IsOverBudget);
        Assert.True(evaluation.Forecast.HasForecast, evaluation.Forecast.Reason);
        // 4 GB of headroom at 2 GB/day -> breach 2 days after day 3.
        double days = (evaluation.Forecast.ProjectedExhaustionUtc!.Value - Day0.AddDays(3)).TotalDays;
        Assert.True(Math.Abs(days - 2d) < 0.6, $"Expected ~2 days to breach, got {days}.");
    }

    [Fact]
    public void EvaluateBudget_OverBudgetIsReported()
    {
        var budget = new FolderBudgetSetting { Path = @"C:\data", LimitBytes = 5 * GB };

        var evaluation = FolderForecastService.EvaluateBudget(budget, SteadyGrowth());

        Assert.True(evaluation.IsOverBudget);
        Assert.Equal(16 * GB, evaluation.UsedBytes);
    }

    [Fact]
    public void EvaluateBudget_NoSnapshotsIsHonest()
    {
        var budget = new FolderBudgetSetting { Path = @"C:\data", LimitBytes = 5 * GB };

        var evaluation = FolderForecastService.EvaluateBudget(budget, new List<FolderScanSnapshot>());

        Assert.Equal(0, evaluation.UsedBytes);
        Assert.False(evaluation.Forecast.HasForecast);
    }
}
