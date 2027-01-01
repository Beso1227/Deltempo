using System.Diagnostics;
using WinTempCleaner.Core.Cleaning;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;

public class DeepCleanProgress
{
    public string CurrentStage { get; set; } = "";
    public double OverallPercent { get; set; }
    public string DetailMessage { get; set; } = "";
}

public class DeepCleanResult
{
    public long DiskFreedBytes { get; set; }
    public long RamFreedBytes { get; set; }
    public int FilesDeleted { get; set; }
    public int FoldersDeleted { get; set; }
    public int FilesSkipped { get; set; }
    public int FilesFailed { get; set; }

    /// <summary>Bytes moved to the Recycle Bin: removed from their scopes but not yet
    /// freed on the volume. Kept separate from DiskFreedBytes so a recycle-mode run
    /// never claims space the drive did not receive.</summary>
    public long RecycledBytes { get; set; }
    public int RecycledCount { get; set; }
    public int CategoriesProcessed { get; set; }
    public bool DismCleaned { get; set; }
    public bool RestorePointsCleaned { get; set; }
    public TimeSpan Duration { get; set; }

    /// <summary>True when the result is a projection from --dry-run; nothing was changed.</summary>
    public bool DryRun { get; set; }

    public string FormattedDiskFreed => TargetFolderInfo.FormatBytes(DiskFreedBytes);
    public string FormattedRamFreed => TargetFolderInfo.FormatBytes(RamFreedBytes);
    public List<string> SummaryHighlights { get; set; } = new();
}

public static class DeepCleanEngine
{
    public static async Task<DeepCleanResult> ExecuteDeepCleanAsync(
        Action<string, LogLevel>? logAction = null,
        IProgress<DeepCleanProgress>? progress = null,
        bool purgeAllRestorePoints = false,
        bool skipDism = false,
        bool dryRun = false,
        IEnumerable<TargetFolderInfo>? targets = null,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var result = new DeepCleanResult();

        void Report(string stage, double pct, string detail)
        {
            progress?.Report(new DeepCleanProgress
            {
                CurrentStage = stage,
                OverallPercent = pct,
                DetailMessage = detail
            });
            logAction?.Invoke($"[{stage}] {detail}", LogLevel.Info);
        }

        // A dry run must never touch files, memory or system state. The CLI accepted
        // --dry-run but ignored it, so a "preview" deep clean actually deleted files.
        // Use the same deterministic planner as `clean --dry-run` and return a projection.
        if (dryRun)
        {
            result.DryRun = true;
            Report("Dry Run", 0.05, "Simulating deep clean — nothing will be deleted or optimized...");

            var plannerTargets = targets?.ToList() ?? CleanerService.GetDefaultTargets();

            // Same explicit-consent rule as the live path: orphaned folders and
            // deliberately unselected scopes are never included in a projection. A dry run
            // must not mutate the caller's target objects either - "nothing changed"
            // includes selection state, not just files, memory and system state.
            var plannedTargets = plannerTargets
                .Where(t => !t.IsOrphanedAppFolder && t.IsSafeModeEligible && t.HasAccess &&
                            !t.IsSpecialShellTarget && t.Id != "SystemRestorePoints")
                .ToList();
            result.CategoriesProcessed = plannedTargets.Count;

            int index = 0;
            foreach (var target in plannedTargets)
            {
                if (ct.IsCancellationRequested) break;
                index++;
                Report("Dry Run", 0.05 + (0.90 * index / Math.Max(1, plannedTargets.Count)),
                    $"Planning {target.Name} ({index}/{plannedTargets.Count})...");

                var directories = CleanerService.ResolveDirectoriesForFolderPublic(target);
                if (directories.Count == 0) continue;

                var plan = CleanupPlanner.CreatePlan(
                    scopeId: target.Id,
                    scopeName: target.Name,
                    directories: directories,
                    category: target.Category,
                    apply24HourShield: true,
                    sendToRecycleBin: SettingsService.Current.SendToRecycleBin,
                    ct: ct);

                // Projection must use the same accounting as a live run: only permanent
                // deletions free disk space. Recycle-Bin moves are reported separately,
                // and every skip class counts as skipped (the old projection counted
                // SkipRecent/SkipError as freed and never counted skips at all).
                result.DiskFreedBytes += plan.Actions
                    .Where(a => a.Action == IntendedCleanupAction.DeletePermanently)
                    .Sum(a => a.SizeBytes);
                result.RecycledBytes += plan.Actions
                    .Where(a => a.Action == IntendedCleanupAction.MoveToRecycleBin)
                    .Sum(a => a.SizeBytes);
                result.RecycledCount += plan.Actions.Count(a =>
                    a.Action == IntendedCleanupAction.MoveToRecycleBin);
                result.FilesDeleted += plan.Actions.Count(a =>
                    a.Action is IntendedCleanupAction.DeletePermanently or IntendedCleanupAction.MoveToRecycleBin);
                result.FilesSkipped += plan.Actions.Count(a =>
                    a.Action is IntendedCleanupAction.SkipProtected or IntendedCleanupAction.SkipReviewRequired
                        or IntendedCleanupAction.SkipRecent or IntendedCleanupAction.SkipError);
            }

            // pnputil package removals are real deletions but not filesystem actions,
            // so the planner above cannot see them. Project the read-only driver scan
            // too, otherwise a dry run understates what the live clean would do — but
            // only under the same conditions the live path runs it: the
            // DeviceDriverPackages scope must be in the planned set and the caller
            // must be elevated (the live CleanFolder gate). Projecting it otherwise
            // would overstate a live run that would skip pnputil entirely.
            bool pnputilProjected = plannedTargets.Any(t => t.Id == "DeviceDriverPackages") &&
                                    ElevationService.IsRunAsAdmin();
            if (pnputilProjected)
            {
                try
                {
                    var driverScan = await WindowsDriverMaintenanceService
                        .ScanSupersededDriverPackagesAsync(ct).ConfigureAwait(false);
                    if (driverScan.SupersededPackageCount > 0)
                    {
                        result.DiskFreedBytes += driverScan.TotalSupersededBytes;
                        result.FilesDeleted += driverScan.SupersededPackageCount;
                        result.SummaryHighlights.Add(
                            $"DRY RUN: {driverScan.SupersededPackageCount} superseded driver package(s) " +
                            $"(~{TargetFolderInfo.FormatBytes(driverScan.TotalSupersededBytes)}) would be removed with pnputil; no driver was touched.");
                    }
                }
                catch (Exception ex)
                {
                    result.SummaryHighlights.Add($"DRY RUN: driver package scan unavailable ({ex.Message}).");
                }
            }
            else
            {
                result.SummaryHighlights.Add(
                    "DRY RUN: pnputil driver removals not projected (DeviceDriverPackages scope not in the " +
                    "planned set or not elevated; a live run would skip them too).");
            }

            result.SummaryHighlights.Add(
                "Not projected — a live run would also attempt: RAM working-set flush; " +
                (skipDism
                    ? "DISM component cleanup (excluded here only because skipDism was requested); "
                    : "DISM StartComponentCleanup; ") +
                (purgeAllRestorePoints
                    ? "deletion of ALL shadow copies/restore points (--purge-all-restore-points was set)."
                    : "deletion of the oldest shadow copy/restore point."));
            result.SummaryHighlights.Add("DRY RUN — projection only. No files were deleted, no memory was flushed and no system repair was run.");
            result.Duration = sw.Elapsed;
            return result;
        }

        // =========================================================================
        // STAGE 1: Win32 Token Privilege Escalation
        // =========================================================================
        Report("Privilege Escalation", 0.05, "Activating SeBackupPrivilege & SeRestorePrivilege token rights...");
        CleanerService.EnableFileManagementPrivileges();

        if (ct.IsCancellationRequested) return result;

        // =========================================================================
        // STAGE 2: Deep RAM Optimization
        // =========================================================================
        Report("Memory Optimization", 0.15, "Flushing application Working Sets, Standby List & Modified Pages...");
        try
        {
            var ramRes = await MemoryOptimizerService.OptimizeRamAsync(null, ct);
            result.RamFreedBytes = ramRes.MeasuredAvailableDelta;
            if (ramRes.MeasuredAvailableDelta > 0)
            {
                result.SummaryHighlights.Add($"Available RAM increased: {ramRes.FormattedMeasuredDelta} ({ramRes.SucceededTargetCount}/{ramRes.RequestedTargetCount} targets confirmed; not cache freed)");
                logAction?.Invoke($"RAM Optimization: measured available memory increased by {ramRes.FormattedMeasuredDelta}", LogLevel.Success);
            }
            else if (ramRes.Success)
            {
                result.SummaryHighlights.Add($"RAM Optimization completed (rearranged pages, measured delta: {ramRes.FormattedMeasuredDelta})");
                logAction?.Invoke($"RAM Optimization completed. Measured available memory change: {ramRes.FormattedMeasuredDelta}", LogLevel.Info);
            }
        }
        catch (Exception ex)
        {
            logAction?.Invoke($"RAM optimization note: {ex.Message}", LogLevel.Warning);
        }

        if (ct.IsCancellationRequested) return result;

        // =========================================================================
        // STAGE 3: Target Pool Preparation
        // =========================================================================
        Report("Target Analysis", 0.30, "Selecting all 26 system & application junk pools for deep purge...");
        var cleaner = new CleanerService();
        var allTargets = targets?.ToList() ?? CleanerService.GetDefaultTargets();

        // Select all ACCESSIBLE targets, but never override a target that deliberately
        // declined selection. StoreAppOrphanResolver sets IsSelected = false with the
        // explicit comment "Requires explicit user consent", and IsSafeModeEligible = false;
        // the previous unconditional `t.IsSelected = t.HasAccess` silently discarded that
        // and would have swept whole uninstalled-application folders with no prompt.
        // Rulepack-supplied targets carry the same "not pre-approved" meaning.
        foreach (var t in allTargets)
        {
            bool requiresExplicitConsent =
                t.IsOrphanedAppFolder ||
                !t.IsSafeModeEligible;

            t.IsSelected = requiresExplicitConsent ? false : t.HasAccess;
        }

        var activeTargets = allTargets.Where(t => t.IsSelected && !t.IsSpecialShellTarget && t.Id != "SystemRestorePoints").ToList();
        result.CategoriesProcessed = activeTargets.Count;

        // =========================================================================
        // STAGE 4: Clean Disk & Application Scopes
        // =========================================================================
        Report("Disk Cleanup", 0.45, $"Purging {activeTargets.Count} categories of temporary files, caches & shaders...");

        int targetIndex = 0;
        foreach (var target in activeTargets)
        {
            if (ct.IsCancellationRequested) break;
            targetIndex++;

            double pct = 0.45 + (0.30 * ((double)targetIndex / activeTargets.Count));
            progress?.Report(new DeepCleanProgress
            {
                CurrentStage = "Disk Cleanup",
                OverallPercent = pct,
                DetailMessage = $"Cleaning {target.Name} ({targetIndex}/{activeTargets.Count})..."
            });

            var (freed, files, folders, skipped, failed) = await cleaner.CleanFolderAsync(
                target,
                safeMode24Hours: true,
                logAction: (msg, lvl) => logAction?.Invoke(msg, lvl),
                progressReport: _ => { },
                ct: ct);

            result.DiskFreedBytes += freed;
            result.FilesDeleted += files;
            result.FoldersDeleted += folders;
            result.FilesSkipped += skipped;
            result.FilesFailed += failed;
            if (target.LastTransactionResult != null)
            {
                result.RecycledBytes += target.LastTransactionResult.RecycledBytes;
                result.RecycledCount += target.LastTransactionResult.RecycledCount;
            }
        }

        if (ct.IsCancellationRequested) return result;

        // =========================================================================
        // STAGE 5: Windows Component Store Scavenging (DISM)
        // =========================================================================
        if (!skipDism && ElevationService.IsRunAsAdmin())
        {
            Report("Component Store Cleanup", 0.80, "Scavenging superseded Windows updates via DISM (WinSxS)...");
            try
            {
                var (ok, dismReclaimed, msg) = await CleanerService.RunDismComponentCleanupAsync(logAction, ct);
                result.DismCleaned = ok;
                if (ok)
                {
                    result.DiskFreedBytes += dismReclaimed;
                    result.SummaryHighlights.Add("Windows Component Store (WinSxS): superseded packages removed.");
                }
            }
            catch (Exception ex)
            {
                logAction?.Invoke($"DISM execution note: {ex.Message}", LogLevel.Info);
            }
        }

        if (ct.IsCancellationRequested) return result;

        // =========================================================================
        // STAGE 6: Windows System Restore Points Cleanup (VSS)
        // =========================================================================
        if (ElevationService.IsRunAsAdmin())
        {
            Report("Restore Points Cleanup", 0.90, purgeAllRestorePoints
                ? "Purging all Volume Shadow Copies & Restore Points..."
                : "Purging older System Restore Points (preserving latest restore point)...");
            try
            {
                var (ok, reclaimed, msg) = await CleanerService.CleanRestorePointsAsync(purgeAllRestorePoints, logAction, ct);
                result.RestorePointsCleaned = ok;
                if (reclaimed > 0)
                {
                    result.DiskFreedBytes += reclaimed;
                    result.SummaryHighlights.Add($"System restore points: {TargetFolderInfo.FormatBytes(reclaimed)} reclaimed.");
                }
            }
            catch (Exception ex)
            {
                logAction?.Invoke($"Restore point note: {ex.Message}", LogLevel.Info);
            }
        }

        // =========================================================================
        // STAGE 7: Finalize & Summary
        // =========================================================================
        sw.Stop();
        result.Duration = sw.Elapsed;

        string failedSuffix = result.FilesFailed > 0
            ? $", {result.FilesFailed:N0} failed"
            : string.Empty;
        result.SummaryHighlights.Insert(0, $"Total disk space reclaimed: {result.FormattedDiskFreed} ({result.FilesDeleted:N0} files deleted{failedSuffix})");

        Report("Complete", 1.0, $"Deep Clean complete. Reclaimed {result.FormattedDiskFreed} disk and {result.FormattedRamFreed} RAM.");

        return result;
    }
}
