using System;
using System.Collections.Generic;
using System.Linq;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class DiskQueryTests
{
    private static readonly DateTime Now = new(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc);

    private static List<FolderScanEntry> Entries()
    {
        return new List<FolderScanEntry>
        {
            new() { RelativePath = "videos\\holiday.mp4", SizeBytes = 2L * 1024 * 1024 * 1024, LastWriteUtc = Now.AddDays(-10), LastAccessUtc = Now.AddDays(-400) },
            new() { RelativePath = "videos\\clip.mov", SizeBytes = 5L * 1024 * 1024, LastWriteUtc = Now.AddDays(-2), LastAccessUtc = Now.AddDays(-2) },
            new() { RelativePath = "docs\\invoice.pdf", SizeBytes = 300_000, LastWriteUtc = new DateTime(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc), LastAccessUtc = Now.AddDays(-30) },
            new() { RelativePath = "archive.zip", SizeBytes = 50L * 1024 * 1024, LastWriteUtc = Now.AddDays(-800), LastAccessUtc = Now.AddDays(-800) },
        };
    }

    [Fact]
    public void Parse_EmptyQueryMatchesEverything()
    {
        var parsed = DiskQueryService.Parse("  ", Now);

        Assert.True(parsed.IsEmpty);
        Assert.Equal(4, parsed.Apply(Entries()).Count);
    }

    [Fact]
    public void Parse_SizeAndExtensionCombineWithAnd()
    {
        var parsed = DiskQueryService.Parse("size>1gb ext:mp4", Now);

        var hits = parsed.Apply(Entries());
        var only = Assert.Single(hits);
        Assert.Equal("videos\\holiday.mp4", only.RelativePath);
        Assert.Empty(parsed.IgnoredTokens);
    }

    [Fact]
    public void Parse_GibibytesUnitIs1024Based()
    {
        var parsed = DiskQueryService.Parse("size>1gib", Now);

        var hits = parsed.Apply(Entries());
        Assert.Contains(hits, e => e.RelativePath == "videos\\holiday.mp4");
        Assert.DoesNotContain(hits, e => e.RelativePath == "archive.zip");
    }

    [Fact]
    public void Parse_UsedDurationMeansUntouchedForLongerThan()
    {
        var parsed = DiskQueryService.Parse("used>1y", Now);

        var hits = parsed.Apply(Entries());
        Assert.Contains(hits, e => e.RelativePath == "videos\\holiday.mp4");
        Assert.Contains(hits, e => e.RelativePath == "archive.zip");
        Assert.DoesNotContain(hits, e => e.RelativePath == "videos\\clip.mov");
    }

    [Fact]
    public void Parse_ModifiedDateComparesAgainstTheDate()
    {
        var parsed = DiskQueryService.Parse("modified>2026-01-01", Now);

        var hits = parsed.Apply(Entries());
        Assert.Contains(hits, e => e.RelativePath == "docs\\invoice.pdf");
        Assert.DoesNotContain(hits, e => e.RelativePath == "archive.zip");
    }

    [Fact]
    public void Parse_NamePathAndGlobTokens()
    {
        Assert.Single(DiskQueryService.Parse("name:invoice", Now).Apply(Entries()));
        Assert.Single(DiskQueryService.Parse("path:docs", Now).Apply(Entries()));
        Assert.Single(DiskQueryService.Parse("*.zip", Now).Apply(Entries()));
    }

    [Fact]
    public void Parse_UnknownAndMalformedTokensAreNamedNotDropped()
    {
        var parsed = DiskQueryService.Parse("frobnicate:yes size>banana ext:mp4", Now);

        Assert.Contains("frobnicate:yes", parsed.IgnoredTokens);
        Assert.Contains("size>banana", parsed.IgnoredTokens);
        // The one good condition still applies.
        Assert.Single(parsed.Apply(Entries()));
    }

    [Fact]
    public void Translate_BigUnusedVideosBecomesAnEditableQuery()
    {
        var translation = DiskQueryService.TranslatePlainWords(
            "big videos I haven't opened in a year", Now);

        Assert.Contains("size>1gb", translation.Query);
        Assert.Contains("ext:mp4", translation.Query);
        Assert.Contains("used>1y", translation.Query);

        var hits = DiskQueryService.Parse(translation.Query, Now).Apply(Entries());
        var only = Assert.Single(hits);
        Assert.Equal("videos\\holiday.mp4", only.RelativePath);
    }

    [Fact]
    public void Translate_UnknownWordsAreReported()
    {
        var translation = DiskQueryService.TranslatePlainWords("big videos xyzzy plugh", Now);

        Assert.Contains("xyzzy", translation.IgnoredWords);
        Assert.Contains("plugh", translation.IgnoredWords);
    }

    [Fact]
    public void Translate_PhotosAndRecentKinds()
    {
        var photos = DiskQueryService.TranslatePlainWords("large photos", Now);
        Assert.Contains("size>10mb", photos.Query);
        Assert.Contains("ext:jpg", photos.Query);

        var recent = DiskQueryService.TranslatePlainWords("recent files", Now);
        Assert.Contains("modified<30d", recent.Query);
    }
}
