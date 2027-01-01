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
    /// <summary>
    /// Test seam for the component-store analyser. Production always uses DISM; tests
    /// substitute a deterministic implementation so a scan can be checked without
    /// touching the real servicing stack.
    /// </summary>
    internal static Func<CancellationToken, Task<ComponentStoreAnalysis?>>? ComponentStoreAnalysisOverride { get; set; }

    private static void UiInvoke(Action action)
    {
        try
        {
            if (System.Windows.Application.Current != null)
            {
                System.Windows.Application.Current.Dispatcher.Invoke(action);
                return;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Deltempo.Cleaner] UiInvoke dispatcher fallback: {ex.Message}");
        }

        // No WPF Application (headless CLI): ask the host how to reach its UI
        // thread instead of running the callback inline on a worker thread.
        UiDispatcher.Invoke(action);
    }




    public static async Task<List<TargetFolderInfo>> LoadOrphanedTargetsAsync(CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            try
            {
                return OrphanedAppService.ScanVerifiedOrphanedFolders(ct);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"[Deltempo] Suppressed exception: {ex.Message}");
                return new List<TargetFolderInfo>();
            }
        }, ct);
    }

    public static async Task<List<TargetFolderInfo>> LoadStoreOrphanTargetsAsync(CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            try
            {
                var targets = StoreAppOrphanResolver.Resolve(out var status);
                if (status == StoreAppOrphanDetectionStatus.EvidenceUnavailable)
                {
                    System.Diagnostics.Trace.WriteLine("[Deltempo] " + StoreAppOrphanResolver.EvidenceUnavailableMessage);
                }
                return targets;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"[Deltempo] Store orphan scan failed: {ex.Message}");
                return new List<TargetFolderInfo>();
            }
        }, ct);
    }

    /// <summary>
    /// Status of the last Store-app orphan scan. Shells should show this next to any
    /// "zero orphans" result so an unreadable repository is not mistaken for a clean machine.
    /// </summary>
    public static StoreAppOrphanDetectionStatus StoreOrphanDetectionStatus
        => StoreAppOrphanResolver.LastDetectionStatus;

    public static async Task<List<TargetFolderInfo>> LoadDynamicRulepackTargetsAsync(CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            try
            {
                var isAdmin = ElevationService.IsRunAsAdmin();
                var builtIn = RulepackEngine.GetBuiltInRulepacks();

                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string userRulesDir = Path.Combine(appData, "Deltempo", "rules");
                var userRules = RulepackEngine.LoadUserRulepacks(userRulesDir);

                var allRules = builtIn.Concat(userRules);
                var targets = RulepackEngine.BuildTargetFolderInfos(allRules, isAdmin);
                foreach (var t in targets)
                {
                    t.DiscoveryTag = "[Rulepack]";
                }
                return targets;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"[Deltempo] LoadDynamicRulepackTargetsAsync error: {ex.Message}");
                return new List<TargetFolderInfo>();
            }
        }, ct);
    }

    public async Task ScanFolderAsync(
        TargetFolderInfo folder,
        Action<string, LogLevel> logAction,
        CancellationToken ct,
        bool safeMode24Hours = false,
        bool forceSystemAnalysis = false)
    {
        ArgumentNullException.ThrowIfNull(folder);

        // A rescan must not inherit the previous scan's verdict: without this reset a
        // scope that failed once kept HasError/error text forever (even after a later
        // scan succeeded), and held-back bytes from an older shield setting survived
        // into a scan that found nothing to hold back.
        folder.HasError = false;
        folder.ErrorMessage = string.Empty;
        folder.ProtectedBytes = 0;
        folder.ReviewRequiredBytes = 0;
        folder.IsScanning = true;
        folder.StatusMessage = "Scanning...";
        long scanStart = Environment.TickCount64;
        LiveDiagnostics.Event("scan", "start", new
        {
            id = folder.Id,
            name = folder.Name,
            safeMode = safeMode24Hours,
            forceSystemAnalysis
        });

        try
        {
            if (folder.RequiresAdmin && !ElevationService.IsRunAsAdmin())
            {
                folder.SizeBytes = 0;
                folder.FileCount = 0;
                folder.FolderCount = 0;
                folder.TopFiles = new List<JunkFileItem>();
                folder.StatusMessage = "Requires Admin";
                folder.IsScanning = false;
                return;
            }

            await Task.Run(async () =>
            {
                EnableFileManagementPrivileges();

                if (folder.IsSpecialShellTarget && folder.Id == "RecycleBin")
                {
                    ScanRecycleBin(folder, logAction);
                    UiInvoke(() => folder.IsScanning = false);
                    return;
                }

                if (folder.Id == "SystemRestorePoints")
                {
                    ScanRestorePoints(folder, logAction);
                    UiInvoke(() => folder.IsScanning = false);
                    return;
                }

                if (folder.Id == "WinUpdateCleanup")
                {
                    // DISM /AnalyzeComponentStore can run for minutes. This scope is
                    // deliberately never pre-selected because cleaning it is irreversible,
                    // yet "Scan all" used to analyse it on every pass - leaving the progress
                    // bar parked at 26/27 while every other scope had already finished.
                    // Analyse it only when the user opted in (or a host asks explicitly).
                    if (!forceSystemAnalysis && !folder.IsSelected)
                    {
                        UiInvoke(() =>
                        {
                            folder.SizeBytes = 0;
                            folder.FileCount = 0;
                            folder.FolderCount = 0;
                            folder.TopFiles = new List<JunkFileItem>();
                            folder.ProtectedBytes = 0;
                            folder.ReviewRequiredBytes = 0;
                            folder.HasError = false;
                            folder.ErrorMessage = string.Empty;
                            folder.StatusMessage = "Select this category to analyze the component store";
                            folder.IsScanning = false;
                        });
                        return;
                    }

                    await ScanWindowsUpdateCleanupAsync(folder, logAction, ct).ConfigureAwait(false);
                    UiInvoke(() => folder.IsScanning = false);
                    return;
                }

                if (folder.Id == "DeviceDriverPackages")
                {
                    var targetDirs = ResolveDirectoriesForFolder(folder);
                    if (targetDirs.Count > 0)
                    {
                        ScanDirectoryList(folder, targetDirs, folder.Name, logAction, ct, safeMode24Hours);
                    }
                    else
                    {
                        UiInvoke(() => { folder.SizeBytes = 0; folder.FileCount = 0; folder.FolderCount = 0; });
                    }

                    try
                    {
                        var driverStoreResult = await WindowsDriverMaintenanceService.ScanSupersededDriverPackagesAsync(ct).ConfigureAwait(false);
                        if (driverStoreResult.TotalSupersededBytes > 0 || driverStoreResult.SupersededPackageCount > 0)
                        {
                            UiInvoke(() =>
                            {
                                folder.SizeBytes += driverStoreResult.TotalSupersededBytes;
                                folder.FileCount += driverStoreResult.SupersededPackageCount;

                                var currentTop = folder.TopFiles?.ToList() ?? new List<JunkFileItem>();
                                foreach (var pkg in driverStoreResult.SupersededPackages.OrderByDescending(p => p.EstimatedSizeBytes).Take(15))
                                {
                                    currentTop.Add(new JunkFileItem
                                    {
                                        FileName = $"{pkg.PublishedName} ({pkg.OriginalName})",
                                        FilePath = string.IsNullOrEmpty(pkg.FolderPath) ? $"DriverStore\\{pkg.PublishedName}" : pkg.FolderPath,
                                        SizeBytes = pkg.EstimatedSizeBytes,
                                        LastModified = pkg.DriverDate?.ToLocalTime() ?? DateTime.Now
                                    });
                                }
                                folder.TopFiles = currentTop.OrderByDescending(f => f.SizeBytes).Take(30).ToList();
                                folder.StatusMessage = driverStoreResult.SupersededPackages.Any(p => p.State == DriverPackageState.Staged)
                                    ? $"Ready: {TargetFolderInfo.FormatBytes(folder.SizeBytes)} ({driverStoreResult.SupersededPackageCount} obsolete/never-installed packages)"
                                    : $"Ready: {TargetFolderInfo.FormatBytes(folder.SizeBytes)} ({driverStoreResult.SupersededPackageCount} superseded packages)";
                            });

                            logAction(
                                $"DriverStore Analysis: {driverStoreResult.SupersededPackageCount:N0} reclaimable packages " +
                                $"({driverStoreResult.StagedPackageCount:N0} never installed, {TargetFolderInfo.FormatBytes(driverStoreResult.TotalSupersededBytes)}). " +
                                $"Retained {driverStoreResult.BoundPackageCount:N0} active and {driverStoreResult.InstalledPackageCount:N0} installed packages.",
                                LogLevel.Info);
                        }
                        else
                        {
                            UiInvoke(() => folder.StatusMessage =
                                $"Ready: {TargetFolderInfo.FormatBytes(folder.SizeBytes)} ({driverStoreResult.BoundPackageCount + driverStoreResult.InstalledPackageCount} drivers active)");
                        }
                    }
                    catch (Exception ex)
                    {
                        logAction($"Note during DriverStore inspection: {ex.Message}", LogLevel.Info);
                    }

                    UiInvoke(() => folder.IsScanning = false);
                    return;
                }

                try
                {
                    var targetDirs = ResolveDirectoriesForFolder(folder);
                    if (targetDirs.Count > 0)
                    {
                        ScanDirectoryList(folder, targetDirs, folder.Name, logAction, ct, safeMode24Hours);
                        UiInvoke(() => folder.IsScanning = false);
                        return;
                    }

                    UiInvoke(() => folder.SizeBytes = 0);
                    UiInvoke(() => folder.FileCount = 0);
                    UiInvoke(() => folder.FolderCount = 0);
                    UiInvoke(() => folder.ProtectedBytes = 0);
                    UiInvoke(() => folder.ReviewRequiredBytes = 0);
                    UiInvoke(() => { folder.HasError = false; folder.ErrorMessage = string.Empty; });
                    UiInvoke(() => folder.TopFiles = new List<JunkFileItem>());
                    UiInvoke(() => folder.StatusMessage = "Empty or Not Found");
                    UiInvoke(() => folder.IsScanning = false);
                    return;
                }
                catch (UnauthorizedAccessException ex)
                {
                    UiInvoke(() => folder.StatusMessage = "Access Denied (Admin Required)");
                    UiInvoke(() => folder.HasError = true);
                    UiInvoke(() => folder.ErrorMessage = ex.Message);
                    logAction($"Admin privileges required to scan {folder.Name}: {ex.Message}", LogLevel.Warning);
                }
                catch (Exception ex)
                {
                    UiInvoke(() => folder.StatusMessage = "Scan Error");
                    UiInvoke(() => folder.HasError = true);
                    UiInvoke(() => folder.ErrorMessage = ex.Message);
                    logAction($"Error scanning {folder.Name}: {ex.Message}", LogLevel.Error);
                }
                finally
                {
                    UiInvoke(() => folder.IsScanning = false);
                }
            }, ct);
        }
        catch (OperationCanceledException)
        {
            UiInvoke(() =>
            {
                folder.IsScanning = false;
                folder.StatusMessage = "Scan Cancelled";
            });
            throw;
        }
        finally
        {
            // Task.Run(ct) can skip its delegate entirely when the token is already
            // cancelled; reset the UI flag on every exit path.
            UiInvoke(() => folder.IsScanning = false);
            LiveDiagnostics.Event("scan", "end", new
            {
                id = folder.Id,
                name = folder.Name,
                sizeBytes = folder.SizeBytes,
                fileCount = folder.FileCount,
                status = folder.StatusMessage,
                error = folder.ErrorMessage,
                ms = Environment.TickCount64 - scanStart
            });
        }
    }

    #region Directory Resolvers (Single Source of Truth for Scan & Clean)

    public static List<string> GetUpgradeLeftoverDirectories() => SystemCacheResolver.ResolveUpgradeLeftovers();

    public static List<string> GetComponentCacheDirectories() => SystemCacheResolver.ResolveComponentCaches();

    public static List<string> GetStoreAppCacheDirectories() => StoreAppCacheResolver.Resolve();

    private static void AddEbWebViewSafeCaches(string ebRoot, List<string> dirs) => StoreAppCacheResolver.AddEbWebViewSafeCaches(ebRoot, dirs);

    public static List<string> GetDeviceDriverDirectories() => SystemCacheResolver.ResolveDeviceDriverDirectories();

    public static List<string> GetDefenderDirectories() => SystemCacheResolver.ResolveDefenderDirectories();

    public static List<string> GetWinSystemLogDirectories() => SystemCacheResolver.ResolveWinSystemLogDirectories();

    public static List<string> GetSystemDumpDirectories() => SystemCacheResolver.ResolveSystemDumpDirectories();

    public static List<string> GetTemporaryInternetDirectories() => SystemCacheResolver.ResolveTemporaryInternetDirectories();

    public static List<string> GetRemoteDesktopCacheDirectories() => SystemCacheResolver.ResolveRemoteDesktopCacheDirectories();

    public static List<string> GetDeliveryOptimizationDirectories() => SystemCacheResolver.ResolveDeliveryOptimizationDirectories();

    public static List<string> GetGpuShaderDirectories() => SystemCacheResolver.ResolveGpuShaderDirectories();

    public static List<string> GetGamingLauncherDirectories() => SystemCacheResolver.ResolveGamingLauncherDirectories();

    public static List<string> GetMediaCreatorDirectories() => SystemCacheResolver.ResolveMediaCreatorDirectories();

    public static List<string> GetMobileDevDirectories() => SystemCacheResolver.ResolveMobileDevDirectories();

    public static List<string> GetAppCacheDirectories() => SystemCacheResolver.ResolveAppCacheDirectories();

    public static List<string> GetMessagingAppCacheDirectories() => MessagingAppCacheResolver.Resolve();

    public static List<string> GetBrowserCacheDirectories() => BrowserCacheResolver.Resolve();

    public static List<string> GetDevPackageDirectories() => DevPackageCacheResolver.Resolve();

    #endregion





    public Task<(long freedBytes, int filesDeleted, int foldersDeleted, int filesSkipped, int filesFailed)> CleanFolderAsync(
        TargetFolderInfo folder,
        bool safeMode24Hours,
        Action<string, LogLevel> logAction,
        Action<double> progressReport,
        CancellationToken ct)
    {
        return CleanFolderAsync(folder, safeMode24Hours, logAction, progressReport, ct, volumeRoot: null);
    }

    /// <summary>
    /// Volume-scoped overload. When <paramref name="volumeRoot"/> is
    /// non-null every resolved directory and every planned path must stay on that drive,
    /// and non-folder/service scopes (Recycle Bin, restore points, DISM component store,
    /// driver packages, orphaned app folders, non-shield scopes) are refused outright.
    /// Existing callers keep the unscoped overload above unchanged.
    /// </summary>
    public async Task<(long freedBytes, int filesDeleted, int foldersDeleted, int filesSkipped, int filesFailed)> CleanFolderAsync(
        TargetFolderInfo folder,
        bool safeMode24Hours,
        Action<string, LogLevel> logAction,
        Action<double> progressReport,
        CancellationToken ct,
        string? volumeRoot,
        IReadOnlySet<string>? confirmedFilePaths = null,
        bool? sendToRecycleBinOverride = null,
        IReadOnlyDictionary<string, PlannedFileAction>? confirmedActions = null)
    {
        ArgumentNullException.ThrowIfNull(folder);

        string? scopedVolumeRoot = null;
        if (volumeRoot is not null)
        {
            if (!VolumeScopePolicy.TryNormalizeVolumeRoot(volumeRoot, out scopedVolumeRoot) ||
                CleaningScopePolicy.IsNonVolumeFolderScope(folder) ||
                !folder.IsSafeModeEligible)
            {
                logAction?.Invoke($"Volume-scoped cleanup refused for '{folder.Id}': scope is not eligible for a single-volume run.", LogLevel.Warning);
                folder.StatusMessage = "Not eligible for volume-scoped cleanup";
                return (0, 0, 0, 0, 0);
            }
        }

        // Special scopes (Recycle Bin, restore points, DISM, orphan residuals) never set
        // LastTransactionResult, so without this reset a previous normal-scope run's
        // counters leak into this run's GUI summary.
        folder.LastTransactionResult = null;
        folder.IsCleaning = true;
        folder.StatusMessage = "Cleaning...";

        long freedBytes = 0;
        int filesDeleted = 0;
        int foldersDeleted = 0;
        int filesSkipped = 0;
        // Counted SEPARATELY from filesSkipped. A caller that cannot tell "the policy kept
        // this file" from "we tried and failed" is forced to report a run where every
        // deletion errored as a success with zero bytes reclaimed.
        int filesFailed = 0;
        long cleanStart = Environment.TickCount64;
        LiveDiagnostics.Event("clean", "start", new
        {
            id = folder.Id,
            name = folder.Name,
            safeMode = safeMode24Hours
        });

        try
        {
            await Task.Run(async () =>
            {
                EnableFileManagementPrivileges();

                if (folder.IsSpecialShellTarget && folder.Id == "RecycleBin")
                {
                    try
                    {
                        if (folder.SizeBytes == 0 && folder.FileCount == 0)
                        {
                            ScanRecycleBin(folder, (m, l) => { });
                        }
                        long initialSize = folder.SizeBytes;
                        int initialCount = folder.FileCount;
                        uint flags = SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND;
                        int hresult = SHEmptyRecycleBin(IntPtr.Zero, null, flags);
                        if (hresult == 0)
                        {
                            // Measure what actually left: files still held open by a
                            // running app survive an "empty" and keep their blocks, so
                            // the pre-clean size is a claim, not a result. A failed
                            // verification must never be reported as the full initial size.
                            if (TryQueryRecycleBinInfo(out long remainingSize, out int remainingCount))
                            {
                                freedBytes = Math.Max(0, initialSize - remainingSize);
                                filesDeleted = Math.Max(0, initialCount - remainingCount);
                                UiInvoke(() =>
                                {
                                    folder.SizeBytes = remainingSize;
                                    folder.FileCount = remainingCount;
                                    folder.FolderCount = 0;
                                    folder.HasError = false;
                                    folder.ErrorMessage = string.Empty;
                                    folder.StatusMessage = freedBytes > 0 ? "Emptied successfully" : "Empty";
                                });
                                logAction($"Emptied Recycle Bin: {TargetFolderInfo.FormatBytes(freedBytes)} reclaimed", LogLevel.Success);
                            }
                            else
                            {
                                UiInvoke(() =>
                                {
                                    folder.StatusMessage = "Emptied (could not verify)";
                                    folder.HasError = true;
                                    folder.ErrorMessage = "Recycle Bin emptied but its size could not be verified.";
                                });
                                logAction("Emptied Recycle Bin but could not verify the result.", LogLevel.Warning);
                            }
                        }
                        else
                        {
                            filesFailed++;
                            UiInvoke(() =>
                            {
                                folder.StatusMessage = "Error emptying";
                                folder.HasError = true;
                                folder.ErrorMessage = $"SHEmptyRecycleBin failed (0x{hresult:X8}).";
                            });
                            logAction($"Error emptying Recycle Bin: SHEmptyRecycleBin returned 0x{hresult:X8}", LogLevel.Error);
                        }
                    }
                    catch (Exception ex)
                    {
                        filesFailed++;
                        UiInvoke(() =>
                        {
                            folder.StatusMessage = "Error emptying";
                            folder.HasError = true;
                            folder.ErrorMessage = ex.Message;
                        });
                        logAction($"Error emptying Recycle Bin: {ex.Message}", LogLevel.Error);
                    }
                    finally
                    {
                        UiInvoke(() => folder.IsCleaning = false);
                    }
                    return;
                }

                if (folder.Id == "SystemRestorePoints")
                {
                    try
                    {
                        var (ok, reclaimed, msg) = CleanRestorePointsAsync(false, logAction, ct).GetAwaiter().GetResult();
                        if (ok && reclaimed > 0)
                        {
                            freedBytes = reclaimed;
                            filesDeleted = 1;
                            // The preserved latest snapshot still occupies space, so the
                            // card must be re-measured, not zeroed: zeroing claimed the
                            // whole shadow store was gone when it was not.
                            ScanRestorePoints(folder, logAction);
                            UiInvoke(() => { folder.HasError = false; folder.ErrorMessage = string.Empty; });
                            UiInvoke(() => folder.StatusMessage = $"Reclaimed: {TargetFolderInfo.FormatBytes(reclaimed)}");
                        }
                        else if (ok)
                        {
                            // Nothing reclaimed (only the preserved latest remains):
                            // re-measure so the card shows the retained size, not the
                            // stale pre-clean total.
                            ScanRestorePoints(folder, logAction);
                            UiInvoke(() => { folder.HasError = false; folder.ErrorMessage = string.Empty; });
                            UiInvoke(() => folder.StatusMessage = folder.SizeBytes > 0
                                ? $"Preserved Latest / Clean ({TargetFolderInfo.FormatBytes(folder.SizeBytes)} retained)"
                                : "Preserved Latest / Clean");
                        }
                        else
                        {
                            filesFailed++;
                            UiInvoke(() =>
                            {
                                folder.StatusMessage = "Error";
                                folder.HasError = true;
                                folder.ErrorMessage = msg;
                            });
                            logAction($"Error cleaning restore points: {msg}", LogLevel.Warning);
                        }
                    }
                    catch (Exception ex)
                    {
                        filesFailed++;
                        UiInvoke(() => folder.StatusMessage = "Error");
                        UiInvoke(() => folder.HasError = true);
                        UiInvoke(() => folder.ErrorMessage = ex.Message);
                        logAction($"Error cleaning restore points: {ex.Message}", LogLevel.Warning);
                    }
                    finally
                    {
                        UiInvoke(() => folder.IsCleaning = false);
                    }
                    return;
                }

                if (folder.Id == "WinUpdateCleanup")
                {
                    try
                    {
                        var (ok, reclaimed, message) = await RunDismComponentCleanupAsync(logAction, ct, resetBase: true).ConfigureAwait(false);
                        if (ok)
                        {
                            freedBytes = reclaimed;
                            filesDeleted = 1;
                            UiInvoke(() =>
                            {
                                folder.SizeBytes = 0;
                                folder.FileCount = 0;
                                folder.FolderCount = 0;
                                folder.HasError = false;
                                folder.ErrorMessage = string.Empty;
                                folder.StatusMessage = reclaimed > 0
                                    ? $"Reclaimed: {TargetFolderInfo.FormatBytes(reclaimed)}"
                                    : "Cleaned (0 B reclaimed)";
                            });
                            logAction(message, LogLevel.Success);
                        }
                        else
                        {
                            UiInvoke(() =>
                            {
                                folder.StatusMessage = "Cleanup Failed";
                                folder.HasError = true;
                                folder.ErrorMessage = message;
                            });
                            filesFailed++;
                            logAction(message, LogLevel.Warning);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        UiInvoke(() => folder.StatusMessage = "Cleanup Failed");
                        UiInvoke(() => folder.HasError = true);
                        UiInvoke(() => folder.ErrorMessage = ex.Message);
                        filesFailed++;
                        logAction($"Error cleaning the Windows component store: {ex.Message}", LogLevel.Warning);
                    }
                    finally
                    {
                        UiInvoke(() => folder.IsCleaning = false);
                    }
                    return;
                }

                if (folder.IsOrphanedAppFolder)
                {
                    try
                    {
                        if (Directory.Exists(folder.FolderPath))
                        {
                            // Enumerate without descending into reparse points. Two reasons, both
                            // real on a developer profile: a junction to a shared store (installed
                            // skills, plugins) is counted once per link, inflating the reported
                            // reclaimable size by the same amount repeatedly; and traversal would
                            // enter linked trees that this folder does not actually own.
                            var residualEnum = new EnumerationOptions
                            {
                                IgnoreInaccessible = true,
                                RecurseSubdirectories = true,
                                AttributesToSkip = FileAttributes.ReparsePoint
                            };

                            if (folder.SizeBytes == 0)
                            {
                                try
                                {
                                    var di = new DirectoryInfo(folder.FolderPath);
                                    var files = di.EnumerateFiles("*", residualEnum).ToList();
                                    folder.SizeBytes = files.Sum(f => f.Length);
                                    folder.FileCount = files.Count;
                                }
                                catch (Exception ex)
                                {
                                    System.Diagnostics.Trace.WriteLine($"[Deltempo] Residual size probe failed for '{folder.FolderPath}': {ex.Message}");
                                }
                            }
                            long initialSize = folder.SizeBytes;
                            int initialFiles = folder.FileCount;

                            // Respect the user's Send-to-Recycle-Bin choice. This path previously
                            // called LargeFileHunterService.MoveToRecycleBin UNCONDITIONALLY, so
                            // orphaned-app residuals landed in the Recycle Bin even with the
                            // toggle off - the exact "I disabled it but files still go to the
                            // bin" report. Recycle only when the setting says so.
                            bool recycleResidual = SettingsService.Current.SendToRecycleBin;

                            bool TryRemoveResidual() => recycleResidual
                                ? LargeFileHunterService.MoveToRecycleBin(folder.FolderPath)
                                : DeleteOrphanResidualPermanently(folder.FolderPath, logAction);

                            bool ok = TryRemoveResidual();
                            if (!ok)
                            {
                                // Proactively inspect file lockers and terminate non-system helper processes
                                try
                                {
                                    var di = new DirectoryInfo(folder.FolderPath);
                                    var allLockers = new List<WinTempCleaner.Core.Safety.LockingProcessInfo>();
                                    foreach (var file in di.EnumerateFiles("*", residualEnum))
                                    {
                                        allLockers.AddRange(WinTempCleaner.Core.Safety.RestartManagerService.GetLockingProcesses(file.FullName));
                                    }

                                    // Pinned termination: names are re-verified at
                                    // kill time so a recycled PID is never tree-killed.
                                    RootLeftoverPurgeService.TerminateLockersPinned(allLockers);
                                    ok = TryRemoveResidual();
                                }
                                catch (Exception ex)
                                {
                                    // Non-fatal: the failure is reported by the normal "not deleted" path below,
                                    // but the reason must not vanish from diagnostics.
                                    System.Diagnostics.Trace.WriteLine(
                                        $"[Deltempo] Residual locker sweep failed for '{folder.FolderPath}': {ex.Message}");
                                }
                            }

                            if (ok)
                            {
                                // Recycled bytes are not freed bytes: they stay on the volume
                                // until the user empties the Recycle Bin. Only the permanent
                                // branch may report them as reclaimed.
                                freedBytes = recycleResidual ? 0 : initialSize;
                                filesDeleted = initialFiles;
                                foldersDeleted = 1;
                                // Record the recycled/deleted split as a transaction result
                                // so GUI/CLI/DeepClean summaries can report recycled bytes
                                // for this scope too (it has no planner/executor pass).
                                folder.LastTransactionResult = new CleanupTransactionResult
                                {
                                    ScopeId = folder.Id,
                                    ScopeName = folder.Name,
                                    DeletedBytes = recycleResidual ? 0 : initialSize,
                                    DeletedCount = recycleResidual ? 0 : initialFiles,
                                    RecycledBytes = recycleResidual ? initialSize : 0,
                                    RecycledCount = recycleResidual ? initialFiles : 0
                                };
                                UiInvoke(() => folder.SizeBytes = 0);
                                UiInvoke(() => folder.FileCount = 0);
                                UiInvoke(() => folder.FolderCount = 0);
                                UiInvoke(() => folder.ProtectedBytes = 0);
                                UiInvoke(() => folder.ReviewRequiredBytes = 0);
                                UiInvoke(() => { folder.HasError = false; folder.ErrorMessage = string.Empty; });
                                UiInvoke(() => folder.StatusMessage = recycleResidual ? "Moved to Recycle Bin (Undoable)" : "Deleted");
                                logAction(recycleResidual
                                    ? $"Safely recycled residual folder '{folder.FolderPath}' to Windows Recycle Bin ({TargetFolderInfo.FormatBytes(initialSize)})"
                                    : $"Permanently deleted residual folder '{folder.FolderPath}' ({TargetFolderInfo.FormatBytes(initialSize)})",
                                    LogLevel.Success);
                            }
                            else
                            {
                                UiInvoke(() => folder.StatusMessage = "In Use or Locked");
                                logAction($"Could not {(recycleResidual ? "recycle" : "delete")} '{folder.FolderPath}'. File may be in use or require admin rights.", LogLevel.Warning);
                                filesFailed++;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        UiInvoke(() => folder.StatusMessage = "Error");
                        UiInvoke(() => folder.HasError = true);
                        UiInvoke(() => folder.ErrorMessage = ex.Message);
                        logAction($"Error cleaning residual folder '{folder.FolderPath}': {ex.Message}", LogLevel.Error);
                        filesFailed++;
                    }
                    finally
                    {
                        UiInvoke(() => folder.IsCleaning = false);
                    }
                    return;
                }

                var directoriesToClean = ResolveDirectoriesForFolder(folder);
                if (scopedVolumeRoot is not null)
                {
                    directoriesToClean = VolumeScopePolicy
                        .FilterDirectoriesForVolume(directoriesToClean, scopedVolumeRoot);
                }

                // Use the authoritative CleanupPlanner → CleanupExecutor path
                bool applyShield = safeMode24Hours && folder.IsSafeModeEligible;
                bool sendToRecycle = sendToRecycleBinOverride ?? SettingsService.Current.SendToRecycleBin;

                // Phase timing. A cleanup that takes minutes must be able to say WHERE the
                // minutes went - without this, a slow run is indistinguishable from a
                // slow disk. One line per scope, in the app's own log, so the next slow
                // run names its own culprit instead of guessing.
                var phaseWatch = System.Diagnostics.Stopwatch.StartNew();
                double planMs = 0;
                double executeMs = 0;
                double purgeMs = 0;

                var plan = CleanupPlanner.CreatePlan(
                    scopeId: folder.Id,
                    scopeName: folder.Name,
                    directories: directoriesToClean,
                    category: folder.Category,
                    apply24HourShield: applyShield,
                    sendToRecycleBin: sendToRecycle,
                    ct: ct,
                    volumeRoot: scopedVolumeRoot,
                    allowedFilePaths: confirmedFilePaths,
                    confirmedActions: confirmedActions);
                planMs = phaseWatch.Elapsed.TotalMilliseconds;

                // Explain a zero-byte result instead of leaving it as a silent dead end.
                // The scan total includes every file, but the safety engine withholds
                // Protected and ReviewRequired bytes from deletion; publish that split
                // so the card can explain itself.
                var protectedBytes = plan.Actions
                    .Where(a => a.Action == IntendedCleanupAction.SkipProtected)
                    .Sum(a => a.SizeBytes);
                var reviewRequiredBytes = plan.Actions
                    .Where(a => a.Action == IntendedCleanupAction.SkipReviewRequired)
                    .Sum(a => a.SizeBytes);
                UiInvoke(() => folder.ProtectedBytes = protectedBytes);
                UiInvoke(() => folder.ReviewRequiredBytes = reviewRequiredBytes);

                var txResult = await CleanupExecutor.ExecutePlanAsync(
                    plan,
                    directoriesToClean,
                    logAction,
                    progressReport,
                    ct).ConfigureAwait(false);
                executeMs = phaseWatch.Elapsed.TotalMilliseconds - planMs;

                freedBytes = txResult.TotalFreedBytes;
                filesDeleted = txResult.TotalItemsFreed;
                // FailedCount is a real failure signal, not a skip. Counting it inside
                // filesSkipped (as this line previously did) is what let a run where every
                // deletion errored still report "files protected: N" and exit successfully.
                filesFailed = txResult.FailedCount;
                // SkippedCount already includes SkipProtected/SkipRecent/SkipError plus
                // revalidation skips; ReviewRequiredCount is the one skip class the
                // executor keeps in its own counter. UnknownCount is a tier tally of
                // (mostly) those same already-counted actions - adding it double-counted.
                filesSkipped = txResult.SkippedCount + txResult.ReviewRequiredCount;

                // Clean empty subdirectories safely (Targeted bottom-up pruning from affected directories)
                double purgeStart = phaseWatch.Elapsed.TotalMilliseconds;
                var candidateDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool aggressivePrune = SettingsService.Current.AggressiveEmptyFolderPrune;
                var canonicalTargetRoots = directoriesToClean
                    .Select(PathSecurity.NormalizeCanonicalPath)
                    .Where(p => !string.IsNullOrEmpty(p))
                    .ToList();

                if (txResult.AffectedParentDirectories.Count > 0 && !aggressivePrune)
                {
                    foreach (var parentDir in txResult.AffectedParentDirectories)
                    {
                        var current = parentDir;
                        while (!string.IsNullOrEmpty(current))
                        {
                            string canonicalCurrent = PathSecurity.NormalizeCanonicalPath(current);
                            if (string.IsNullOrEmpty(canonicalCurrent)) break;

                            bool isInsideTarget = canonicalTargetRoots.Any(root =>
                                PathSecurity.IsSubpathOfCanonical(canonicalCurrent, root) &&
                                !string.Equals(canonicalCurrent, root, StringComparison.OrdinalIgnoreCase));

                            if (!isInsideTarget) break;

                            candidateDirs.Add(canonicalCurrent);

                            try
                            {
                                var parent = Directory.GetParent(current);
                                current = parent?.FullName;
                            }
                            catch
                            {
                                break;
                            }
                        }
                    }
                }
                else
                {
                    // Aggressive mode or fallback: inspect entire target directory trees for empty folders
                    foreach (var targetPath in directoriesToClean)
                    {
                        if (ct.IsCancellationRequested) break;
                        if (!Directory.Exists(targetPath)) continue;

                        try
                        {
                            var dirInfo = new DirectoryInfo(targetPath);
                            var enumOptions = new EnumerationOptions
                            {
                                IgnoreInaccessible = true,
                                RecurseSubdirectories = true,
                                AttributesToSkip = FileAttributes.ReparsePoint
                            };
                            foreach (var subDir in dirInfo.EnumerateDirectories("*", enumOptions))
                            {
                                candidateDirs.Add(subDir.FullName);
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Trace.WriteLine($"[Deltempo] Suppressed directory enumeration: {ex.Message}");
                        }
                    }
                }

                var subCheckOptions = new EnumerationOptions { IgnoreInaccessible = true };

                // Empty-folder purge. This spent FOUR filesystem round-trips per candidate
                // folder: Directory.Exists, then ProtectionPolicy.IsProtected (which stats
                // the path again to rule out a reparse point), then
                // PathSecurity.IsReparsePointOrLink (a third stat), then a fresh
                // DirectoryInfo for its Attributes (a fourth). On a machine where one
                // attribute read costs ~50us - which is what Defender's on-access filter
                // does to a real system volume - 3,123 folders meant 3,123 x 4 stats, all
                // of them serial, before a single RemoveDirectoryW.
                //
                // Now ONE DirectoryInfo per folder: its attributes answer the existence
                // question AND the reparse question, and the policy is handed those
                // attributes instead of re-reading them.
                //
                // The loop stays SEQUENTIAL and deepest-first (longer path first, so a
                // child is removed before its parent is tried). Running it in parallel
                // would break that order: a parent tried before its child still exists is
                // not empty, so it would be skipped and never revisited - and the folder
                // count the user sees would silently drop.
                foreach (var rawDirPath in candidateDirs.OrderByDescending(p => p.Length))
                {
                    if (ct.IsCancellationRequested) break;
                    try
                    {
                        string dirPath = PathSecurity.NormalizeCanonicalPath(rawDirPath);
                        if (string.IsNullOrEmpty(dirPath)) continue;

                        // Never trust the lexical candidate: it must still be contained
                        // under an approved target root and have no junction/symlink on
                        // any component right before the unlink.
                        if (!canonicalTargetRoots.Any(root =>
                                PathSecurity.IsSubpathOfCanonical(dirPath, root) &&
                                !string.Equals(dirPath, root, StringComparison.OrdinalIgnoreCase)))
                        {
                            continue;
                        }

                        if (PathSecurity.HasReparsePointComponent(dirPath)) continue;

                        var dirInfo = new DirectoryInfo(dirPath);
                        if (!dirInfo.Exists) continue;

                        FileAttributes attributes = dirInfo.Attributes;
                        if ((attributes & FileAttributes.ReparsePoint) != 0) continue;

                        // The policy can be told the attributes we already read instead of
                        // stat-ing the path a second time to rule out a link.
                        if (ProtectionPolicy.IsProtected(dirPath, out _, attributes)) continue;

                        if (dirInfo.EnumerateFileSystemInfos("*", subCheckOptions).Any())
                        {
                            continue;
                        }

                        if ((attributes & FileAttributes.ReadOnly) != 0)
                        {
                            try { dirInfo.Attributes = FileAttributes.Normal; }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"[Deltempo.Cleaner] Normalizing attributes failed: {ex.Message}");
                            }
                        }

                        if (RemoveDirectoryW(dirInfo.FullName) || !dirInfo.Exists)
                        {
                            foldersDeleted++;
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Trace.WriteLine($"[Deltempo] Suppressed exception: {ex.Message}");
                    }
                }

                purgeMs = phaseWatch.Elapsed.TotalMilliseconds - purgeStart - executeMs;

                // One line per scope saying where the time went. A cleanup that takes
                // minutes must be able to name its own slow phase - plan, delete or
                // folder purge - instead of leaving the user with a total and a guess.
                System.Diagnostics.Trace.WriteLine(
                    $"[Deltempo] Clean phase timing for '{folder.Id}': " +
                    $"plan {planMs:N0}ms, delete {executeMs:N0}ms, folder purge {purgeMs:N0}ms, " +
                    $"{plan.Actions.Count:N0} planned, {foldersDeleted:N0} folders purged.");

                // Flush Explorer thumbnail databases if cleaned
                if (folder.Id == "Thumbnails")
                {
                    try
                    {
                        SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0x0000 /* SHCNF_IDLIST */, IntPtr.Zero, IntPtr.Zero);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[Deltempo.Cleaner] SHChangeNotify failed: {ex.Message}");
                    }
                }

                // Execute Windows Plug-and-Play Driver Maintenance if Device Driver Packages is cleaned
                if (folder.Id == "DeviceDriverPackages" && ElevationService.IsRunAsAdmin())
                {
                    try
                    {
                        var driverResult = await WindowsDriverMaintenanceService.RunPnpDriverCleanAsync(logAction, ct).ConfigureAwait(false);
                        if (driverResult.BytesFreed > 0)
                        {
                            freedBytes += driverResult.BytesFreed;
                        }
                        if (driverResult.PackagesPurged > 0)
                        {
                            filesDeleted += driverResult.PackagesPurged;
                        }
                    }
                    catch (Exception ex)
                    {
                        logAction?.Invoke($"Note during PnP driver maintenance: {ex.Message}", LogLevel.Warning);
                    }
                }


                folder.LastTransactionResult = txResult;

                // Recycled items left the scope but not the disk: they reduce the
                // scope's size without counting as reclaimed space.
                UiInvoke(() => folder.SizeBytes = Math.Max(0, folder.SizeBytes - freedBytes - txResult.RecycledBytes));
                UiInvoke(() => folder.FileCount = Math.Max(0, folder.FileCount - filesDeleted));
                UiInvoke(() => folder.FolderCount = Math.Max(0, folder.FolderCount - foldersDeleted));

                if (freedBytes > 0)
                {
                    UiInvoke(() => { folder.HasError = false; folder.ErrorMessage = string.Empty; });
                    string recycledNote = txResult.RecycledBytes > 0
                        ? $", plus {TargetFolderInfo.FormatBytes(txResult.RecycledBytes)} moved to Recycle Bin ({txResult.RecycledCount:N0} recycled, undoable)"
                        : string.Empty;
                    UiInvoke(() => folder.StatusMessage = $"Reclaimed: {TargetFolderInfo.FormatBytes(freedBytes)}" + (txResult.RecycledBytes > 0 ? $" (+{TargetFolderInfo.FormatBytes(txResult.RecycledBytes)} recycled)" : string.Empty));
                    logAction?.Invoke($"Cleaned {folder.Name}: {TargetFolderInfo.FormatBytes(freedBytes)} reclaimed ({txResult.DeletedCount:N0} deleted{recycledNote}, {filesFailed:N0} failed, {txResult.InUseLockedCount:N0} in use, {txResult.RecentShieldedCount:N0} shielded <24h, {txResult.PolicyProtectedCount:N0} protected)", filesFailed > 0 ? LogLevel.Warning : LogLevel.Success);
                }
                else if (txResult.RecycledBytes > 0)
                {
                    UiInvoke(() => { folder.HasError = filesFailed > 0; if (filesFailed > 0) folder.ErrorMessage = $"{filesFailed:N0} file(s) could not be removed."; else folder.ErrorMessage = string.Empty; });
                    UiInvoke(() => folder.StatusMessage = $"Moved to Recycle Bin: {TargetFolderInfo.FormatBytes(txResult.RecycledBytes)} (Undoable)");
                    logAction?.Invoke($"Recycled {folder.Name}: {TargetFolderInfo.FormatBytes(txResult.RecycledBytes)} moved to Recycle Bin ({txResult.RecycledCount:N0} files, undoable; drive space frees when the bin is emptied)", LogLevel.Success);
                }
                else if (filesFailed > 0)
                {
                    // Every deletion failed (locked/denied): this must read as a failure,
                    // not as "Already Clean (0 B)".
                    UiInvoke(() => folder.StatusMessage = $"Failed ({filesFailed:N0} files could not be removed)");
                    UiInvoke(() => { folder.HasError = true; folder.ErrorMessage = $"{filesFailed:N0} file(s) could not be removed."; });
                    logAction?.Invoke($"Failed {folder.Name}: {filesFailed:N0} file(s) could not be removed ({txResult.InUseLockedCount:N0} in use, {txResult.RecentShieldedCount:N0} shielded <24h, {txResult.PolicyProtectedCount:N0} protected)", LogLevel.Error);
                }
                else if (filesSkipped > 0)
                {
                    UiInvoke(() => { folder.HasError = false; folder.ErrorMessage = string.Empty; });
                    if (txResult.InUseLockedCount > 0 && txResult.RecentShieldedCount == 0 && txResult.PolicyProtectedCount == 0 && txResult.ReviewRequiredCount == 0)
                    {
                        UiInvoke(() => folder.StatusMessage = $"In Use ({txResult.InUseLockedCount:N0} locked)");
                        logAction?.Invoke($"Notice {folder.Name}: {txResult.InUseLockedCount:N0} files currently held open by active running applications", LogLevel.Info);
                    }
                    else if (txResult.RecentShieldedCount > 0)
                    {
                        UiInvoke(() => folder.StatusMessage = $"Shielded ({txResult.RecentShieldedCount:N0} <24h)");
                        logAction?.Invoke($"Protected {folder.Name}: {txResult.RecentShieldedCount:N0} files preserved by 24h safety shield", LogLevel.Info);
                    }
                    else
                    {
                        UiInvoke(() => folder.StatusMessage = $"Protected ({filesSkipped:N0} items)");
                        logAction?.Invoke($"Protected {folder.Name}: {filesSkipped:N0} files preserved by safety policy or verification", LogLevel.Info);
                    }
                }
                else
                {
                    UiInvoke(() => { folder.HasError = false; folder.ErrorMessage = string.Empty; });
                    UiInvoke(() => folder.StatusMessage = "Already Clean (0 B)");
                    logAction?.Invoke($"Checked {folder.Name}: Already clean (0 bytes)", LogLevel.Info);
                }

                UiInvoke(() => folder.IsCleaning = false);
            }, ct);
        }
        catch (OperationCanceledException)
        {
            UiInvoke(() =>
            {
                folder.IsCleaning = false;
                folder.StatusMessage = "Cancelled";
            });
            throw;
        }
        catch (Exception ex)
        {
            // A non-cancellation failure inside the clean must surface as a failed
            // category with a real status, not bubble up leaving "Cleaning..." on the
            // card and zeroed counters that read as success to callers.
            filesFailed++;
            UiInvoke(() =>
            {
                folder.IsCleaning = false;
                folder.StatusMessage = "Clean Error";
                folder.HasError = true;
                folder.ErrorMessage = ex.Message;
            });
            logAction?.Invoke($"Error cleaning {folder.Name}: {ex.Message}", LogLevel.Error);
        }
        finally
        {
            // Task.Run(ct) can skip its delegate (or the delegate can throw) before any
            // branch clears the flag; never leave the folder shown as "Cleaning...".
            UiInvoke(() => folder.IsCleaning = false);
            LiveDiagnostics.Event("clean", "end", new
            {
                id = folder.Id,
                name = folder.Name,
                freedBytes,
                filesDeleted,
                foldersDeleted,
                filesSkipped,
                filesFailed,
                status = folder.StatusMessage,
                error = folder.ErrorMessage,
                ms = Environment.TickCount64 - cleanStart
            });
        }

        return (freedBytes, filesDeleted, foldersDeleted, filesSkipped, filesFailed);
    }

    /// <summary>Upper bound on rulepack-supplied cleanup roots, so a malformed or hostile
    /// rulepack cannot inflate the allowed-root set without limit.</summary>
    private const int MaxOverrideRootCount = 512;

    /// <summary>
    /// Filters a user-rulepack-supplied root list before it becomes the allowedRoots of the
    /// planner and the executor.
    /// </summary>
    /// <remarks>
    /// These roots arrive from %APPDATA%\Deltempo\rules\*.json and were previously returned
    /// verbatim. Per-file ProtectionPolicy still ran downstream, but the ROOT itself was
    /// never checked - so a rulepack could nominate C:\Windows or the MSI source caches as a
    /// cleanup root and rely on nothing but the safety engine to notice. Roots are now
    /// validated once, here, and an unsafe root is dropped rather than merely made harder to
    /// reach. ForceDeleteGate - the strictest policy in the codebase - is applied because
    /// this is the only place a rulepack root passes through it.
    /// </remarks>
    private static List<string> ValidateOverrideRoots(List<string> roots)
    {
        var accepted = new List<string>(Math.Min(roots.Count, MaxOverrideRootCount));

        foreach (string root in roots)
        {
            if (accepted.Count >= MaxOverrideRootCount)
            {
                System.Diagnostics.Trace.WriteLine(
                    $"[Deltempo] Rulepack root list truncated at {MaxOverrideRootCount} entries.");
                break;
            }

            if (string.IsNullOrWhiteSpace(root)) continue;

            string canonical = WinTempCleaner.Core.Safety.PathSecurity.NormalizeCanonicalPath(root);
            if (string.IsNullOrEmpty(canonical))
            {
                System.Diagnostics.Trace.WriteLine($"[Deltempo] Rulepack root rejected (not canonicalizable): '{root}'");
                continue;
            }

            if (WinTempCleaner.Core.Safety.PathSecurity.HasPathTraversalSequences(root))
            {
                System.Diagnostics.Trace.WriteLine($"[Deltempo] Rulepack root rejected (traversal): '{root}'");
                continue;
            }

            if (WinTempCleaner.Core.Safety.PathSecurity.HasReparsePointComponent(canonical))
            {
                System.Diagnostics.Trace.WriteLine($"[Deltempo] Rulepack root rejected (crosses a junction/symlink): '{root}'");
                continue;
            }

            if (WinTempCleaner.Core.Safety.ProtectionPolicy.IsProtected(canonical, out string protectedReason))
            {
                System.Diagnostics.Trace.WriteLine(
                    $"[Deltempo] Rulepack root rejected (protected): '{canonical}' - {protectedReason}");
                continue;
            }

            if (WinTempCleaner.Core.Safety.ForceDeleteGate.Evaluate(canonical).Tier == WinTempCleaner.Core.Safety.ForceDeleteTier.AbsoluteBlock)
            {
                System.Diagnostics.Trace.WriteLine($"[Deltempo] Rulepack root rejected (absolute block): '{canonical}'");
                continue;
            }

            // Alias check: the lexical form can spell a protected tree through
            // an intermediate junction segment or an 8.3 short-name alias,
            // neither of which the string-prefix checks above can see. Resolve
            // to the final on-disk path and apply the same gates to that form.
            string finalForm = WinTempCleaner.Core.Safety.PathSecurity.TryGetFinalPath(canonical);
            if (!string.Equals(finalForm, canonical, StringComparison.OrdinalIgnoreCase))
            {
                if (WinTempCleaner.Core.Safety.ProtectionPolicy.IsProtected(finalForm, out string finalReason))
                {
                    System.Diagnostics.Trace.WriteLine(
                        $"[Deltempo] Rulepack root rejected (aliases into protected tree): '{root}' -> '{finalForm}' - {finalReason}");
                    continue;
                }

                if (WinTempCleaner.Core.Safety.ForceDeleteGate.Evaluate(finalForm).Tier == WinTempCleaner.Core.Safety.ForceDeleteTier.AbsoluteBlock)
                {
                    System.Diagnostics.Trace.WriteLine(
                        $"[Deltempo] Rulepack root rejected (aliases into absolute-block tree): '{root}' -> '{finalForm}'");
                    continue;
                }
            }

            accepted.Add(canonical);
        }

        return accepted.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static List<string> ResolveDirectoriesForFolder(TargetFolderInfo folder)
    {
        if (folder.ResolvedDirectoriesOverride != null && folder.ResolvedDirectoriesOverride.Count > 0)
        {
            return ValidateOverrideRoots(folder.ResolvedDirectoriesOverride);
        }

        var dirs = new List<string>();

        if (folder.Id == "WinUpgradeLeftovers") dirs.AddRange(GetUpgradeLeftoverDirectories());
        else if (folder.Id == "WinUpdateCleanup") { /* DISM component-store scope: no filesystem root to enumerate. */ }
        else if (folder.Id == "WinComponentCaches") dirs.AddRange(GetComponentCacheDirectories());
        else if (folder.Id == "WinStoreAppCaches") dirs.AddRange(GetStoreAppCacheDirectories());
        else if (folder.Id == "DeviceDriverPackages") dirs.AddRange(GetDeviceDriverDirectories());
        else if (folder.Id == "DefenderAntivirus") dirs.AddRange(GetDefenderDirectories());
        else if (folder.Id == "WinSystemLogs") dirs.AddRange(GetWinSystemLogDirectories());
        else if (folder.Id == "SystemDumps") dirs.AddRange(GetSystemDumpDirectories());
        else if (folder.Id == "TemporaryInternetFiles") dirs.AddRange(GetTemporaryInternetDirectories());
        else if (folder.Id == "RemoteDesktopCache") dirs.AddRange(GetRemoteDesktopCacheDirectories());
        else if (folder.Id == "SystemUsageTraces") dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Windows", "Recent"));
        else if (folder.Id == "GpuShaderCaches") dirs.AddRange(GetGpuShaderDirectories());
        else if (folder.Id == "GamingLaunchers") dirs.AddRange(GetGamingLauncherDirectories());
        else if (folder.Id == "MediaCreatorCaches") dirs.AddRange(GetMediaCreatorDirectories());
        else if (folder.Id == "MobileDevResiduals") dirs.AddRange(GetMobileDevDirectories());
        else if (folder.Id == "AppCacheSweeper") dirs.AddRange(GetAppCacheDirectories());
        else if (folder.Id == "MessagingAppCaches") dirs.AddRange(GetMessagingAppCacheDirectories());
        else if (folder.Id == "BrowserCaches") dirs.AddRange(GetBrowserCacheDirectories());
        else if (folder.Id == "DevPackageCaches") dirs.AddRange(GetDevPackageDirectories());
        else if (folder.Id == "WinDeliveryOpt") dirs.AddRange(GetDeliveryOptimizationDirectories());
        else if (!string.IsNullOrWhiteSpace(folder.FolderPath)) dirs.Add(folder.FolderPath);

        // Prune nested duplicates: resolver tables frequently contribute both a parent and
        // one of its own subdirectories (e.g. Cache + Cache\Data, or a logs root plus its
        // per-app subfolders). Recursion already covers the child, so keeping both counted
        // every file twice - inflating the scan total AND planning duplicate deletion
        // actions that the executor then silently re-skips.
        return PruneNestedDirectories(dirs);
    }

    /// <summary>
    /// Removes any directory that is contained inside another directory of the same list.
    /// Comparison is ordinal and case-insensitive, matching Windows path semantics; exact
    /// duplicates collapse too. Runs on already-resolved absolute paths, so no
    /// canonicalization is required here (callers canonicalize roots downstream).
    /// </summary>
    private static List<string> PruneNestedDirectories(List<string> dirs)
    {
        if (dirs.Count <= 1) return dirs;

        var unique = new List<string>(dirs.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in dirs)
        {
            if (!string.IsNullOrWhiteSpace(dir) && seen.Add(dir))
            {
                unique.Add(dir);
            }
        }

        if (unique.Count <= 1) return unique;

        var nested = new List<bool>(unique.Count);
        for (int i = 0; i < unique.Count; i++)
        {
            bool contained = false;
            for (int j = 0; j < unique.Count && !contained; j++)
            {
                if (i != j && PathSecurity.IsSubpathOf(unique[i], unique[j]))
                {
                    contained = true;
                }
            }
            nested.Add(contained);
        }

        var pruned = new List<string>(unique.Count);
        for (int i = 0; i < unique.Count; i++)
        {
            if (!nested[i]) pruned.Add(unique[i]);
        }

        if (pruned.Count != dirs.Count)
        {
            System.Diagnostics.Trace.WriteLine(
                $"[Deltempo] Pruned {dirs.Count - pruned.Count} nested/duplicate director" +
                (dirs.Count - pruned.Count == 1 ? "y" : "ies") + " from scope.");
        }

        return pruned;
    }

    /// <summary>
    /// Execution order for a multi-scope clean: identical to the input order except
    /// the component-store scope runs LAST. DISM /StartComponentCleanup takes minutes
    /// (9.5 min measured on a routine machine) while every file scope finishes in
    /// seconds; running it mid-list left every later scope parked behind it and made
    /// the whole clean look frozen. The sort is stable, so the relative order of
    /// everything else is preserved.
    /// </summary>
    public static List<TargetFolderInfo> OrderTargetsForCleaning(IEnumerable<TargetFolderInfo> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);
        return targets.OrderBy(t => t.Id == "WinUpdateCleanup" ? 1 : 0).ToList();
    }

    /// <summary>
    /// Public wrapper for dry-run planning. Returns resolved directories for a target folder.
    /// </summary>
    public static List<string> ResolveDirectoriesForFolderPublic(TargetFolderInfo folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return ResolveDirectoriesForFolder(folder);
    }

    /// <summary>
    /// Permanent removal of a vetted orphaned-app residual folder, used when the user has
    /// Send-to-Recycle-Bin turned OFF. The recycle path moves the folder into the Recycle
    /// Bin without following links; the permanent path must provide the same guarantee,
    /// so this mirrors the recursive-delete guards RootLeftoverPurgeService applies
    /// (protected-descendant refusal, attribute stripping) and verifies the outcome.
    /// internal rather than private so Deltempo.Tests (InternalsVisibleTo) can pin the
    /// toggle-respecting behaviour with real filesystem cases.
    /// </summary>
    internal static bool DeleteOrphanResidualPermanently(string folderPath, Action<string, LogLevel> logAction)
    {
        try
        {
            if (!Directory.Exists(folderPath)) return false;

            // Never delete a link itself as if it were a folder - same rationale as the
            // recycle path's reparse refusal.
            if (WinTempCleaner.Core.Safety.PathSecurity.IsReparsePointOrLink(folderPath))
            {
                logAction($"Safety shield kept '{folderPath}': it is a junction or symlink, not a real folder.", LogLevel.Warning);
                return false;
            }

            // TOCTOU revalidation against the protection policy (canonicalization, reparse,
            // attribute and denylist checks). Unrestricted roots: the orphan resolver
            // already vetted this folder against the AppModel repository before proposing it.
            if (!WinTempCleaner.Core.Cleaning.CleanupExecutor.RevalidateBeforeDeletion(
                    folderPath, allowedRoots: null, expectedSize: null, expectedTimestamp: null,
                    out _, out string failureReason, out _))
            {
                logAction($"Safety shield kept '{folderPath}': {failureReason}", LogLevel.Warning);
                return false;
            }

            // Directory.Delete removes a whole subtree in one syscall, so the per-file
            // policy check never runs for descendants. Refuse when anything beneath is
            // durable AppData application state (OneDrive sync DB, Office licences,
            // credential vaults, key stores).
            if (ProtectionPolicy.TryGetProtectedDescendant(folderPath, out string protectedSubtree))
            {
                logAction(
                    $"Safety shield kept '{folderPath}': it contains protected application data ('{protectedSubtree}'). " +
                    "Remove or move that data manually, then retry.",
                    LogLevel.Warning);
                return false;
            }

            // Strip ReadOnly/Hidden/System so Directory.Delete is not refused by an
            // attribute alone. Walk the tree WITHOUT descending into links - links are
            // detached below, not traversed.
            DetachLinksAndStripAttributes(folderPath);

            // Directory.Delete(recursive: true) handles links differently per runtime:
            // on .NET 11 it removes a nested junction itself, on .NET 10 it throws
            // UnauthorizedAccessException on it, and on .NET Framework it FOLLOWED the
            // link. Neither behaviour is acceptable here, so every nested link has
            // already been detached explicitly above and the recursive delete now runs
            // on a plain, link-free tree. Verified by the junction-survival test.
            Directory.Delete(folderPath, recursive: true);
            return !Directory.Exists(folderPath);
        }
        catch (Exception ex)
        {
            logAction($"Could not permanently delete '{folderPath}': {ex.Message}", LogLevel.Warning);
            System.Diagnostics.Trace.WriteLine(
                $"[Deltempo] DeleteOrphanResidualPermanently failed for '{folderPath}': {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Walks <paramref name="dir"/> and every real subdirectory without descending into
    /// links. Junctions and symlinks are deleted AS LINKS - Directory.Delete(recursive:
    /// false) / File.Delete remove the link itself and never touch the target, verified
    /// by probe on .NET 10 and 11. Real files and directories get ReadOnly/Hidden/System
    /// stripped so the caller's recursive delete is not refused by an attribute alone.
    /// Individual failures are swallowed: the caller's final Directory.Delete still
    /// fails visibly on leftovers.
    /// </summary>
    private static void DetachLinksAndStripAttributes(string dir)
    {
        // Strip a bad attribute on this real directory itself (never on a link - the
        // ReparsePoint check at the call site above already routed links elsewhere).
        try
        {
            var dirAttrs = File.GetAttributes(dir);
            if ((dirAttrs & FileAttributes.ReparsePoint) == 0 &&
                (dirAttrs & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System)) != 0)
            {
                File.SetAttributes(dir, FileAttributes.Directory);
            }
        }
        catch { }

        foreach (string child in Directory.EnumerateFileSystemEntries(dir))
        {
            FileAttributes attrs;
            try
            {
                attrs = File.GetAttributes(child);
            }
            catch
            {
                continue; // unreadable entry: the caller's Directory.Delete reports it
            }

            if ((attrs & FileAttributes.ReparsePoint) != 0)
            {
                // Never traverse a link: destroy the link, never the data behind it.
                try
                {
                    if ((attrs & FileAttributes.Directory) != 0)
                        Directory.Delete(child, recursive: false);
                    else
                        File.Delete(child);
                }
                catch { }
            }
            else
            {
                if ((attrs & FileAttributes.Directory) != 0)
                {
                    DetachLinksAndStripAttributes(child);
                }
                else if ((attrs & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System)) != 0)
                {
                    try { File.SetAttributes(child, FileAttributes.Normal); } catch { }
                }
            }
        }
    }


    public static readonly string[] CommunicationAppKeywords =
    {
        "whatsapp", "telegram", "msteams", "teams", "discord", "slack", "signal",
        "skype", "zoom", "viber", "element", "wechat", "line", "kakao", "messenger",
        "session", "threema", "wire", "icq", "mattermost", "webex", "cisco-spark", "ciscospark",
        "ringcentral", "thunderbird", "outlook", "rocketchat", "keybase", "zulip", "chime", "flock",
        "matrix", "accountscontrol", "aad", "cloudexperiencehost", "bioenrollment", "auth"
    };

    // NOTE: two thin wrappers used to live here - IsProtectedSessionOrCredentialFile and
    // IsProtectedFile. Each was a one-line passthrough to ProtectionPolicy.IsProtected
    // and neither had a product caller, so the rule was only ever exercised through a
    // dead API. The policy itself is enforced at nine call sites (CleanupExecutor,
    // FileSafetyEngine, ForceDeleteGate, RestartManagerService, DuplicateFileService,
    // StoreAppOrphanResolver and CleanerService), and the test now pins THAT directly.

}
