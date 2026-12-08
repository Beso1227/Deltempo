using System;
using System.Collections.Generic;
using System.Linq;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class HumanScaleTests
{
    private static List<FolderScanEntry> Files(string extension, int count, long eachBytes)
    {
        return Enumerable.Range(0, count)
            .Select(i => new FolderScanEntry { RelativePath = $"f{i}{extension}", SizeBytes = eachBytes })
            .ToList();
    }

    [Fact]
    public void Describe_BelowTenSamplesStaysSilent()
    {
        var entries = Files(".jpg", 9, 12_000_000);

        Assert.Null(HumanScaleService.Describe(entries));
    }

    [Fact]
    public void Describe_ComputesCountsAndAverageFromTheFolderItself()
    {
        var entries = Files(".jpg", 12, 12_100_000);

        var description = HumanScaleService.Describe(entries);

        Assert.NotNull(description);
        Assert.Equal(MediaKind.Photo, description!.Kind);
        Assert.Equal(12, description.Count);
        Assert.Equal(12_100_000, description.AverageBytes);
        Assert.Equal(12L * 12_100_000, description.TotalBytes);
    }

    [Fact]
    public void Describe_PicksTheDominantKind()
    {
        var entries = Files(".jpg", 30, 1_000).Concat(Files(".mp4", 12, 900_000_000)).ToList();

        var description = HumanScaleService.Describe(entries);

        Assert.NotNull(description);
        Assert.Equal(MediaKind.Photo, description!.Kind);
        Assert.Equal(30, description.Count);
    }

    [Fact]
    public void Describe_IgnoresNonMediaFiles()
    {
        var entries = Files(".txt", 50, 5000)
            .Concat(Files(".mp3", 11, 4_000_000))
            .ToList();

        var description = HumanScaleService.Describe(entries);

        Assert.NotNull(description);
        Assert.Equal(MediaKind.Audio, description!.Kind);
        Assert.Equal(11, description.Count);
    }

    [Fact]
    public void Classify_CoversImageVideoAndAudioExtensions()
    {
        Assert.Equal(MediaKind.Photo, HumanScaleService.Classify("a/b.HEIC"));
        Assert.Equal(MediaKind.Video, HumanScaleService.Classify("a/b.mkv"));
        Assert.Equal(MediaKind.Audio, HumanScaleService.Classify("a/b.flac"));
        Assert.Null(HumanScaleService.Classify("a/b.zip"));
        Assert.Null(HumanScaleService.Classify("a/no-extension"));
    }
}
