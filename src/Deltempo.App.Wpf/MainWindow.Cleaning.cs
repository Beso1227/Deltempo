using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinTempCleaner.Core.Diagnostics;
using WinTempCleaner.Core.Safety;
using WinTempCleaner.Core.Scanning;
using WinTempCleaner.Models;
using WinTempCleaner.Services;
using WinTempCleaner.ViewModels;

namespace WinTempCleaner;

// Scan, smart-clean, 1-click deep clean, target selection, inspector and audit export.
public partial class MainWindow
{

    private async void ScanButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy) return;
        await RunScanAllAsync();
    }

    private async Task RunScanAllAsync()
    {
        _isBusy = true;
        SetControlsEnabled(false);
        _cts = new CancellationTokenSource();

        AppProgressBar.IsIndeterminate = true;
        ProgressStatusText.Text = "Scanning all target categories...";
        ProgressPercentageText.Text = "--";
        AddLog("Starting full precision scan of temporary locations...", LogLevel.Info);

        EmptyStateBorder.Visibility = Visibility.Collapsed;
        SkeletonItemsControl.Visibility = Visibility.Visible;
        ShellMotion.Enter(SkeletonItemsControl, risePx: 6);
        TargetCardsItemsControl.Visibility = Visibility.Collapsed;

        try
        {
            bool safeMode = SafeModeCheckBox.IsChecked == true;
            var velocity = new WinTempCleaner.Core.Scanning.ScanVelocityTracker();
            int completedCount = 0;
            int totalTargets = _targets.Count;
            long lastUiUpdateTicks = Stopwatch.GetTimestamp();

            await WinTempCleaner.Core.Scanning.VolumeScanCoordinator.ExecutePartitionedAsync(
                _targets,
                // Partition on the volume the target's REAL directories live on. Keying on
                // FolderPath put all seventeen display-string scopes into one "DEFAULT"
                // partition, so the whole scan ran at parallelism 3 regardless of how many
                // drives were present.
                target => WinTempCleaner.Core.Scanning.VolumeScanCoordinator
                    .ResolveVolumeKeyForTarget(target, WinTempCleaner.Services.CleanerService.ResolveDirectoriesForFolderPublic),
                async (target, token) =>
                {
                    await _cleanerService.ScanFolderAsync(target, AddLog, token, safeMode);
                    int done = Interlocked.Increment(ref completedCount);
                    velocity.RecordProgress(target.SizeBytes, target.FileCount);

                    long now = Stopwatch.GetTimestamp();
                    if (Stopwatch.GetElapsedTime(Interlocked.Read(ref lastUiUpdateTicks), now).TotalMilliseconds >= 250 || done == totalTargets)
                    {
                        Interlocked.Exchange(ref lastUiUpdateTicks, now);
                        string rateStr = velocity.GetFormattedVelocity();
                        var eta = velocity.EstimateRemaining(done, totalTargets);
                        string etaStr = eta.HasValue && eta.Value.TotalSeconds >= 1 ? $" • ETA: {eta.Value.TotalSeconds:N0}s" : string.Empty;
                        // One scope can legitimately outlive all the others (system analysis,
                        // a large folder). Name it instead of parking the bar on a stale ETA.
                        string[] remaining = done == totalTargets - 1
                            ? _targets.Where(t => t.IsScanning).Take(2).Select(t => t.Name).ToArray()
                            : Array.Empty<string>();
                        string finishing = remaining.Length > 0
                            ? " • finishing " + string.Join(", ", remaining)
                            : string.Empty;

                        _ = Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (_isBusy)
                            {
                                ProgressStatusText.Text = $"Scanning ({done}/{totalTargets}) • {rateStr}{(finishing.Length > 0 ? finishing : etaStr)}";
                                double pct = (double)done / totalTargets * 100.0;
                                AppProgressBar.IsIndeterminate = false;
                                AppProgressBar.Value = pct;
                                ProgressPercentageText.Text = $"{(int)pct}%";
                                LiveDiagnostics.Event("scan", "progress", new
                                {
                                    done,
                                    total = totalTargets,
                                    pct,
                                    status = ProgressStatusText.Text
                                });
                            }
                        }));
                    }
                },
                maxParallelismPerVolume: 3,
                ct: _cts.Token,
                diagnostics: (volume, elapsed) =>
                    ScanDiagnostics.ReportSlowVolumeResolution(volume, elapsed, AddLog));

            ShellMotion.StopTree(SkeletonItemsControl);
            SkeletonItemsControl.Visibility = Visibility.Collapsed;
            TargetCardsItemsControl.Visibility = Visibility.Visible;
            ShellMotion.Enter(TargetCardsItemsControl, risePx: 8);

            if (_targets.Count == 0 || _targets.All(t => t.SizeBytes == 0 && t.ProtectedBytes == 0 && t.ReviewRequiredBytes == 0 && !t.HasError && !t.IsScanning))
            {
                EmptyStateBorder.Visibility = Visibility.Visible;
            }

            RecalculateTotals();
            ProgressStatusText.Text = "Scan completed. Ready to clean.";
            AddLog($"Scan finished in {velocity.Elapsed.TotalSeconds:N1}s ({velocity.GetFormattedVelocity()}). Total reclaimable space: {HeroSizeText.Text}", LogLevel.Success);
        }
        catch (OperationCanceledException)
        {
            ShellMotion.StopTree(SkeletonItemsControl);
            SkeletonItemsControl.Visibility = Visibility.Collapsed;
            TargetCardsItemsControl.Visibility = Visibility.Visible;
            ShellMotion.Enter(TargetCardsItemsControl, risePx: 8);
            ProgressStatusText.Text = "Scan cancelled.";
            AddLog("Scan operation was cancelled by user.", LogLevel.Warning);
        }
        catch (Exception ex)
        {
            ShellMotion.StopTree(SkeletonItemsControl);
            SkeletonItemsControl.Visibility = Visibility.Collapsed;
            TargetCardsItemsControl.Visibility = Visibility.Visible;
            ShellMotion.Enter(TargetCardsItemsControl, risePx: 8);
            ProgressStatusText.Text = "Scan error.";
            AddLog($"Scan error: {ex.Message}", LogLevel.Error);
        }
        finally
        {
            AppProgressBar.IsIndeterminate = false;
            AppProgressBar.Value = 0;
            ProgressPercentageText.Text = "0%";
            _isBusy = false;
            SetControlsEnabled(true);
        }
    }

    private void CleanButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy) return;

        var selectedTargets = _targets.Where(t => t.IsSelected).ToList();
        if (selectedTargets.Count == 0)
        {
            AddLog("Please select at least one category to clean.", LogLevel.Warning);
            ProgressStatusText.Text = "No categories selected.";
            return;
        }

        // PHASE 0: Elevation gate. Selected system categories may be inaccessible
        // when running as a standard user (asInvoker manifest). Offer a UAC
        // re-launch instead of failing per-file with access-denied noise.
        var elevation = CleaningPipelineViewModel.GetElevationRequirement(selectedTargets);
        if (elevation.RequiresElevation)
        {
            string blockedList = elevation.BlockedCategoryNames.Count <= 4
                ? string.Join(", ", elevation.BlockedCategoryNames)
                : string.Join(", ", elevation.BlockedCategoryNames.Take(4)) + $" and {elevation.BlockedCategoryNames.Count - 4} more";

            var elevationChoice = AppDialog.Show(
                $"The selected categories require Administrator privileges and are not accessible from this session:\n\n{blockedList}\n\nRelaunch Deltempo as Administrator now?",
                "Administrator Privileges Required",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (elevationChoice == MessageBoxResult.Yes)
            {
                AddLog("Relaunching with Administrator privileges to clean protected system categories...", LogLevel.Info);
                ElevationService.RestartAsAdmin();
            }
            else
            {
                AddLog("Cleanup cancelled: Administrator privileges are required for the selected categories.", LogLevel.Warning);
                ProgressStatusText.Text = "Elevation required for selected categories.";
            }
            return;
        }

        bool safeMode = SafeModeCheckBox.IsChecked == true;
        bool recycleBin = SettingsService.Current.SendToRecycleBin;

        // Confirmation content is derived in CleaningPipelineViewModel (unit-tested, MVVM phase 1).
        var preview = CleaningPipelineViewModel.BuildConfirmationPreview(selectedTargets, safeMode, recycleBin);

        ConfirmModalSizeText.Text = preview.EstimatedSizeText;
        ConfirmModalShieldText.Text = preview.ShieldText;
        ConfirmModalShieldBadge.BorderBrush = preview.IsShieldActive ? (Brush)FindResource("EmeraldGreenBrush") : (Brush)FindResource("AmberWarningBrush");
        ConfirmModalShieldBadge.Background = preview.IsShieldActive
            ? (Brush)FindResource("SuccessSurfaceBrush")
            : (Brush)FindResource("WarningSurfaceBrush");

        if (preview.IsRecycleBinMode)
        {
            ConfirmModalDeletionModeTitle.Text = preview.DeletionModeTitle;
            ConfirmModalDeletionModeDesc.Text = preview.DeletionModeDescription;
            ConfirmModalDeletionModeIcon.Text = "\uE74D";
            ConfirmModalDeletionModeIcon.Foreground = (Brush)FindResource("ElectricCyanBrush");
            ConfirmModalDeletionModeBorder.BorderBrush = (Brush)FindResource("HairlineBorderBrush");
        }
        else
        {
            ConfirmModalDeletionModeTitle.Text = preview.DeletionModeTitle;
            ConfirmModalDeletionModeDesc.Text = preview.DeletionModeDescription;
            ConfirmModalDeletionModeIcon.Text = "\uE7BA";
            ConfirmModalDeletionModeIcon.Foreground = (Brush)FindResource("AmberWarningBrush");
            ConfirmModalDeletionModeBorder.BorderBrush = (Brush)FindResource("WarningBorderSoftBrush");
        }

        ConfirmModalSummaryText.Text = preview.CategorySummary;
        ConfirmModalOverlay.Visibility = Visibility.Visible;
    }

    private void CancelConfirmModal_Click(object sender, RoutedEventArgs e)
    {
        ConfirmModalOverlay.Visibility = Visibility.Collapsed;
    }

    private async void ProceedConfirmModal_Click(object sender, RoutedEventArgs e)
    {
        ConfirmModalOverlay.Visibility = Visibility.Collapsed;
        await ExecuteCleanupAsync();
    }

    private async Task ExecuteCleanupAsync()
    {
        // Multi-minute servicing scopes (DISM component cleanup) run last so every
        // file scope completes in seconds instead of parking behind them.
        var selectedTargets = WinTempCleaner.Services.CleanerService.OrderTargetsForCleaning(
            _targets.Where(t => t.IsSelected));
        if (selectedTargets.Count == 0) return;

        bool safeMode = SafeModeCheckBox.IsChecked == true;
        _isBusy = true;
        SetControlsEnabled(false);
        CancelButton.Visibility = Visibility.Visible;
        _cts = new CancellationTokenSource();

        var stopwatch = Stopwatch.StartNew();
        long totalFreed = 0;
        int totalFilesDeleted = 0;
        int totalFoldersDeleted = 0;
        int totalFilesSkipped = 0;
        int totalFilesInUse = 0;
        int totalFilesShielded = 0;
        int totalFilesPolicy = 0;
        int totalFilesFailed = 0;
        long totalRecycledBytes = 0;
        int totalRecycledFiles = 0;

        // Targets this run actually reached, so the post-run accounting does not claim
        // success for work the loop broke out of before doing.
        var completedTargets = new HashSet<TargetFolderInfo>();

        AddLog($"Starting cleanup with Safety Shield {(safeMode ? "ENABLED (>24h old only)" : "DISABLED (all files)")}...", LogLevel.Info);

        try
        {
            for (int i = 0; i < selectedTargets.Count; i++)
            {
                if (_cts.IsCancellationRequested) break;

                var target = selectedTargets[i];
                // Recorded as reached BEFORE the await, so a cancelled run can tell which
                // targets were actually attempted from the ones it never got to.
                completedTargets.Add(target);
                double targetBaseProgress = (double)i / selectedTargets.Count * 100;
                double targetSpan = 100.0 / selectedTargets.Count;

                ProgressStatusText.Text = $"Cleaning {target.Name}...";
                LiveDiagnostics.Event("clean", "target", new
                {
                    name = target.Name,
                    index = i + 1,
                    total = selectedTargets.Count
                });

                long lastDispatchTicks = 0;
                var progressHandler = new Action<double>(val =>
                {
                    long now = Stopwatch.GetTimestamp();
                    if (val >= 1.0 || Stopwatch.GetElapsedTime(Interlocked.Read(ref lastDispatchTicks)).TotalMilliseconds >= 50)
                    {
                        Interlocked.Exchange(ref lastDispatchTicks, now);
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            double currentPct = targetBaseProgress + (val * targetSpan);
                            AppProgressBar.Value = Math.Min(100, currentPct);
                            ProgressPercentageText.Text = $"{(int)AppProgressBar.Value}%";
                            LiveDiagnostics.Event("clean", "progress", new
                            {
                                target = target.Name,
                                pct = AppProgressBar.Value
                            });
                        }));
                    }
                });

                var (freed, filesDel, foldersDel, filesSkip, filesFailed) = await _cleanerService.CleanFolderAsync(
                    target,
                    safeMode,
                    AddLog,
                    progressHandler,
                    _cts.Token);

                totalFreed += freed;
                totalFilesDeleted += filesDel;
                totalFoldersDeleted += foldersDel;
                totalFilesSkipped += filesSkip;

                // filesFailed (the returned tuple) is the authoritative failure count:
                // it includes locked failures and special-scope failures (Recycle Bin,
                // restore points, DISM, orphans) that have no transaction result at all.
                // FailedExecutionCount alone excluded both groups from the summary.
                totalFilesFailed += filesFailed;

                if (target.LastTransactionResult != null)
                {
                    totalFilesInUse += target.LastTransactionResult.InUseLockedCount;
                    totalFilesShielded += target.LastTransactionResult.RecentShieldedCount;
                    totalFilesPolicy += target.LastTransactionResult.PolicyProtectedCount;
                    totalRecycledBytes += target.LastTransactionResult.RecycledBytes;
                    totalRecycledFiles += target.LastTransactionResult.RecycledCount;
                }
            }

            stopwatch.Stop();
            AppProgressBar.Value = 100;
            ProgressPercentageText.Text = "100%";

            RecalculateTotals();
            UpdateDriveTelemetry(totalFreed);

            // Zero out the targets that actually completed, so the hero reflects reality right
            // now, then re-measure everything in the background.
            //
            // This loop used to run over ALL selectedTargets unconditionally - including
            // those the `break` at the top of the loop never reached - so a CANCELLED run
            // reported every target as clean (0 bytes) and then re-scanned to reveal they
            // were not. Cancelled or partially-completed targets are left alone and the
            // background rescan is what corrects them.
            bool runWasCancelled = _cts.IsCancellationRequested;
            foreach (var t in selectedTargets)
            {
                if (runWasCancelled && !completedTargets.Contains(t))
                {
                    continue;
                }

                t.SizeBytes = 0;
                t.FileCount = 0;
                t.FolderCount = 0;
            }
            RecalculateTotals(); // push zeroed values to HeroSizeText + CleanButtonText instantly

            // Background rescan: re-measures remaining targets and updates the hero with real numbers
            _ = Task.Run(async () =>
            {
                await Task.Delay(600);
                // Capture the token for THIS run. Calling ScanButton_Click starts a fresh
                // scan that reassigns the shared _cts field; without this, cancelling the
                // original cleanup could cancel an unrelated rescan (or fail to cancel
                // this one) depending on timing.
                await Dispatcher.InvokeAsync(() => ScanButton_Click(this, new RoutedEventArgs()));
            });

            _lastSummary = new CleanSummary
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
                ElapsedTime = stopwatch.Elapsed
            };

            ProgressStatusText.Text = "Cleanup complete";
            SoundService.PlayCleanResultSound(_lastSummary);

            var skipDetails = new List<string>();
            if (totalFilesInUse > 0) skipDetails.Add($"{totalFilesInUse:N0} in use");
            if (totalFilesShielded > 0) skipDetails.Add($"{totalFilesShielded:N0} shielded <24h");
            if (totalFilesPolicy > 0) skipDetails.Add($"{totalFilesPolicy:N0} protected");
            if (totalFilesFailed > 0) skipDetails.Add($"{totalFilesFailed:N0} failed");
            string skipDetailStr = skipDetails.Count > 0 ? $" ({string.Join(", ", skipDetails)})" : string.Empty;

            string recycledDetail = totalRecycledBytes > 0
                ? $", plus {TargetFolderInfo.FormatBytes(totalRecycledBytes)} moved to Recycle Bin ({totalRecycledFiles:N0} files, frees when emptied)"
                : string.Empty;
            AddLog($"Cleanup Finished: Freed {_lastSummary.FormattedFreedSize} ({totalFilesDeleted:N0} deleted{recycledDetail}{skipDetailStr}) in {stopwatch.Elapsed.TotalSeconds:N1}s", totalFilesFailed > 0 ? LogLevel.Warning : LogLevel.Success);

            // Show Animated Celebration Modal Dialog
            if (totalFilesSkipped > 0)
            {
                CelebrationModalTitleText.Text = totalFilesInUse > 0 ? "Cleanup complete (some files in use)" : "Cleanup complete";
                CelebrationReclaimedText.Text = $"Reclaimed {_lastSummary.FormattedFreedSize}{skipDetailStr}";
            }
            else
            {
                CelebrationModalTitleText.Text = "Cleanup complete";
                CelebrationReclaimedText.Text = $"Reclaimed {_lastSummary.FormattedFreedSize}";
            }
            CelebrationFilesText.Text = $"{totalFilesDeleted:N0}";
            CelebrationFoldersText.Text = $"{totalFoldersDeleted:N0}";
            CelebrationRamText.Text = "-- MB";
            CelebrationTimeText.Text = $"{stopwatch.Elapsed.TotalSeconds:N1}s";

            if (totalFilesInUse > 0)
            {
                CelebrationViewLockedBtn.Visibility = Visibility.Visible;
                CelebrationViewLockedBtn.Content = $"View Locked Files ({totalFilesInUse:N0})";
            }
            else
            {
                CelebrationViewLockedBtn.Visibility = Visibility.Collapsed;
            }

            ShowInUseApps(totalFilesInUse);

            CelebrationModalOverlay.Visibility = Visibility.Visible;
        }
        catch (OperationCanceledException)
        {
            ProgressStatusText.Text = "Cleanup cancelled.";
            SoundService.PlayWarningSound();
            AddLog("Cleanup was cancelled by user.", LogLevel.Warning);
        }
        catch (Exception ex)
        {
            ProgressStatusText.Text = "Error during cleanup.";
            SoundService.PlayErrorSound();
            AddLog($"Cleanup Error: {ex.Message}", LogLevel.Error);
        }
        finally
        {
            _isBusy = false;
            CancelButton.Visibility = Visibility.Collapsed;
            SetControlsEnabled(true);
        }
    }

    private void CelebrationViewLocked_Click(object sender, RoutedEventArgs e)
    {
        CelebrationModalOverlay.Visibility = Visibility.Collapsed;

        // The shared collector, so the inspector and CLI list exactly the same
        // files for the same run.
        List<LockedFileItem> lockedRecords =
            Core.Cleaning.LockedFileCollector.FromTargets(_targets);

        LockedFilesModalOverlay.PopulateAndOpen(lockedRecords);
    }

    /// <summary>
    /// Opens the Force Delete modal with an empty list so the user can pick files/folders to purge.
    /// </summary>
    private void OpenForceDeleteModal_Click(object sender, RoutedEventArgs e)
    {
        // Route through the workspace switch so Force Delete behaves like every other top-bar
        // tab: it closes whatever is open, highlights its own button, and toggles off when the
        // active tab is clicked again.
        SwitchWorkspaceView(WorkspaceView.ForceDelete);
    }

    private void CloseCelebration_Click(object sender, RoutedEventArgs e)
    {
        CelebrationModalOverlay.Visibility = Visibility.Collapsed;
    }

    private void CelebrationExport_Click(object sender, RoutedEventArgs e)
    {
        CelebrationModalOverlay.Visibility = Visibility.Collapsed;
        ExportAuditReport_Click(sender, e);
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        CancelButton.IsEnabled = false;
        ProgressStatusText.Text = "Cancelling operation...";
    }

    /// <summary>
    /// Opens the read-only AppData footprint report. Deliberately does NOT toggle busy state
    /// or the progress strip: this runs no cleanup and blocks no scanner, so it must stay
    /// available while a scan or clean is in flight.
    /// </summary>
    private void SettingsAppDataReportBtn_Click(object sender, RoutedEventArgs e)
    {
        if (AppDataFootprintModalOverlay == null) return;

        AppDataFootprintModalOverlay.PopulateAndOpen();
        AddLog("Opened the AppData footprint report (read only - nothing is deleted)", LogLevel.Info);
    }

    private async void HeroOneClickDeepCleanBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy) return;

        SoundService.PlayClickSound();
        _isBusy = true;
        _cts = new CancellationTokenSource();
        SetControlsEnabled(false);
        CancelButton.Visibility = Visibility.Visible;
        CancelButton.IsEnabled = true;

        ProgressStatusText.Text = "Running 1-Click Deep Clean...";
        HeroSubtext.Text = "Autonomous deep clean in progress...";

        try
        {
            // Progress<T> already marshals to the UI thread. The extra Dispatcher.Invoke
            // made every stage update synchronous on the worker; throttle to ~10 fps too.
            long lastProgressTicks = 0;
            var progress = new Progress<DeepCleanProgress>(p =>
            {
                long now = Stopwatch.GetTimestamp();
                if (Stopwatch.GetElapsedTime(lastProgressTicks, now).TotalMilliseconds < 100 &&
                    !string.IsNullOrEmpty(p.CurrentStage)) return;
                lastProgressTicks = now;
                ProgressStatusText.Text = $"[{p.CurrentStage}] {p.DetailMessage}";
                HeroSubtext.Text = p.DetailMessage;
            });

            var result = await DeepCleanEngine.ExecuteDeepCleanAsync(
                logAction: (msg, lvl) => AddLog(msg, lvl),
                progress: progress,
                purgeAllRestorePoints: false,
                ct: _cts.Token);

            _lastSummary = new CleanSummary
            {
                TotalFreedBytes = result.DiskFreedBytes,
                TotalFilesDeleted = result.FilesDeleted,
                TotalFoldersDeleted = result.FoldersDeleted,
                TotalFilesSkipped = result.FilesSkipped,
                ElapsedTime = result.Duration
            };

            ProgressStatusText.Text = $"Deep Clean complete. Reclaimed {result.FormattedDiskFreed} disk, {result.FormattedRamFreed} RAM.";
            HeroSubtext.Text = $"Last Clean: {result.FormattedDiskFreed} disk, {result.FormattedRamFreed} RAM freed in {result.Duration.TotalSeconds:0.1}s";
            AddLog($"1-Click Deep Clean complete: Reclaimed {result.FormattedDiskFreed} disk, {result.FormattedRamFreed} RAM ({result.FilesDeleted:N0} files deleted)", LogLevel.Success);

            // Update Telemetry & Hero Cards
            UpdateDriveTelemetry();
            UpdateMemoryTelemetry();

            // Display Celebration Modal
            CelebrationModalTitleText.Text = "Deep Clean complete";
            CelebrationReclaimedText.Text = $"Reclaimed {result.FormattedDiskFreed} disk and {result.FormattedRamFreed} RAM";
            CelebrationFilesText.Text = $"{result.FilesDeleted:N0}";
            CelebrationFoldersText.Text = $"{result.FoldersDeleted:N0}";
            CelebrationRamText.Text = result.FormattedRamFreed;
            CelebrationTimeText.Text = $"{result.Duration.TotalSeconds:0.1}s";
            CelebrationModalOverlay.Visibility = Visibility.Visible;

            // Trigger a background rescan to refresh target cards
            _ = Task.Run(async () =>
            {
                await Task.Delay(800);
                await Dispatcher.InvokeAsync(() => ScanButton_Click(this, new RoutedEventArgs()));
            });
        }
        catch (OperationCanceledException)
        {
            ProgressStatusText.Text = "Deep Clean cancelled.";
            HeroSubtext.Text = "Deep clean cancelled by user.";
            AddLog("1-Click Deep Clean was cancelled by user.", LogLevel.Warning);
        }
        catch (Exception ex)
        {
            ProgressStatusText.Text = "Error during Deep Clean.";
            HeroSubtext.Text = $"Error: {ex.Message}";
            AddLog($"1-Click Deep Clean error: {ex.Message}", LogLevel.Error);
        }
        finally
        {
            _isBusy = false;
            CancelButton.Visibility = Visibility.Collapsed;
            SetControlsEnabled(true);
        }
    }

    private async void SmartCleanButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy) return;
        SelectSafeOnlyButton_Click(sender, e);
        await ExecuteCleanupAsync();
    }

    private void SelectSafeOnlyButton_Click(object sender, RoutedEventArgs e)
    {
        // Selects only 100% safe caches. Shared rule so "safe" means
        // the same thing on both: orphaned app leftovers and irreversible scopes
        // (DISM /ResetBase) stay unticked.
        CleaningPipelineViewModel.SelectSafeTargets(_targets);
        RecalculateTotals();
        AddLog("Selected safe cache categories.", LogLevel.Info);
    }

    private void SelectAllButton_Click(object sender, RoutedEventArgs e)
    {
        foreach (var target in _targets)
        {
            target.IsSelected = true;
        }
        RecalculateTotals();
    }

    private void DeselectAllButton_Click(object sender, RoutedEventArgs e)
    {
        foreach (var target in _targets)
        {
            target.IsSelected = false;
        }
        RecalculateTotals();
    }

    private void TargetCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        RecalculateTotals();
    }

    private void SafeModeCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        bool isSafe = SafeModeCheckBox.IsChecked == true;
        AddLog(isSafe
            ? "Safety Shield ENABLED: Files created/modified within last 24 hours will be preserved."
            : "Safety Shield DISABLED: All files in selected categories will be removed.",
            LogLevel.Info);
    }

    private void RetryScanTarget_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is TargetFolderInfo target)
        {
            target.HasError = false;
            target.ErrorMessage = string.Empty;
            target.StatusMessage = "Retrying...";
            target.IsScanning = true;

            _ = Task.Run(async () =>
            {
                await _cleanerService.ScanFolderAsync(target, AddLog, CancellationToken.None, SafeModeCheckBox.IsChecked == true);
            });
        }
    }

    private void InspectTarget_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is TargetFolderInfo target)
        {
            _inspectedFiles.Clear();
            foreach (var f in target.TopFiles)
            {
                _inspectedFiles.Add(f);
            }

            InspectorTitleText.Text = $"{target.Name} — Top Junk Files";
            InspectorSubtitleText.Text = $"Showing {target.TopFiles.Count} largest files found in {target.FolderPath}";
            InspectorModalOverlay.Visibility = Visibility.Visible;
        }
    }

    private void CloseInspector_Click(object sender, RoutedEventArgs e)
    {
        InspectorModalOverlay.Visibility = Visibility.Collapsed;
    }

    private void ExportAuditReport_Click(object sender, RoutedEventArgs e)
    {
        var summary = new CleanSummary
        {
            TotalFreedBytes = _sessionTotalFreed,
            TotalFilesDeleted = 0,
            TotalFilesSkipped = 0
        };

        var report = CleanerService.GenerateAuditReport(_targets, summary, SafeModeCheckBox.IsChecked == true);
        var desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        var filePath = Path.Combine(desktopPath, $"Deltempo_Audit_{DateTime.Now:yyyyMMdd_HHmmss}.txt");

        // The Desktop is writable by same-session medium-integrity processes and the
        // filename is predictable to the second. Refuse to write through any planted
        // junction/symlink component instead of truncating its target elevated.
        if (WinTempCleaner.Core.Safety.PathSecurity.HasReparsePointComponent(filePath))
        {
            AppDialog.Show(
                "Refusing to export the audit report: the export path or its Desktop folder is a symbolic link or junction.",
                "Export Refused", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            File.WriteAllText(filePath, report);
            AddLog($"Audit report saved to: {filePath}", LogLevel.Success);
            AppDialog.Show($"Audit report exported successfully to your Desktop:\n\n{filePath}",
                "Audit Report Exported",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            AppDialog.Show($"Unable to export report: {ex.Message}", "Export Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RecalculateTotals()
    {
        // Presentation math lives in CleaningPipelineViewModel (unit-tested, MVVM phase 1).
        var summary = CleaningPipelineViewModel.ComputeSelectionSummary(_targets);
        HeroSizeText.Text = summary.HeroSizeText;
        CleanButtonText.Text = $"{LocalizationService.Get("CleanSelected")} ({TargetFolderInfo.FormatBytes(summary.SelectedBytes)})";
        HeroSubtext.Text = summary.HeroSubtext;
    }

    private void SetControlsEnabled(bool enabled)
    {
        if (HeroScanBtn != null) HeroScanBtn.IsEnabled = enabled;
        if (CleanButton != null) CleanButton.IsEnabled = enabled;
        if (HeroOneClickDeepCleanBtn != null) HeroOneClickDeepCleanBtn.IsEnabled = enabled;
        if (FooterOneClickBtn != null) FooterOneClickBtn.IsEnabled = enabled;
    }

    private void ToggleLogBtn_Click(object sender, RoutedEventArgs e)
    {
        if (LogDrawerBorder.Visibility == Visibility.Visible)
        {
            ShellMotion.CloseOverlay(LogDrawerBorder);
            BottomActionDockBorder.CornerRadius = new CornerRadius(0, 0, 19, 19);
            ToggleLogText.Text = "Activity Log";
            ToggleLogIcon.Text = "\uE756";
            if (_logs.Count > 0) LogNotificationBadge.Visibility = Visibility.Visible;
        }
        else
        {
            ShellMotion.OpenOverlay(LogDrawerBorder);
            BottomActionDockBorder.CornerRadius = new CornerRadius(0, 0, 0, 0);
            LogDrawerBorder.CornerRadius = new CornerRadius(0, 0, 19, 19);
            ToggleLogText.Text = "Hide Log";
            ToggleLogIcon.Text = "\uE70D";
            LogNotificationBadge.Visibility = Visibility.Collapsed;
            LogScrollViewer.ScrollToEnd();
        }
    }
}
