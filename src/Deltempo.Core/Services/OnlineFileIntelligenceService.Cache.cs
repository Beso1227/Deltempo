using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Core.Diagnostics;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;

public static partial class OnlineFileIntelligenceService
{

    /// <summary>
    /// Hard cap on cached AI reports. The in-memory cache previously grew without
    /// eviction for the process lifetime (retention was all-or-nothing by file mtime),
    /// and once the file passed 32 MB the loader silently discarded the whole cache.
    /// </summary>
    private const int MaxCacheEntries = 2000;

    private static void TrimAiCache()
    {
        if (MemoryCache.Count <= MaxCacheEntries)
        {
            return;
        }

        var excess = MemoryCache
            .OrderBy(kvp => kvp.Value.AnalyzedAtUtc)
            .Take(MemoryCache.Count - MaxCacheEntries)
            .Select(kvp => kvp.Key)
            .ToList();
        foreach (string key in excess)
        {
            MemoryCache.TryRemove(key, out _);
        }
    }

    private static void LoadCache()
    {
        try
        {
            Dictionary<string, OnlineSafetyReport>? loaded = null;
            if (File.Exists(CacheFile) && new FileInfo(CacheFile).Length <= 32 * 1024 * 1024)
            {
                string json = File.ReadAllText(CacheFile);
                loaded = JsonSerializer.Deserialize<Dictionary<string, OnlineSafetyReport>>(json);
            }

            if (loaded != null)
            {
                foreach (var kvp in loaded)
                {
                    MemoryCache[kvp.Key] = kvp.Value;
                }
            }
        }
        catch { }

        TrimAiCache();
    }

    /// <summary>Coalesces the per-file cache writes into one.</summary>
    /// <remarks>
    /// SaveCache used to run on EVERY analyzed file, serializing the entire dictionary each
    /// time. BatchAnalyzeWithAiAsync fans out four-wide, so a 200-file batch performed 200
    /// full serializations and writes, each of a growing dictionary - O(n^2) disk I/O
    /// executed on the slowest thread in the batch. A pending flag plus a background flush
    /// bounds this to roughly one write per burst.
    /// </remarks>
    private static int _savePending;
    private static readonly object SaveGate = new();

    private static void SaveCache()
    {
        if (Interlocked.Exchange(ref _savePending, 1) == 1)
        {
            return; // a flush is already queued
        }

        _ = Task.Run(async () =>
        {
            try
            {
                // Small debounce so a burst collapses into a single write.
                await Task.Delay(750).ConfigureAwait(false);

                string dir = Path.GetDirectoryName(CacheFile)!;
                Directory.CreateDirectory(dir);

                // ConcurrentDictionary already gives a consistent-enough snapshot for a
                // cache; the ReaderWriterLockSlim that used to guard it protected nothing
                // and its read-lock-then-write-lock sequence left a window where the
                // serialized text could be written over a newer one.
                string json = JsonSerializer.Serialize(
                    MemoryCache,
                    new JsonSerializerOptions { WriteIndented = false });

                // Atomic replace (temp + move): a crash mid-write previously left a
                // truncated cache file that the loader then discarded wholesale.
                string tempCache = CacheFile + ".tmp-" + Guid.NewGuid().ToString("N");
                try
                {
                    File.WriteAllText(tempCache, json);
                    File.Move(tempCache, CacheFile, overwrite: true);
                }
                catch
                {
                    try { File.Delete(tempCache); } catch { }
                    throw;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"[Deltempo AI] Cache save failed: {ex.Message}");
            }
            finally
            {
                Interlocked.Exchange(ref _savePending, 0);
            }
        });
    }

    /// <summary>
    /// True for a provider refusal that applies to the ACCOUNT, not to one file.
    /// A timeout is excluded on purpose: a cold local model or one enormous file
    /// can time out on its own, and the next file may succeed.
    /// </summary>
    internal static bool IsAccountLevelRefusal(AiFailureKind kind) => kind is
        AiFailureKind.RateLimited or
        AiFailureKind.PaymentRequired or
        // An exhausted free-tier allowance is account-wide: every remaining file would
        // fail the same way, so the batch must stop instead of paying the timeout per file.
        AiFailureKind.FreeTierLimit or
        AiFailureKind.ProviderUnreachable or
        AiFailureKind.Authentication or
        AiFailureKind.ModelUnavailable;

    /// <summary>Forces any coalesced cache write to complete. Used by tests and shutdown.</summary>
    public static void FlushCache()
    {
        while (Interlocked.CompareExchange(ref _savePending, 0, 0) != 0)
        {
            Thread.Sleep(50);
        }
    }

}
