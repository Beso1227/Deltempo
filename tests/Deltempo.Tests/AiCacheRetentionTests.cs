using System;
using System.IO;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class AiCacheRetentionTests
{
    [Fact]
    public void DefaultRetention_IsThirtyDays()
    {
        Assert.Equal(AiCacheRetentionMode.Days30, new AppSettings().AiCacheRetention);
        Assert.Equal(TimeSpan.FromDays(30),
            OnlineFileIntelligenceService.CacheRetentionPeriod(AiCacheRetentionMode.Days30));
    }

    [Fact]
    public void Never_DoesNotExpireAnything()
    {
        Assert.Equal(TimeSpan.Zero,
            OnlineFileIntelligenceService.CacheRetentionPeriod(AiCacheRetentionMode.Never));
        Assert.False(OnlineFileIntelligenceService.ShouldClear(
            Path.Combine(Path.GetTempPath(), "missing-cache.json"),
            AiCacheRetentionMode.Never, DateTime.UtcNow.AddDays(365)));
    }

    [Fact]
    public void FreshCache_IsKept()
    {
        string path = MakeCache(DateTime.UtcNow.AddDays(-2));
        try
        {
            Assert.False(OnlineFileIntelligenceService.ShouldClear(
                path, AiCacheRetentionMode.Days30, DateTime.UtcNow));
        }
        finally
        {
            TryDelete(path);
        }
    }

    [Fact]
    public void StaleCache_IsCleared()
    {
        string path = MakeCache(DateTime.UtcNow.AddDays(-45));
        try
        {
            Assert.True(OnlineFileIntelligenceService.ShouldClear(
                path, AiCacheRetentionMode.Days30, DateTime.UtcNow));
            Assert.False(OnlineFileIntelligenceService.ShouldClear(
                path, AiCacheRetentionMode.Days90, DateTime.UtcNow));
        }
        finally
        {
            TryDelete(path);
        }
    }

    private static string MakeCache(DateTime lastWriteUtc)
    {
        string path = Path.Combine(Path.GetTempPath(), "deltempo_retention_" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, "{}");
        File.SetLastWriteTimeUtc(path, lastWriteUtc);
        return path;
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { }
    }
}
