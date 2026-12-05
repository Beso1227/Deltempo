using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using WinTempCleaner.Core.Diagnostics;
using WinTempCleaner.Core.Safety;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;

public sealed record BlockedTrace(string TypeBadge, string PathOrKey, string Reason);

public sealed record CompleteEraseResult(
    PurgeResult Purge,
    IReadOnlyList<BlockedTrace> Blocked,
    bool RestorePointCreated,
    string? AbortReason,
    string? BackupPath);

public sealed class CompleteEraseOptions
{
    public bool CreateRestorePoint { get; set; }
    public bool SaveBackup { get; set; }
}

/// <summary>
/// One-click "the app was never installed" cleanup after a successful uninstall.
/// It selects every trace, preflights the safety gates, optionally checkpoints and backs up
/// system changes, then purges with cancellation and progress. The safety denylist is never
/// widened: blocked items are deselected and reported, not forced through.
/// </summary>
public static class CompleteEraseService
{
    public static void SelectAll(IEnumerable<LeftoverItem> items)
    {
        if (items == null) return;
        foreach (var item in items) item.IsSelected = true;
    }

    public static bool TouchesSystemState(IEnumerable<LeftoverItem> items) =>
        items.Any(i => i.IsSelected && i.Type is
            LeftoverType.RegistryKey or LeftoverType.RegistryValue or
            LeftoverType.Service or LeftoverType.ScheduledTask or LeftoverType.EnvironmentPath);

    public static IReadOnlyList<BlockedTrace> Preflight(
        IEnumerable<LeftoverItem> items,
        InstalledAppItem? app)
    {
        var blocked = new List<BlockedTrace>();
        if (items == null) return blocked;

        foreach (var item in items)
        {
            if (!item.IsSelected) continue;
            string? reason = RootLeftoverPurgeService.GetBlockReason(item, app);
            if (reason == null) continue;

            // Never hand a known-blocked item to the purge path.
            item.IsSelected = false;
            blocked.Add(new BlockedTrace(item.TypeBadge, item.PathOrKey, reason));
        }
        return blocked;
    }

    public static async Task<CompleteEraseResult> RunAsync(
        IEnumerable<LeftoverItem> items,
        InstalledAppItem? app,
        CompleteEraseOptions options,
        Action<string>? onProgress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        options ??= new CompleteEraseOptions();

        var all = items.ToList();
        SelectAll(all);
        var blocked = Preflight(all, app);
        var selected = all.Where(i => i.IsSelected).ToList();

        LiveDiagnostics.Event("uninstall", "start", new
        {
            app = app?.DisplayName ?? "Unknown",
            found = all.Count,
            selected = selected.Count,
            blocked = blocked.Count
        });

        foreach (var b in blocked)
        {
            onProgress?.Invoke($"Skipped {b.TypeBadge}: {b.PathOrKey} — {b.Reason}");
        }

        if (ct.IsCancellationRequested)
            return new CompleteEraseResult(new PurgeResult(), blocked, false, "Cancelled before purge.", null);

        if (options.CreateRestorePoint && TouchesSystemState(all))
        {
            onProgress?.Invoke("Creating a restore point before system changes...");
            var checkpoint = await SystemRestorePointService.CreateRestorePointAsync(
                $"Before Deltempo complete erase: {app?.DisplayName ?? "application"}");
            if (!checkpoint.Success)
            {
                string reason = $"No restore point was created - erase aborted: {checkpoint.Message}";
                LiveDiagnostics.Event("uninstall", "abort", new { reason });
                return new CompleteEraseResult(new PurgeResult(), blocked, false, reason, null);
            }
        }

        string? backupPath = null;
        if (options.SaveBackup)
        {
            backupPath = WriteBackup(all.Where(i => i.IsSelected).ToList(), app);
            onProgress?.Invoke($"Saved a backup of registry and PATH changes to {backupPath}");
        }

        var purge = await RootLeftoverPurgeService.PurgeLeftoversAsync(
            selected, app, ct, onProgress).ConfigureAwait(false);

        LiveDiagnostics.Event("uninstall", "end", new
        {
            app = app?.DisplayName ?? "Unknown",
            purged = purge.ItemsPurgedCount,
            reclaimed = purge.TotalReclaimedBytes,
            reboot = purge.RebootScheduledCount,
            errors = purge.ErrorsCount,
            blocked = blocked.Count
        });

        return new CompleteEraseResult(purge, blocked, options.CreateRestorePoint, null, backupPath);
    }

    private static string? WriteBackup(List<LeftoverItem> items, InstalledAppItem? app)
    {
        var entries = new List<object>();
        foreach (var item in items.Where(i => i.Type is
                     LeftoverType.RegistryValue or LeftoverType.EnvironmentPath))
        {
            string? value = ReadRegistryValue(item);
            entries.Add(new
            {
                item.TypeBadge,
                path = item.PathOrKey,
                name = item.SubKeyOrValueName,
                value
            });
        }

        if (entries.Count == 0) return null;

        try
        {
            string directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Deltempo", "uninstall-backups");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory,
                $"erase_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.json");
            File.WriteAllText(path, JsonSerializer.Serialize(new
            {
                createdUtc = DateTime.UtcNow,
                app = app?.DisplayName ?? "Unknown",
                entries
            }, new JsonSerializerOptions { WriteIndented = true }));
            return path;
        }
        catch
        {
            return null;
        }
    }

    private static string? ReadRegistryValue(LeftoverItem item)
    {
        try
        {
            var (rootKey, subKey) = RootLeftoverPurgeService.ParseRegistryHive(item.PathOrKey);
            if (rootKey == null) return null;
            using (rootKey)
            using (var key = rootKey.OpenSubKey(subKey))
            {
                if (key == null) return null;
                string name = item.Type == LeftoverType.EnvironmentPath &&
                              string.IsNullOrWhiteSpace(item.SubKeyOrValueName)
                    ? "Path"
                    : item.SubKeyOrValueName;
                object? value = string.IsNullOrEmpty(name)
                    ? key.GetValue(string.Empty)
                    : key.GetValue(name);
                return value?.ToString();
            }
        }
        catch
        {
            return null;
        }
    }
}
