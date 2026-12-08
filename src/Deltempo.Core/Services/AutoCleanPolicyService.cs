using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace WinTempCleaner.Services;

/// <summary>One recorded unattended auto-clean run (or its preview).</summary>
public sealed class AutoCleanRunRecord
{
    public DateTime Utc { get; set; }
    public long FreedBytes { get; set; }
    public int FilesCleaned { get; set; }
    public bool WasPreview { get; set; }
}

public enum AutoCleanGateDecision
{
    Allow,
    PreviewOnly,
    WeeklyCapReached,
}

public sealed class AutoCleanGateResult
{
    public AutoCleanGateDecision Decision { get; set; }
    public string Reason { get; set; } = string.Empty;
}

/// <summary>
/// The rails every unattended run obeys, in order: the first run
/// with preview enabled is preview-only (nothing deleted, run
/// recorded so the next one proceeds); a rolling weekly byte cap
/// blocks the run outright; per-run and ask-above thresholds stop
/// the run between categories. Caps of zero disable that rail.
/// History lives beside settings and is advisory-fail-safe:
/// corrupt files load as empty rather than breaking the timer.
/// </summary>
public static class AutoCleanPolicyService
{
    private const string HistoryFileName = "autoclean-history.json";
    private static readonly TimeSpan HistoryRetention = TimeSpan.FromDays(35);
    private const int MaxHistoryRecords = 500;

    public static string GetDefaultHistoryDirectory()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Deltempo");
    }

    public static List<AutoCleanRunRecord> LoadHistory(string? historyDirectory = null)
    {
        string path = Path.Combine(historyDirectory ?? GetDefaultHistoryDirectory(), HistoryFileName);
        if (!File.Exists(path))
        {
            return new List<AutoCleanRunRecord>();
        }

        try
        {
            return JsonSerializer.Deserialize<List<AutoCleanRunRecord>>(File.ReadAllText(path))
                ?? new List<AutoCleanRunRecord>();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new List<AutoCleanRunRecord>();
        }
    }

    public static void SaveHistory(IReadOnlyList<AutoCleanRunRecord> records, string? historyDirectory = null)
    {
        string dir = historyDirectory ?? GetDefaultHistoryDirectory();
        Directory.CreateDirectory(dir);
        var kept = records
            .Where(r => r.Utc >= DateTime.UtcNow - HistoryRetention)
            .OrderBy(r => r.Utc)
            .TakeLast(MaxHistoryRecords)
            .ToList();

        string target = Path.Combine(dir, HistoryFileName);
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(kept));
        File.Move(temp, target, overwrite: true);
    }

    public static AutoCleanRunRecord RecordRun(
        long freedBytes,
        int filesCleaned,
        bool wasPreview,
        string? historyDirectory = null,
        DateTime? nowUtc = null)
    {
        var history = LoadHistory(historyDirectory);
        var record = new AutoCleanRunRecord
        {
            Utc = nowUtc ?? DateTime.UtcNow,
            FreedBytes = Math.Max(0, freedBytes),
            FilesCleaned = Math.Max(0, filesCleaned),
            WasPreview = wasPreview,
        };
        history.Add(record);
        SaveHistory(history, historyDirectory);
        return record;
    }

    public static AutoCleanGateResult EvaluateStart(
        AppSettings settings,
        IReadOnlyList<AutoCleanRunRecord> history,
        DateTime? nowUtc = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(history);
        DateTime now = nowUtc ?? DateTime.UtcNow;

        if (settings.AutoCleanPreviewFirstRun && history.Count == 0)
        {
            return new AutoCleanGateResult
            {
                Decision = AutoCleanGateDecision.PreviewOnly,
                Reason = "First unattended run is preview-only: nothing was deleted. The next scheduled run proceeds normally.",
            };
        }

        if (settings.AutoCleanMaxBytesPerWeek > 0)
        {
            DateTime weekStart = now.AddDays(-7);
            long thisWeek = history
                .Where(r => !r.WasPreview && r.Utc >= weekStart)
                .Sum(r => r.FreedBytes);
            if (thisWeek >= settings.AutoCleanMaxBytesPerWeek)
            {
                return new AutoCleanGateResult
                {
                    Decision = AutoCleanGateDecision.WeeklyCapReached,
                    Reason = $"Weekly auto-clean cap reached ({thisWeek} bytes this week); this run was skipped.",
                };
            }
        }

        return new AutoCleanGateResult { Decision = AutoCleanGateDecision.Allow, Reason = string.Empty };
    }

    /// <summary>
    /// Checked between categories: once this run's measured freed
    /// total crosses a rail, remaining categories are left alone.
    /// </summary>
    public static (bool ShouldStop, string Reason) ShouldStopBeforeNextTarget(
        AppSettings settings,
        long cumulativeFreedThisRun)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.AutoCleanMaxBytesPerRun > 0 && cumulativeFreedThisRun >= settings.AutoCleanMaxBytesPerRun)
        {
            return (true, $"Per-run cap reached ({cumulativeFreedThisRun} bytes); remaining categories were left for the next run.");
        }

        if (settings.AutoCleanAskAboveBytes > 0 && cumulativeFreedThisRun > settings.AutoCleanAskAboveBytes)
        {
            return (true, $"Run exceeded the ask-first threshold ({cumulativeFreedThisRun} bytes); remaining categories were paused for review.");
        }

        return (false, string.Empty);
    }
}
