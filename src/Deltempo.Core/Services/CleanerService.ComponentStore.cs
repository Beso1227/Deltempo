using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using WinTempCleaner.Core.Cleaning;
using WinTempCleaner.Core.Diagnostics;
using WinTempCleaner.Core.Discovery;
using WinTempCleaner.Core.Safety;
using WinTempCleaner.Core.Scanning;
using WinTempCleaner.Models;
using WinTempCleaner.Services.Providers.CacheResolvers;

namespace WinTempCleaner.Services;

public partial class CleanerService
{
    // ------------------------------------------------------------------
    // Component-store analysis cache. DISM /AnalyzeComponentStore is a
    // minutes-long servicing operation; its reclaimable figure only moves
    // when Windows servicing runs. A measurement younger than this window
    // is reused for scan display (always labeled with its date); the
    // cleanup itself always runs DISM live.
    // ------------------------------------------------------------------

    private static readonly TimeSpan ComponentStoreCacheMaxAge = TimeSpan.FromDays(7);

    private sealed record ComponentStoreCacheEntry(
        DateTime MeasuredUtc,
        long ActualSizeBytes,
        long SharedWithWindowsBytes,
        long BackupsAndDisabledFeaturesBytes,
        long CacheAndTemporaryDataBytes,
        int ReclaimablePackageCount,
        bool CleanupRecommended,
        DateTime? LastCleanupUtc);

    internal static string GetComponentStoreCachePath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Deltempo", "component-store-cache.json");

    internal static bool IsComponentStoreCacheFresh(DateTime measuredUtc, DateTime nowUtc)
    {
        TimeSpan age = nowUtc - measuredUtc;
        return age >= TimeSpan.Zero && age <= ComponentStoreCacheMaxAge;
    }

    internal static bool TryLoadComponentStoreCache(string cachePath, out ComponentStoreAnalysis? analysis, out DateTime measuredUtc)
    {
        analysis = null;
        measuredUtc = default;
        try
        {
            if (!File.Exists(cachePath)) return false;

            var entry = System.Text.Json.JsonSerializer.Deserialize<ComponentStoreCacheEntry>(File.ReadAllText(cachePath));
            if (entry == null || !IsComponentStoreCacheFresh(entry.MeasuredUtc, DateTime.UtcNow))
            {
                return false;
            }

            measuredUtc = entry.MeasuredUtc;
            analysis = new ComponentStoreAnalysis(
                entry.ActualSizeBytes,
                entry.SharedWithWindowsBytes,
                entry.BackupsAndDisabledFeaturesBytes,
                entry.CacheAndTemporaryDataBytes,
                entry.ReclaimablePackageCount,
                entry.CleanupRecommended,
                entry.LastCleanupUtc);
            return analysis.HasData;
        }
        catch
        {
            return false;
        }
    }

    internal static void SaveComponentStoreCache(string cachePath, ComponentStoreAnalysis analysis)
    {
        try
        {
            string? dir = Path.GetDirectoryName(cachePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var entry = new ComponentStoreCacheEntry(
                DateTime.UtcNow,
                analysis.ActualSizeBytes,
                analysis.SharedWithWindowsBytes,
                analysis.BackupsAndDisabledFeaturesBytes,
                analysis.CacheAndTemporaryDataBytes,
                analysis.ReclaimablePackageCount,
                analysis.CleanupRecommended,
                analysis.LastCleanupUtc);
            File.WriteAllText(cachePath, System.Text.Json.JsonSerializer.Serialize(entry));
        }
        catch
        {
            // The cache is an optimization only; a failed write must never
            // break the scan that produced the measurement.
        }
    }
}
