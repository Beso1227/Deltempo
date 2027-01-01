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
    private static void ScanDirectoryList(
        TargetFolderInfo folder,
        IEnumerable<string> directories,
        string categoryTitle,
        Action<string, LogLevel> logAction,
        CancellationToken ct,
        bool safeMode24Hours = false)
    {
        // The card's numbers must be what CLEAN will actually deliver, not what the
        // policy merely does not refuse. The scan therefore runs the SAME safety engine
        // (FileSafetyEngine, with the scanner's attributes so it costs zero extra
        // filesystem round-trips) that CleanupPlanner runs, and reports:
        //   SizeBytes / FileCount      = eligible (deletable) files only
        //   ProtectedBytes             = policy-protected + unknown-with-shield bytes
        //   ReviewRequiredBytes        = review-tier bytes (shielded <24h, installers, ...)
        // so "Clean (12 GB)" can never quietly turn into "freed 3 GB".
        long totalBytes = 0;
        int fileCount = 0;
        long protectedBytes = 0;
        long reviewBytes = 0;
        int folderCount = 0;
        int unreadableCount = 0;
        var topCollector = new WinTempCleaner.Core.Scanning.TopFilesCollector(30);

        // The 24-hour shield applies at clean time as safeMode24Hours && IsSafeModeEligible;
        // the scan must apply exactly the same gate or the two numbers diverge.
        bool applyShield = safeMode24Hours && folder.IsSafeModeEligible;

        // Canonicalize the target roots once - they feed both the scanner and the
        // engine's containment check.
        var canonicalDirs = new List<string>();
        foreach (var dir in directories)
        {
            if (string.IsNullOrWhiteSpace(dir) || (!Directory.Exists(dir) && !File.Exists(dir))) continue;
            string canonical = PathSecurity.NormalizeCanonicalPath(dir);
            if (!string.IsNullOrEmpty(canonical)) canonicalDirs.Add(canonical);
        }

        // Overlapping roots (a cache dir listed inside another listed dir) would count
        // every nested file and folder twice. Keep only the outermost root of each pair.
        canonicalDirs = canonicalDirs
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(candidate => !canonicalDirs.Any(other =>
                !string.Equals(other, candidate, StringComparison.OrdinalIgnoreCase) &&
                PathSecurity.IsSubpathOfCanonical(candidate, other)))
            .ToList();

        foreach (var dir in canonicalDirs)
        {
            if (ct.IsCancellationRequested) break;

            int before = fileCount;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                NativeFileScanner.ScanDirectory(dir, file =>
                {
                    if (ct.IsCancellationRequested) return;

                    try
                    {
                        var analysis = FileSafetyEngine.Analyze(
                            filePath: file.FullPath,
                            fileName: file.FileName,
                            category: folder.Category,
                            sizeBytes: file.SizeBytes,
                            lastModified: file.LastWriteTimeUtc,
                            allowedRoot: dir,
                            apply24HourThreshold: applyShield,
                            allowedRoots: canonicalDirs,
                            knownAttributes: file.Attributes);

                        bool deletable = analysis.Tier is SafetyRiskTier.Safe or SafetyRiskTier.LowRisk ||
                                         (analysis.Tier == SafetyRiskTier.Unknown && !applyShield);

                        if (deletable)
                        {
                            totalBytes += file.SizeBytes;
                            fileCount++;
                            topCollector.TryAdd(file.FileName, file.FullPath, file.SizeBytes, file.LastWriteTimeUtc.ToLocalTime());
                        }
                        else if (analysis.Tier == SafetyRiskTier.ReviewRequired)
                        {
                            reviewBytes += file.SizeBytes;
                        }
                        else
                        {
                            // Protected tier, and Unknown-with-shield (planner maps it to SkipProtected)
                            protectedBytes += file.SizeBytes;
                        }
                    }
                    catch (Exception ex)
                    {
                        // A file we could not classify is NOT cleanable and must not vanish
                        // from the total: count it with the held-back bytes and say so in
                        // the log, otherwise "cleanable of total" understates the total.
                        protectedBytes += file.SizeBytes;
                        unreadableCount++;
                        System.Diagnostics.Trace.WriteLine($"[Deltempo] Suppressed exception: {ex.Message}");
                    }
                }, _ => folderCount++, ct, recurse: true);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"[Deltempo] Suppressed exception: {ex.Message}");
                logAction($"Warning: part of {categoryTitle} could not be scanned ({dir}): {ex.Message}", LogLevel.Warning);
            }

            // Diagnostic breadcrumb for the next "scan is slow" report: a category that
            // takes >250 ms on one of its directories now says which one and how long.
            sw.Stop();
            if (sw.Elapsed.TotalMilliseconds >= 250)
            {
                logAction($"[Scan timing] {categoryTitle} / {dir}: {sw.Elapsed.TotalMilliseconds:N0} ms, {fileCount - before:N0} files", LogLevel.Info);
            }
        }

        UiInvoke(() => folder.ResolvedDirectoryCount = canonicalDirs.Count);
        UiInvoke(() => folder.SizeBytes = totalBytes);
        UiInvoke(() => folder.FileCount = fileCount);
        UiInvoke(() => folder.FolderCount = folderCount);
        UiInvoke(() => folder.TopFiles = topCollector.ToDescendingList(15));
        UiInvoke(() => folder.ProtectedBytes = protectedBytes);
        UiInvoke(() => folder.ReviewRequiredBytes = reviewBytes);
        UiInvoke(() => { folder.HasError = false; folder.ErrorMessage = string.Empty; });
        UiInvoke(() => folder.StatusMessage = $"Ready: {TargetFolderInfo.FormatBytes(totalBytes)}");
        logAction($"Scanned {categoryTitle}: {TargetFolderInfo.FormatBytes(totalBytes)} cleanable of {TargetFolderInfo.FormatBytes(totalBytes + protectedBytes + reviewBytes)} ({fileCount:N0} files, {folderCount:N0} folders)", LogLevel.Info);
        if (unreadableCount > 0)
        {
            logAction($"Warning: {unreadableCount:N0} file(s) in {categoryTitle} could not be classified and are counted as held back, not cleanable.", LogLevel.Warning);
        }
    }

    public static bool TryQueryRecycleBinInfo(out long sizeBytes, out int fileCount)
    {
        sizeBytes = 0;
        fileCount = 0;
        try
        {
            var rbInfo = new SHQUERYRBINFO { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO)) };
            int hresult = SHQueryRecycleBin(null, ref rbInfo);
            if (hresult == 0)
            {
                sizeBytes = rbInfo.i64Size;
                fileCount = (int)rbInfo.i64NumItems;
                return true;
            }

            System.Diagnostics.Trace.WriteLine($"[Deltempo] QueryRecycleBinInfo failed: HRESULT 0x{hresult:X8}");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"[Deltempo] QueryRecycleBinInfo failed: {ex.Message}");
        }

        return false;
    }

    public static (long sizeBytes, int fileCount) QueryRecycleBinInfo()
    {
        TryQueryRecycleBinInfo(out long size, out int count);
        return (size, count);
    }

    private static void ScanRecycleBin(TargetFolderInfo folder, Action<string, LogLevel> logAction)
    {
        try
        {
            if (!TryQueryRecycleBinInfo(out long size, out int count))
            {
                UiInvoke(() => folder.StatusMessage = "Scan Error");
                UiInvoke(() => folder.HasError = true);
                UiInvoke(() => folder.ErrorMessage = "Could not query the Recycle Bin.");
                logAction("Error querying Recycle Bin: shell query failed.", LogLevel.Warning);
                return;
            }

            if (size > 0 || count > 0)
            {
                UiInvoke(() => folder.SizeBytes = size);
                UiInvoke(() => folder.FileCount = count);
                UiInvoke(() => folder.FolderCount = 0);
                UiInvoke(() => folder.ProtectedBytes = 0);
                UiInvoke(() => folder.ReviewRequiredBytes = 0);
                UiInvoke(() => { folder.HasError = false; folder.ErrorMessage = string.Empty; });
                UiInvoke(() => folder.StatusMessage = $"Ready: {TargetFolderInfo.FormatBytes(size)}");
                logAction($"Scanned Recycle Bin: {TargetFolderInfo.FormatBytes(size)} across {count:N0} items", LogLevel.Info);
            }
            else
            {
                UiInvoke(() => folder.StatusMessage = "Empty");
                UiInvoke(() => folder.SizeBytes = 0);
                UiInvoke(() => folder.FileCount = 0);
                UiInvoke(() => folder.FolderCount = 0);
                UiInvoke(() => folder.ProtectedBytes = 0);
                UiInvoke(() => folder.ReviewRequiredBytes = 0);
                UiInvoke(() => { folder.HasError = false; folder.ErrorMessage = string.Empty; });
            }
        }
        catch (Exception ex)
        {
            UiInvoke(() => folder.StatusMessage = "Scan Error");
            UiInvoke(() => folder.HasError = true);
            UiInvoke(() => folder.ErrorMessage = ex.Message);
            logAction($"Error querying Recycle Bin: {ex.Message}", LogLevel.Warning);
        }
    }

    private static void ScanRestorePoints(TargetFolderInfo folder, Action<string, LogLevel> logAction)
    {
        try
        {
            var (usedBytes, snapshotCount, ok, detail) = QueryShadowStorageInfoDetailed();
            if (!ok)
            {
                string message = string.IsNullOrWhiteSpace(detail)
                    ? "Could not query Volume Shadow Copy storage."
                    : $"Could not query Volume Shadow Copy storage: {detail}";
                UiInvoke(() => folder.StatusMessage = "Scan Error");
                UiInvoke(() => folder.HasError = true);
                UiInvoke(() => folder.ErrorMessage = message);
                logAction($"Error querying restore points: {message}", LogLevel.Warning);
                return;
            }

            UiInvoke(() => folder.SizeBytes = usedBytes);
            UiInvoke(() => folder.FileCount = snapshotCount);
            UiInvoke(() => folder.FolderCount = 0);
            UiInvoke(() => folder.ProtectedBytes = 0);
            UiInvoke(() => folder.ReviewRequiredBytes = 0);
            UiInvoke(() => { folder.HasError = false; folder.ErrorMessage = string.Empty; });
            if (usedBytes > 0)
            {
                UiInvoke(() => folder.StatusMessage = $"Ready: {TargetFolderInfo.FormatBytes(usedBytes)} ({snapshotCount} snapshots)");
                logAction($"Scanned System Restore Points: {TargetFolderInfo.FormatBytes(usedBytes)} across {snapshotCount} shadow copies", LogLevel.Info);
            }
            else
            {
                UiInvoke(() => folder.StatusMessage = "Clean / None Found");
                logAction("Scanned System Restore Points: No shadow copies found (0 bytes)", LogLevel.Info);
            }
        }
        catch (Exception ex)
        {
            UiInvoke(() => folder.StatusMessage = "Scan Error");
            UiInvoke(() => folder.HasError = true);
            UiInvoke(() => folder.ErrorMessage = ex.Message);
            logAction($"Error querying restore points: {ex.Message}", LogLevel.Warning);
        }
    }

    /// <summary>
    /// Advertises exactly what DISM reports as reclaimable, using the same analysis Disk
    /// Cleanup runs before it offers "Windows Update Cleanup". Nothing here deletes.
    /// </summary>
    private static async Task ScanWindowsUpdateCleanupAsync(
        TargetFolderInfo folder,
        Action<string, LogLevel> logAction,
        CancellationToken ct)
    {
        try
        {
            // DISM /AnalyzeComponentStore takes minutes (measured 165s of a
            // 165s full scan on the reference machine; every other category
            // finishes in about a second). The reclaimable figure only
            // changes when Windows servicing runs, so a measurement younger
            // than a week is reused and labeled with its date; the actual
            // cleanup always runs DISM live regardless.
            string cachePath = GetComponentStoreCachePath();
            ComponentStoreAnalysis? analysis = null;
            DateTime cacheMeasuredUtc = default;
            bool fromCache = ComponentStoreAnalysisOverride == null &&
                             TryLoadComponentStoreCache(cachePath, out analysis, out cacheMeasuredUtc);
            if (!fromCache)
            {
                analysis = ComponentStoreAnalysisOverride != null
                    ? await ComponentStoreAnalysisOverride(ct).ConfigureAwait(false)
                    : await DismComponentStoreAnalyzer.AnalyzeAsync(ct).ConfigureAwait(false);
                if (analysis is { HasData: true })
                {
                    SaveComponentStoreCache(cachePath, analysis);
                }
            }
            if (analysis == null || !analysis.HasData)
            {
                string detail = DismComponentStoreAnalyzer.LastAnalysisError;
                string message = string.IsNullOrWhiteSpace(detail)
                    ? "DISM component-store analysis returned no data."
                    : $"DISM component-store analysis returned no data: {detail}";
                UiInvoke(() =>
                {
                    folder.SizeBytes = 0;
                    folder.FileCount = 0;
                    folder.FolderCount = 0;
                    folder.ProtectedBytes = 0;
                    folder.ReviewRequiredBytes = 0;
                    folder.TopFiles = new List<JunkFileItem>();
                    folder.HasError = true;
                    folder.ErrorMessage = message;
                    folder.StatusMessage = "Analysis Unavailable";
                });
                logAction($"Windows Update Cleanup: {message}", LogLevel.Warning);
                return;
            }

            long reclaimable = Math.Max(0, analysis.EstimatedReclaimableBytes);
            int packages = Math.Max(0, analysis.ReclaimablePackageCount);

            UiInvoke(() =>
            {
                folder.SizeBytes = reclaimable;
                folder.FileCount = packages;
                folder.FolderCount = 0;
                folder.ProtectedBytes = 0;
                folder.ReviewRequiredBytes = 0;
                folder.HasError = false;
                folder.ErrorMessage = string.Empty;
                folder.TopFiles = new List<JunkFileItem>
                {
                    new()
                    {
                        FileName = "Superseded component-store payloads",
                        FilePath = "WinSxS — DISM /StartComponentCleanup /ResetBase",
                        SizeBytes = reclaimable,
                        LastModified = analysis.LastCleanupUtc?.ToLocalTime() ?? DateTime.Now
                    }
                };
                // DISM's reclaimable figure is an estimate (logical payload size;
                // superseded payloads are largely hardlinked to installed components,
                // so the actually-freeable bytes are usually far less). Label it as
                // estimated everywhere it is shown as a scan result.
                folder.StatusMessage = reclaimable > 0
                    ? $"Ready: {TargetFolderInfo.FormatBytes(reclaimable)} reclaimable (estimated, {packages} packages)" +
                      (fromCache ? $" (measured {cacheMeasuredUtc:yyyy-MM-dd})" : string.Empty)
                    : "Clean (no reclaimable update payloads)";
            });

            logAction(
                $"Windows Update Cleanup analysis: {TargetFolderInfo.FormatBytes(reclaimable)} reclaimable (estimated) across {packages} packages " +
                $"(store {TargetFolderInfo.FormatBytes(analysis.ActualSizeBytes)}, cleanup recommended: {analysis.CleanupRecommended})" +
                (fromCache ? $" (cached measurement from {cacheMeasuredUtc:yyyy-MM-dd})" : string.Empty) + ".",
                LogLevel.Info);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            UiInvoke(() => folder.StatusMessage = "Scan Error");
            UiInvoke(() => folder.HasError = true);
            UiInvoke(() => folder.ErrorMessage = ex.Message);
            logAction($"Error analysing the Windows component store: {ex.Message}", LogLevel.Warning);
        }
    }
}
