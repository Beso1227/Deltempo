using System;
using System.Collections.Generic;
using System.IO;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class ReclaimScoreTests : IDisposable
{
    private readonly string _sandboxDir;

    private static readonly DateTime Now = new(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc);

    public ReclaimScoreTests()
    {
        _sandboxDir = Path.Combine(Path.GetTempPath(), "Deltempo_Reclaim_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sandboxDir);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try
        {
            if (Directory.Exists(_sandboxDir))
            {
                Directory.Delete(_sandboxDir, recursive: true);
            }
        }
        catch
        {
            // Best-effort sandbox cleanup.
        }
    }

    private static ReclaimScoreInputs FullyMeasured()
    {
        return new ReclaimScoreInputs
        {
            SizePercentile = 1.0,
            LastUsedUtc = Now.AddDays(-365),
            Regenerable = true,
            DuplicateExists = true,
            Downloaded = true,
            BackedUpElsewhere = true,
        };
    }

    [Fact]
    public void Evaluate_AllSignalsMeasured_ProducesWeightedScore()
    {
        var result = ReclaimScoreService.Evaluate(FullyMeasured(), nowUtc: Now);

        // (25*100 + 20*100 + 20*100 + 15*90 + 10*70 + 10*85) / 100 = 94
        Assert.Equal(94, result.Score);
        Assert.Equal(ReclaimConfidence.High, result.Confidence);
        Assert.Equal(6, result.MeasuredSignalCount);
        Assert.Empty(result.MissingSignals);
    }

    [Fact]
    public void Evaluate_MissingSignalsAreExcludedNotCountedAsZero()
    {
        var inputs = new ReclaimScoreInputs
        {
            SizePercentile = 1.0,
            LastUsedUtc = Now.AddDays(-365),
        };

        var result = ReclaimScoreService.Evaluate(inputs, nowUtc: Now);

        // Only size+age measured, both 100: excluding (not zeroing) keeps 100.
        Assert.Equal(100, result.Score);
        Assert.Equal(2, result.MeasuredSignalCount);
        Assert.Equal(4, result.MissingSignals.Count);
        Assert.Contains("Regenerable", result.MissingSignals);
        Assert.Equal(ReclaimConfidence.Low, result.Confidence);
    }

    [Fact]
    public void Evaluate_NothingMeasured_ReturnsNullScore()
    {
        var result = ReclaimScoreService.Evaluate(new ReclaimScoreInputs(), nowUtc: Now);

        Assert.Null(result.Score);
        Assert.Equal(0, result.MeasuredSignalCount);
        Assert.Equal(6, result.MissingSignals.Count);
    }

    [Fact]
    public void Evaluate_ZeroWeightRemovesSignalEntirely()
    {
        var inputs = FullyMeasured();
        inputs.SizePercentile = 0.0; // would drag the score down if counted
        var weights = new ReclaimScoreWeights { Size = 0 };

        var result = ReclaimScoreService.Evaluate(inputs, weights, Now);

        Assert.DoesNotContain("Size", result.MissingSignals);
        Assert.Equal(5, result.MeasuredSignalCount);
        Assert.True(result.Score > 90, $"Expected >90 with Size removed, got {result.Score}.");
    }

    [Fact]
    public void Evaluate_EstimatedAgeLowersConfidence()
    {
        // Four measured signals totalling exactly the 0.8 High threshold:
        // halving the estimated age signal's confidence weight must drop it.
        var exact = new ReclaimScoreInputs
        {
            SizePercentile = 1.0,
            LastUsedUtc = Now.AddDays(-365),
            Regenerable = true,
            DuplicateExists = true,
        };
        var estimated = new ReclaimScoreInputs
        {
            SizePercentile = 1.0,
            LastUsedUtc = Now.AddDays(-365),
            LastUsedEstimated = true,
            Regenerable = true,
            DuplicateExists = true,
        };

        var exactResult = ReclaimScoreService.Evaluate(exact, nowUtc: Now);
        var estimatedResult = ReclaimScoreService.Evaluate(estimated, nowUtc: Now);

        Assert.Equal(ReclaimConfidence.High, exactResult.Confidence);
        Assert.Equal(ReclaimConfidence.Medium, estimatedResult.Confidence);
        Assert.Equal(exactResult.Score, estimatedResult.Score);
    }

    [Fact]
    public void ComputeSizePercentile_RanksWithinTheScan()
    {
        long[] sizes = { 100, 200, 300, 400 };

        Assert.Equal(0.25, ReclaimScoreService.ComputeSizePercentile(sizes, 100));
        Assert.Equal(0.75, ReclaimScoreService.ComputeSizePercentile(sizes, 300));
        Assert.Equal(1.0, ReclaimScoreService.ComputeSizePercentile(sizes, 10_000));
        Assert.Equal(0d, ReclaimScoreService.ComputeSizePercentile(Array.Empty<long>(), 100));
    }

    [Fact]
    public void CreateInputsForFile_DetectsDownloadMarkAndGitBackedCopy()
    {
        string repoDir = Path.Combine(_sandboxDir, "repo");
        Directory.CreateDirectory(Path.Combine(repoDir, ".git"));
        File.WriteAllText(Path.Combine(repoDir, ".git", "config"), "[remote \"origin\"]\n\turl = https://example.invalid/x.git\n");
        string file = Path.Combine(repoDir, "data.bin");
        File.WriteAllBytes(file, new byte[16]);
        File.WriteAllText(file + ":Zone.Identifier", "[ZoneTransfer]\nZoneId=3\n");

        var inputs = ReclaimScoreService.CreateInputsForFile(
            file, sizePercentile: 0.5, lastUsedUtc: Now.AddDays(-1),
            lastUsedEstimated: true, regenerable: null, duplicateExists: null);

        Assert.True(inputs.Downloaded);
        Assert.True(inputs.BackedUpElsewhere);
    }

    [Fact]
    public void CreateInputsForFile_UnmarkedLooseFileIsNotDownloadedOrBackedUp()
    {
        string file = Path.Combine(_sandboxDir, "loose.bin");
        File.WriteAllBytes(file, new byte[16]);

        var inputs = ReclaimScoreService.CreateInputsForFile(
            file, sizePercentile: 0.5, lastUsedUtc: Now.AddDays(-1),
            lastUsedEstimated: false, regenerable: null, duplicateExists: null);

        Assert.False(inputs.Downloaded);
        Assert.False(inputs.BackedUpElsewhere);
    }
}
