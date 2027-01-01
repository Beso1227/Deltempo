using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using WinTempCleaner.Core.Cleaning;
using WinTempCleaner.Core.Safety;
using WinTempCleaner.Models;
using WinTempCleaner.Services.Providers.CacheResolvers;

namespace WinTempCleaner.Services;

// CLI command handlers: deep-clean, restore-points, scan, smart-clean and clean.
public static partial class CliRunner
{

    // ─── DEEP CLEAN (1-CLICK ALL-IN-ONE) ───────────────────────────────

    private static async Task<int> HandleDeepCleanAsync(string[] args)
    {
        bool isJson = HasFlag(args, "--json", "-j");
        bool silent = HasFlag(args, "--silent", "-s");
        bool yesPrompt = HasFlag(args, "--yes", "-y");
        bool purgeAllVss = HasFlag(args, "--purge-all-restore-points");
        bool dryRun = HasFlag(args, "--dry-run", "-d");

        if (!silent && !isJson)
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine(@"  [Deltempo 1-Click Deep Clean]");
            Console.ForegroundColor = ConsoleColor.Gray;
            Console.WriteLine($"  Autonomous full-system optimization: RAM flush, {CleanerService.GetDefaultTargets().Count} disk scopes, DISM & VSS.");
            Console.ResetColor();
            if (dryRun)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("  [DRY RUN — SIMULATION ONLY. No files, memory or system state will be changed.]");
                Console.ResetColor();
            }
            Console.WriteLine();
        }

        if (!yesPrompt && !dryRun)
        {
            // Output modes are not consent: --silent/--json only change formatting.
            // The prompt goes to stderr in those modes so stdout stays machine-readable;
            // empty/EOF input cancels (fail-closed, like force-delete).
            Console.ForegroundColor = ConsoleColor.Yellow;
            (silent || isJson ? Console.Error : Console.Out).Write("  Execute autonomous deep clean now? [y/N]: ");
            Console.ResetColor();
            var key = Console.ReadLine()?.Trim().ToLowerInvariant();
            if (key != "y" && key != "yes")
            {
                if (!silent && !isJson) Console.WriteLine("  Cancelled by user.");
                return 0;
            }
            Console.WriteLine();
        }

        using var cts = new CancellationTokenSource();
        bool animate = CliPresentation.ShouldAnimate(args);
        int progressFrame = 0;
        var progress = new Progress<DeepCleanProgress>(p =>
        {
            if (!silent && !isJson)
            {
                CliPresentation.RenderProgress(
                    p.OverallPercent * 100.0,
                    p.DetailMessage,
                    animate,
                    progressFrame++);
            }
        });

        var result = await DeepCleanEngine.ExecuteDeepCleanAsync(
            logAction: (msg, lvl) => { },
            progress: progress,
            purgeAllRestorePoints: purgeAllVss,
            dryRun: dryRun,
            ct: cts.Token).ConfigureAwait(false);

        if (!silent && !isJson)
        {
            Console.WriteLine("\n");
            Console.ForegroundColor = result.DryRun ? ConsoleColor.Yellow : ConsoleColor.Green;
            Console.WriteLine("  ╔══════════════════════════════════════════════════════════════════╗");
            Console.WriteLine(result.DryRun
                ? "  ║        1-CLICK DEEP CLEAN — DRY RUN (NOTHING DELETED)          ║"
                : "  ║              ✓ 1-CLICK DEEP CLEAN COMPLETED                     ║");
            Console.WriteLine("  ╚══════════════════════════════════════════════════════════════════╝");
            Console.ResetColor();
            Console.WriteLine();
            Console.WriteLine($"  💾 {(result.DryRun ? "Projected Disk Junk" : "Total Disk Junk Purged")} : {result.FormattedDiskFreed} ({result.FilesDeleted:N0} files)");
            Console.WriteLine($"  🧠 {(result.DryRun ? "RAM Projection" : "RAM Memory Recovered")}   : {result.FormattedRamFreed}");
            Console.WriteLine($"  📁 Categories Processed   : {result.CategoriesProcessed} scopes");
            Console.WriteLine($"  ⏱️  Execution Duration    : {result.Duration.TotalSeconds:0.1}s");
            Console.WriteLine();

            if (result.SummaryHighlights.Count > 0)
            {
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine("  Highlights:");
                Console.ResetColor();
                foreach (var h in result.SummaryHighlights)
                {
                    Console.WriteLine($"    • {h}");
                }
                Console.WriteLine();
            }
        }
        else if (isJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                timestamp = DateTime.UtcNow,
                dryRun = result.DryRun,
                diskFreedBytes = result.DiskFreedBytes,
                formattedDiskFreed = result.FormattedDiskFreed,
                ramFreedBytes = result.RamFreedBytes,
                formattedRamFreed = result.FormattedRamFreed,
                filesDeleted = result.FilesDeleted,
                foldersDeleted = result.FoldersDeleted,
                categoriesProcessed = result.CategoriesProcessed,
                dismCleaned = result.DismCleaned,
                restorePointsCleaned = result.RestorePointsCleaned,
                durationSeconds = result.Duration.TotalSeconds,
                highlights = result.SummaryHighlights
            }, new JsonSerializerOptions { WriteIndented = true }));
        }

        return 0;
    }

    // ─── RESTORE POINTS COMMAND ────────────────────────────────────────

    private static async Task<int> HandleRestorePointsAsync(string[] args)
    {
        bool isJson = HasFlag(args, "--json", "-j");
        bool clean = HasFlag(args, "--clean", "-c") || HasFlag(args, "--purge");
        bool purgeAll = HasFlag(args, "--all");

        if (!ElevationService.IsRunAsAdmin())
        {
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { error = "Administrator privileges required to query or clean restore points." }));
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("  ❌ Error: Managing Windows Restore Points requires elevated Administrator privileges.");
                Console.ResetColor();
            }
            return 1;
        }

        var detailedInfo = await RestorePointManagerService.QueryDetailedRestorePointsAsync();
        long used = detailedInfo.UsedBytes;
        int count = detailedInfo.SnapshotCount;

        string subCmd = args.Length > 1 && !args[1].StartsWith("-") ? args[1].ToLowerInvariant() : "";
        bool isList = subCmd == "list" || subCmd == "ls" || HasFlag(args, "--list", "-l");
        bool isPrune = subCmd == "prune" || clean;

        if (isPrune)
        {
            if (!isJson)
            {
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine($"  🛡️ Cleaning Windows System Restore Points (Safe mode: {(purgeAll ? "Purge All" : "Keep Latest")})...");
                Console.ResetColor();
            }

            var (ok, reclaimed, msg) = await CleanerService.CleanRestorePointsAsync(purgeAll, (m, l) => { });

            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    success = ok,
                    reclaimedBytes = reclaimed,
                    formattedReclaimed = TargetFolderInfo.FormatBytes(reclaimed),
                    message = msg
                }, new JsonSerializerOptions { WriteIndented = true }));
            }
            else
            {
                Console.ForegroundColor = ok ? ConsoleColor.Green : ConsoleColor.Yellow;
                Console.WriteLine($"  {(ok ? "✓" : "⚠️")} {msg} Reclaimed: {TargetFolderInfo.FormatBytes(reclaimed)}");
                Console.ResetColor();
            }
            return ok ? 0 : 1;
        }

        if (isJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                usedBytes = used,
                formattedUsed = TargetFolderInfo.FormatBytes(used),
                snapshotCount = count,
                points = detailedInfo.Points.Select(p => new
                {
                    sequence = p.SequenceNumber,
                    description = p.Description,
                    eventType = p.EventType,
                    creationTime = p.FormattedTime,
                    shadowId = p.ShadowId
                })
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("  🛡️ Windows System Restore Points & Shadow Copies (VSS):");
            Console.ResetColor();
            Console.WriteLine($"     Used Shadow Storage: {TargetFolderInfo.FormatBytes(used)}");
            Console.WriteLine($"     Detected Snapshots : {count}");
            Console.WriteLine();

            if (detailedInfo.Points.Count > 0)
            {
                Console.WriteLine("  Recorded Restore Points:");
                foreach (var pt in detailedInfo.Points)
                {
                    Console.WriteLine($"    • [#{pt.SequenceNumber}] {pt.FormattedTime} - {pt.Description} ({pt.EventType})");
                }
                Console.WriteLine();
            }

            Console.WriteLine("  💡 Run 'deltempo restore-points --clean' to safely prune older points (keeping newest).");
            Console.WriteLine("  💡 Run 'deltempo restore-points --clean --all' to purge all shadow copies.");
        }

        return 0;
    }

    // ─── SCAN COMMAND ──────────────────────────────────────────────────

    private static async Task<int> HandleScanAsync(string[] args)
    {
        bool isJson = HasFlag(args, "--json", "-j");
        bool silent = HasFlag(args, "--silent", "-s");
        bool safeMode = !HasFlag(args, "--unsafe"); // DevSkim: ignore DS172412
        string? filter = GetFilterKeyword(args, 1);

        var allTargets = ResolveTargets();
        var targets = string.IsNullOrWhiteSpace(filter)
            ? allTargets
            : allTargets.Where(t => MatchesFilter(t, filter)).ToList();

        if (targets.Count == 0)
        {
            if (!silent && !isJson)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"  ⚠️ No categories matched keyword '{filter}'. Showing all available targets.");
                Console.ResetColor();
            }
            targets = allTargets;
        }

        if (!silent && !isJson)
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine($"  🔍 [Deltempo] Scanning {targets.Count} Windows & User Profile directories (Safety Shield: {(safeMode ? "ACTIVE" : "OFF")})...\n");
            Console.ResetColor();
        }

        // Zero detected orphans is only meaningful when the AppModel evidence was readable.
        // Resolve the status CONCURRENTLY with the target scans: a skipped orphan scan must
        // be reported, but its repository walk must not add to the wall-clock scan time.
        var orphanStatusTask = Task.Run(() =>
        {
            _ = StoreAppOrphanResolver.Resolve(out var orphanDetectionStatus);
            return orphanDetectionStatus;
        });

        using var cts = new CancellationTokenSource();
        var cleanerService = new CleanerService();
        var tasks = targets.Select(t => cleanerService.ScanFolderAsync(
            t, (msg, level) => { }, cts.Token,
            safeMode24Hours: safeMode,
            forceSystemAnalysis: true)).ToList();
        await Task.WhenAll(tasks);
        var orphanDetectionStatus = await orphanStatusTask;

        // Sort by reclaimable size descending so largest appear at the top
        var sortedTargets = targets.OrderByDescending(t => t.SizeBytes).ToList();
        long totalBytes = sortedTargets.Sum(t => t.SizeBytes);
        int totalFiles = sortedTargets.Sum(t => t.FileCount);
        long totalProtectedBytes = sortedTargets.Sum(t => t.ProtectedBytes);
        long totalReviewRequiredBytes = sortedTargets.Sum(t => t.ReviewRequiredBytes);

        if (isJson)
        {
            var jsonObj = new
            {
                timestamp = DateTime.UtcNow,
                totalReclaimableBytes = totalBytes,
                formattedTotal = TargetFolderInfo.FormatBytes(totalBytes),
                totalFiles = totalFiles,
                totalProtectedBytes = totalProtectedBytes,
                totalReviewRequiredBytes = totalReviewRequiredBytes,
                totalDiscoveredBytes = totalBytes + totalProtectedBytes + totalReviewRequiredBytes,
                filterApplied = filter,
                storeAppOrphanDetection = orphanDetectionStatus.ToString(),
                categories = sortedTargets.Select(t => new
                {
                    id = t.Id,
                    name = t.Name,
                    category = t.Category,
                    sizeBytes = t.SizeBytes,
                    formattedSize = t.FormattedSize,
                    fileCount = t.FileCount,
                    folderCount = t.FolderCount,
                    protectedBytes = t.ProtectedBytes,
                    reviewRequiredBytes = t.ReviewRequiredBytes
                })
            };
            Console.WriteLine(JsonSerializer.Serialize(jsonObj, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }

        if (!silent)
        {
            Console.WriteLine("  ┌────────────────────────────────────────┬──────────┬─────────────────┐");
            Console.WriteLine($"  │ {"CATEGORY",-38} │ {"FILES",-8} │ {"RECLAIMABLE",-15} │");
            Console.WriteLine("  ├────────────────────────────────────────┼──────────┼─────────────────┤");
            foreach (var t in sortedTargets)
            {
                Console.Write($"  │ {t.Name,-38} │ {t.FileCount,8:N0} │ ");
                if (t.SizeBytes > 1024L * 1024 * 1024)
                    Console.ForegroundColor = ConsoleColor.Cyan;
                else if (t.SizeBytes > 50L * 1024 * 1024)
                    Console.ForegroundColor = ConsoleColor.Yellow;
                else if (t.SizeBytes == 0)
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                else
                    Console.ForegroundColor = ConsoleColor.White;

                Console.Write($"{t.FormattedSize,15}");
                Console.ResetColor();
                Console.WriteLine(" │");
            }
            Console.WriteLine("  └────────────────────────────────────────┴──────────┴─────────────────┘");

            Console.WriteLine();
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"  ✓ Total Reclaimable Space: {TargetFolderInfo.FormatBytes(totalBytes)} ({totalFiles:N0} files ready for cleanup)");
            Console.ResetColor();
            if (totalProtectedBytes > 0 || totalReviewRequiredBytes > 0)
            {
                Console.ForegroundColor = ConsoleColor.DarkYellow;
                Console.WriteLine($"  ⦸ Held back by safety policy: {TargetFolderInfo.FormatBytes(totalProtectedBytes)} protected + {TargetFolderInfo.FormatBytes(totalReviewRequiredBytes)} review-required (not counted as reclaimable)");
                Console.ResetColor();
            }

            if (safeMode)
            {
                Console.ForegroundColor = ConsoleColor.DarkCyan;
                Console.WriteLine("  🛡️ Safety Shield: ACTIVE (Files modified in the last 24h are protected)");
                Console.ResetColor();
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("  🛡️ Safety Shield: OFF (All files included regardless of modification age)");
                Console.ResetColor();
            }

            if (orphanDetectionStatus == StoreAppOrphanDetectionStatus.EvidenceUnavailable)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("  ⚠️ " + StoreAppOrphanResolver.EvidenceUnavailableMessage);
                Console.ResetColor();
            }

            if (totalBytes > 0)
            {
                Console.ForegroundColor = ConsoleColor.DarkCyan;
                Console.WriteLine($"  💡 Tip: Run 'deltempo clean{(string.IsNullOrWhiteSpace(filter) ? "" : " " + filter)}' to purge ready caches, or 'deltempo clean --unsafe' to include all files."); // DevSkim: ignore DS172412
                Console.ResetColor();
            }
        }

        return 0;
    }

    // ─── SMART CLEAN COMMAND ───────────────────────────────────────────

    private static async Task<int> HandleSmartCleanAsync(string[] args)
    {
        var smartArgs = args.Concat(new[] { "--smart" }).ToArray();
        return await HandleCleanAsync(smartArgs);
    }

    // ─── CLEAN COMMAND ─────────────────────────────────────────────────

    private static async Task<int> HandleCleanAsync(string[] args)
    {
        bool isJson = HasFlag(args, "--json", "-j");
        bool safeMode = !HasFlag(args, "--unsafe"); // DevSkim: ignore DS172412
        bool cleanAll = HasFlag(args, "--all");
        bool smartOnly = HasFlag(args, "--smart", "--safe-only");
        bool sendToRecycle = HasFlag(args, "--recycle-bin", "--recycle", "-r");
        bool emptyRecycleBin = HasFlag(args, "--empty-recycle-bin", "--purge-recycle-bin");
        bool dryRun = HasFlag(args, "--dry-run", "-d");
        bool yesPrompt = HasFlag(args, "--yes", "-y");
        bool silent = HasFlag(args, "--silent", "-s");

        // --recycle-bin is a per-invocation flag, not a preference change. It used to
        // call SettingsService.Update, which PERSISTED SendToRecycleBin = true into
        // settings.json and was never restored - so one `clean --recycle-bin` in a
        // scheduled task silently changed the GUI's behaviour for every later run.
        // Capture the effective value for this process only; the settings file is untouched.
        string? exportPath = GetOptionValue(args, "--export");
        string? filter = GetFilterKeyword(args, 1);
        bool recycleBinSetting = sendToRecycle || SettingsService.Current.SendToRecycleBin;

        var allTargets = ResolveTargets();
        var selectedTargets = allTargets
            .Where(t =>
            {
                if (!string.IsNullOrWhiteSpace(filter) && !MatchesFilter(t, filter))
                {
                    return false;
                }

                if (string.IsNullOrWhiteSpace(filter))
                {
                    // No filter: only safe-mode-eligible scopes may run.
                    if (!t.IsSafeModeEligible) return false;
                }
                else
                {
                    // A filter may broaden *which* eligible scopes are picked, but it must
                    // not waive the consent gates below. Only naming a scope exactly (by
                    // Id or full Name) counts as explicitly requesting that scope: a broad
                    // substring such as "windows" or "system" must not silently authorize
                    // the irreversible DISM /ResetBase scope, restore-point pruning, or
                    // Recycle Bin emptying.
                    string wanted = filter.Trim();
                    bool exactNamed =
                        string.Equals(wanted, t.Id, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(wanted, t.Name, StringComparison.OrdinalIgnoreCase);
                    if (!t.IsSafeModeEligible && !exactNamed) return false;
                    if (t.IsOrphanedAppFolder && !cleanAll && !exactNamed) return false;
                    if (t.IsSpecialShellTarget && !cleanAll && !emptyRecycleBin && !exactNamed) return false;
                    if (t.Id == "SystemRestorePoints" && !cleanAll && !exactNamed) return false;
                }

                if (t.RequiresAdmin && !t.HasAccess) return false;
                if (smartOnly && (!t.IsSafeModeEligible || t.IsOrphanedAppFolder)) return false;

                return true;
            })
            .ToList();

        // Multi-minute servicing scopes run last so the bulk of a clean finishes
        // in seconds instead of parking behind DISM (see OrderTargetsForCleaning).
        selectedTargets = CleanerService.OrderTargetsForCleaning(selectedTargets);

        // Check if an explicit filter requested a category that requires admin elevation
        if (!string.IsNullOrWhiteSpace(filter) && selectedTargets.Count > 0 && selectedTargets.All(t => t.RequiresAdmin && !t.HasAccess))
        {
            if (!silent && !isJson)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"  ❌ The requested category '{selectedTargets[0].Name}' requires elevated Administrator privileges.");
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("  Please run PowerShell or Command Prompt as Administrator to clean protected system scopes.");
                Console.ResetColor();
            }
            else if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { error = "Administrator privileges required for requested category." }));
            }
            return 1;
        }

        if (selectedTargets.Count == 0)
        {
            if (!silent) Console.WriteLine($"  ⚠️ No targets matched filter '{filter}'. Use 'deltempo scan' to view available categories.");
            return 1;
        }

        if (dryRun)
        {
            if (!silent && !isJson)
            {
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine($"  [DRY RUN SIMULATION] Deltempo would clean {selectedTargets.Count} categories (Safety Shield: {(safeMode ? "ACTIVE" : "OFF")})\n");
                Console.ResetColor();
            }

            bool applyShield = safeMode;
            long dryTotal = 0;
            int dryFiles = 0;
            var dryResults = new List<(string Name, long PlannedBytes, string Formatted, int PlannedFiles, int Protected, int ReviewRequired)>();

            // The dry-run planner used to be called with no token, so CreatePlan defaulted to
            // CancellationToken.None and a --dry-run over a multi-GB tree was uninterruptible.
            // Ctrl+C now cancels it, and the partial plan is reported as partial rather than
            // presented as a complete projection.
            using var dryRunCts = new CancellationTokenSource();
            ConsoleCancelEventHandler cancelHandler = (_, e) =>
            {
                e.Cancel = true;
                dryRunCts.Cancel();
            };
            Console.CancelKeyPress += cancelHandler;
            bool dryRunCancelled = false;

            try
            {
                foreach (var t in selectedTargets)
                {
                    if (t.IsSpecialShellTarget && t.Id == "RecycleBin")
                    {
                        var (size, count) = CleanerService.QueryRecycleBinInfo();
                        if (size > 0 || count > 0)
                        {
                            dryTotal += size;
                            dryFiles += count;
                            dryResults.Add((t.Name, size, TargetFolderInfo.FormatBytes(size), count, 0, 0));
                        }
                        continue;
                    }

                    if (t.Id == "SystemRestorePoints")
                    {
                        var (used, count) = CleanerService.QueryShadowStorageInfo();
                        if (used > 0 || count > 0)
                        {
                            dryTotal += used;
                            dryFiles += count;
                            dryResults.Add((t.Name, used, TargetFolderInfo.FormatBytes(used), count, 0, 0));
                        }
                        continue;
                    }

                    var directories = CleanerService.ResolveDirectoriesForFolderPublic(t);
                    if (directories.Count == 0) continue;

                    var plan = CleanupPlanner.CreatePlan(
                        scopeId: t.Id,
                        scopeName: t.Name,
                        directories: directories,
                        category: t.Category,
                        apply24HourShield: applyShield && t.IsSafeModeEligible,
                        sendToRecycleBin: recycleBinSetting,
                        ct: dryRunCts.Token);

                    long scopePlanned = plan.Actions.Where(a => a.Action != IntendedCleanupAction.SkipProtected &&
                        a.Action != IntendedCleanupAction.SkipReviewRequired).Sum(a => a.SizeBytes);
                    int scopeFiles = plan.Actions.Count(a => a.Action != IntendedCleanupAction.SkipProtected &&
                        a.Action != IntendedCleanupAction.SkipReviewRequired);

                    dryTotal += scopePlanned;
                    dryFiles += scopeFiles;

                    dryResults.Add((t.Name, scopePlanned, TargetFolderInfo.FormatBytes(scopePlanned), scopeFiles,
                        plan.Actions.Count(a => a.Action == IntendedCleanupAction.SkipProtected),
                        plan.Actions.Count(a => a.Action == IntendedCleanupAction.SkipReviewRequired)));
                }

                dryRunCancelled = dryRunCts.IsCancellationRequested;
            }
            finally
            {
                Console.CancelKeyPress -= cancelHandler;
            }

            if (dryRunCancelled && !silent && !isJson)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("  ⚠️  Dry run cancelled — figures below cover only the categories scanned so far.");
                Console.ResetColor();
            }

            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    dryRun = true,
                    cancelled = dryRunCancelled,
                    safetyShieldActive = safeMode,
                    totalReclaimableBytes = dryTotal,
                    formattedTotal = TargetFolderInfo.FormatBytes(dryTotal),
                    totalFiles = dryFiles,
                    categories = dryResults.Select(r => new { r.Name, plannedBytes = r.PlannedBytes, r.Formatted, plannedFiles = r.PlannedFiles, protectedCount = r.Protected, reviewRequiredCount = r.ReviewRequired })
                }, new JsonSerializerOptions { WriteIndented = true }));
                // A cancelled projection is not a complete one; do not report it as success.
                return dryRunCancelled ? 130 : 0;
            }

            foreach (var r in dryResults.Where(r => r.PlannedBytes > 0))
            {
                Console.WriteLine($"    • Would purge {r.Name}: {r.Formatted} ({r.PlannedFiles} files)");
            }
            Console.WriteLine();
            Console.ForegroundColor = dryRunCancelled ? ConsoleColor.Yellow : ConsoleColor.Green;
            Console.WriteLine(dryRunCancelled
                ? $"  ⚠️  Dry Run Cancelled after {TargetFolderInfo.FormatBytes(dryTotal)} in {dryFiles:N0} files (partial projection)."
                : $"  ✓ Dry Run Complete: {TargetFolderInfo.FormatBytes(dryTotal)} in {dryFiles:N0} files would be reclaimed (after safety filtering).");
            Console.ResetColor();
            return dryRunCancelled ? 130 : 0;
        }

        if (!yesPrompt)
        {
            // Consent is fail-closed and is not substituted by output modes: --silent and
            // --json only change formatting, never authorization (that is what --yes is
            // for, per the help text). An empty answer or EOF (redirected/closed stdin)
            // cancels. In silent/JSON mode the prompt goes to stderr so stdout stays
            // machine-readable.
            TextWriter promptOut = (silent || isJson) ? Console.Error : Console.Out;
            if (!silent && !isJson)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                promptOut.WriteLine($"  Selected {selectedTargets.Count} categories for cleanup (Safety Shield: {(safeMode ? "ACTIVE (<24h protected)" : "OFF")}):");
                Console.ResetColor();
                foreach (var t in selectedTargets.Take(6))
                {
                    Console.WriteLine($"    • {t.Name}");
                }
                if (selectedTargets.Count > 6)
                {
                    Console.WriteLine($"    • ... and {selectedTargets.Count - 6} more categories");
                }
                Console.WriteLine();
                Console.ForegroundColor = ConsoleColor.Yellow;
            }
            promptOut.Write("  Proceed with precision clean? [y/N]: ");
            Console.ResetColor();
            var key = Console.ReadLine()?.Trim().ToLowerInvariant();
            if (key != "y" && key != "yes")
            {
                if (!silent && !isJson) Console.WriteLine("  • Cleanup cancelled by user.");
                return 0;
            }
            Console.WriteLine();
        }

        if (!silent && !isJson)
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine($"  🧹 [Deltempo] Purging {selectedTargets.Count} categories (Safety Shield: {(safeMode ? "ACTIVE" : "OFF")})...\n");
            Console.ResetColor();
        }

        using var cts = new CancellationTokenSource();
        var cleanerService = new CleanerService();
        long totalFreed = 0;
        int totalFilesDeleted = 0;
        int totalFoldersDeleted = 0;
        int totalFilesSkipped = 0;
        int totalFilesFailed = 0;
        int totalFilesInUse = 0;
        int totalFilesShielded = 0;
        int totalFilesPolicy = 0;
        long totalRecycledBytes = 0;
        int totalRecycledFiles = 0;
        int failedCategories = 0;

        int currentIdx = 0;
        bool animateClean = CliPresentation.ShouldAnimate(args);
        foreach (var target in selectedTargets)
        {
            currentIdx++;
            if (!silent && !isJson)
            {
                double pct = (double)currentIdx / selectedTargets.Count * 100.0;
                CliPresentation.RenderProgress(
                    pct,
                    $"Cleaning {target.Name}",
                    animateClean,
                    currentIdx,
                    barWidth: 18,
                    detailWidth: 40);
            }

            var (freed, filesDel, foldersDel, filesSkip, filesFailed) = await cleanerService.CleanFolderAsync(
                target,
                safeMode,
                (msg, level) => { },
                progress => { },
                cts.Token);

            totalFreed += freed;
            totalFilesDeleted += filesDel;
            totalFoldersDeleted += foldersDel;
            totalFilesSkipped += filesSkip;
            totalFilesFailed += filesFailed;
            if (target.LastTransactionResult != null)
            {
                totalFilesInUse += target.LastTransactionResult.InUseLockedCount;
                totalFilesShielded += target.LastTransactionResult.RecentShieldedCount;
                totalFilesPolicy += target.LastTransactionResult.PolicyProtectedCount;
                totalRecycledBytes += target.LastTransactionResult.RecycledBytes;
                totalRecycledFiles += target.LastTransactionResult.RecycledCount;
            }
            if (filesFailed > 0 || target.HasError)
            {
                failedCategories++;
            }
        }

        if (!silent && !isJson)
        {
            CliPresentation.RenderProgress(
                100,
                "Completed precision clean",
                animateClean,
                0,
                barWidth: 18,
                detailWidth: 40);
            Console.WriteLine("\n");
        }

        var summary = new CleanSummary
        {
            TotalFreedBytes = totalFreed,
            TotalFilesDeleted = totalFilesDeleted,
            TotalFoldersDeleted = totalFoldersDeleted,
            TotalFilesSkipped = totalFilesSkipped,
            TotalFilesInUse = totalFilesInUse,
            TotalFilesRecentShielded = totalFilesShielded,
            TotalFilesPolicyProtected = totalFilesPolicy,
            TotalFilesFailed = totalFilesFailed,
            TotalRecycledBytes = totalRecycledBytes,
            TotalRecycledFiles = totalRecycledFiles,
            ElapsedTime = TimeSpan.Zero
        };

        // A run is only "successful" when every category completed and nothing failed.
        // The previous hardcoded `success = true` meant a --json consumer could not tell
        // this apart from a run in which every single deletion had errored: CleanFolderAsync
        // swallowed its exceptions, returned zeros, and the CLI still exited 0 while
        // printing "Successfully reclaimed 0 B".
        bool allSucceeded = failedCategories == 0 && totalFilesFailed == 0;
        bool anyWorkDone = totalFilesDeleted > 0 || totalFoldersDeleted > 0;

        if (isJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                success = allSucceeded,
                partial = !allSucceeded && anyWorkDone,
                totalFreedBytes = totalFreed,
                formattedFreed = summary.FormattedFreedSize,
                totalFilesDeleted = totalFilesDeleted,
                totalFoldersDeleted = totalFoldersDeleted,
                totalFilesSkipped = totalFilesSkipped,
                totalFilesInUse = totalFilesInUse,
                totalFilesRecentShielded = totalFilesShielded,
                totalFilesPolicyProtected = totalFilesPolicy,
                totalFilesFailed = totalFilesFailed,
                totalRecycledBytes = totalRecycledBytes,
                totalRecycledFiles = totalRecycledFiles,
                failedCategories = failedCategories,
                safetyShield = safeMode
            }, new JsonSerializerOptions { WriteIndented = true }));

            // 0 = clean, 1 = partial, 2 = nothing succeeded. Distinct exit codes let a
            // scheduled task or CI step detect a failed clean without parsing stdout.
            return allSucceeded ? 0 : (anyWorkDone ? 1 : 2);
        }

        if (!silent)
        {
            if (allSucceeded)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"  ✨ CLEANUP COMPLETE: Successfully reclaimed {summary.FormattedFreedSize}!");
                Console.WriteLine($"     • Files purged:    {totalFilesDeleted:N0}");
                Console.WriteLine($"     • Folders removed: {totalFoldersDeleted:N0}");
                Console.WriteLine($"     • Files held back by safety policy: {totalFilesSkipped:N0}");
            }
            else
            {
                Console.ForegroundColor = anyWorkDone ? ConsoleColor.Yellow : ConsoleColor.Red;
                Console.WriteLine(anyWorkDone
                    ? $"  ⚠️  CLEANUP COMPLETED WITH ERRORS: reclaimed {summary.FormattedFreedSize} before failing."
                    : $"  ❌ CLEANUP FAILED: no files could be removed.");
                Console.WriteLine($"     • Files purged:    {totalFilesDeleted:N0}");
                Console.WriteLine($"     • Folders removed: {totalFoldersDeleted:N0}");
                Console.WriteLine($"     • Files held back by safety policy: {totalFilesSkipped:N0}");
                Console.WriteLine($"     • Files FAILED:    {totalFilesFailed:N0} across {failedCategories:N0} categories");
            }
            Console.ResetColor();
        }

        if (!string.IsNullOrEmpty(exportPath))
        {
            try
            {
                string report = CleanerService.GenerateAuditReport(selectedTargets, summary, safeMode);
                File.WriteAllText(exportPath, report);
                if (!silent) Console.WriteLine($"\n  📄 Audit report exported to: {exportPath}");
            }
            catch (Exception ex)
            {
                if (!silent) Console.WriteLine($"\n  ⚠️ Failed to write audit report: {ex.Message}");
            }
        }

        return allSucceeded ? 0 : (anyWorkDone ? 1 : 2);
    }
}
