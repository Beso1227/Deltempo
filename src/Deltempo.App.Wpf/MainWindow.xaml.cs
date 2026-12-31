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
using Microsoft.Win32;
using WinTempCleaner.Core.Abstractions;
using WinTempCleaner.Core.Diagnostics;
using WinTempCleaner.Models;
using WinTempCleaner.Services;
using WinTempCleaner.Services.Providers.CacheResolvers;

namespace WinTempCleaner;

public partial class MainWindow : Window
{
    private readonly CleanerService _cleanerService = new();
    private readonly ObservableCollection<TargetFolderInfo> _targets = new();
    private readonly ObservableCollection<LogEntry> _logs = new();
    private readonly ObservableCollection<JunkFileItem> _inspectedFiles = new();
    private readonly ObservableCollection<LargeFileInfo> _largeFiles = new();
    private readonly ICollectionView _targetsCollectionView;
    private string _currentFilterTag = "ALL";
    private string _currentSearchText = string.Empty;
    private CancellationTokenSource? _cts;
    private bool _isBusy;
    private bool _closePromptInProgress;
    private bool _closePromptBypass;
    private bool _isAdmin;
    private long _sessionTotalFreed;
    private CleanSummary? _lastSummary;
    private uint _restoreMsgId;
    private bool _isLoaded;

    // ─── Global hotkey engine ─────────────────────────────────────────────
    private int _hotkeyIdAtom = HOTKEY_ID_MEMORY_BOOST;
    private bool _isHotkeyRegistered;
    private bool _isExiting;

    public MainWindow()
    {
        InitializeComponent();

        ShellMotion.AttachMicroInteractions(
            HeroScanBtn, HeroOneClickDeepCleanBtn, HeroAiCleanBtn, HeroGameBoostBtn,
            SettingsAppDataReportBtn,
            HeroWinUtilBtn, FooterOneClickBtn, CleanButton, AskAiSelectedLargeFilesBtn,
            ToolCleanerBtn, ToolLargeFilesBtn, ToolStartupBtn, ToolProcessesBtn,
            ToolMemoryBtn, ToolSystemRepairBtn, ToolAppUninstallBtn, ToolForceDeleteBtn);

        // Read-only UI breadcrumbs: which control the user touched and which key they
        // pressed. Values are never logged, only names and key identities.
        AddHandler(PreviewMouseDownEvent, new MouseButtonEventHandler((_, e) =>
        {
            if (e.OriginalSource is FrameworkElement element)
                LiveDiagnostics.Event("ui", "mouse", new { name = element.Name, type = element.GetType().Name });
        }), handledEventsToo: true);
        AddHandler(PreviewKeyDownEvent, new KeyEventHandler((_, e) =>
        {
            if (e.OriginalSource is FrameworkElement element)
                LiveDiagnostics.Event("ui", "key", new { name = element.Name, key = e.Key.ToString() });
        }), handledEventsToo: true);

        // MemoryCloseToTray was previously a checkbox that did nothing: there was no
        // Closing handler at all, so closing the window always quit. WPF honours
        // Closing.Cancel, so the tray Exit path has to clear this flag first or the
        // app would refuse to close once close-to-tray is enabled.
        Closing += MainWindow_Closing;

        InitializeMemoryViewModel();
        SystemRepairModalOverlay.LogRequested += AddLog;
        SystemRepairModalOverlay.Closed += () => SwitchWorkspaceView(WorkspaceView.Cleaner);
        MemoryModalOverlay.LogRequested += AddLog;
        MemoryModalOverlay.TelemetryRefreshRequested += UpdateMemoryTelemetry;
        MemoryModalOverlay.Closed += () => SwitchWorkspaceView(WorkspaceView.Cleaner);
        AppUninstallModalOverlay.LogRequested += AddLog;
        AppUninstallModalOverlay.Closed += () => SwitchWorkspaceView(WorkspaceView.Cleaner);
        LockedFilesModalOverlay.LogRequested += AddLog;
        AppDataFootprintModalOverlay.LogRequested += AddLog;
        AppDataFootprintModalOverlay.Closed += () => SwitchWorkspaceView(WorkspaceView.Cleaner);
        ForceDeleteModalOverlay.LogRequested += AddLog;
        ForceDeleteModalOverlay.Closed += () => SwitchWorkspaceView(WorkspaceView.Cleaner);
        DrivesModalOverlay.LogRequested += AddLog;
        DrivesModalOverlay.Closed += () => SwitchWorkspaceView(WorkspaceView.Cleaner);
        AiCleanModalOverlay.LogRequested += AddLog;
        AiCleanModalOverlay.Closed += () => SwitchWorkspaceView(WorkspaceView.Cleaner);
        AiCleanModalOverlay.ExternalBusyPredicate = () => _isBusy;

        // Keep the most recently opened overlay painted on top, regardless of the order the
        // overlays are declared in the XAML. Without this, a modal declared late (Force Delete)
        // stays above every earlier sibling and swallows the next tab the user clicks.
        foreach (var overlay in WorkspaceOverlays()) KeepNewestOverlayOnTop(overlay);
        foreach (var overlay in new FrameworkElement?[]
                 {
                     SettingsModalOverlay, ConfirmModalOverlay, CelebrationModalOverlay,
                     InspectorModalOverlay, AboutModalOverlay, UpdateModalOverlay, LockedFilesModalOverlay,
                      AppDataFootprintModalOverlay, DrivesModalOverlay, AiCleanModalOverlay
                 })
        {
            KeepNewestOverlayOnTop(overlay);
        }

        _targetsCollectionView = CollectionViewSource.GetDefaultView(_targets);
        _targetsCollectionView.Filter = FilterTargetPredicate;

        TargetCardsItemsControl.ItemsSource = _targetsCollectionView;
        LogItemsControl.ItemsSource = _logs;
        InspectorItemsControl.ItemsSource = _inspectedFiles;
        LargeFilesItemsControl.ItemsSource = _largeFiles;

        Loaded += MainWindow_Loaded;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ChangeWindowMessageFilter(uint message, uint dwFlag);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("shell32.dll", CharSet = CharSet.Auto)]
    private static extern uint ExtractIconEx(string szFileName, int nIconIndex, IntPtr[]? phiconLarge, IntPtr[]? phiconSmall, uint nIcons);

    private const uint MSGFLT_ADD = 1;
    private const uint WM_SETICON = 0x0080;
    private const int WM_HOTKEY = 0x0312;
    private const int MOD_CONTROL = 0x0002;
    private const int MOD_SHIFT = 0x0004;
    private const int MOD_NOREPEAT = 0x4000;
    private const int HOTKEY_ID_MEMORY_BOOST = 1;
    private const int VK_M = 0x4D;
    private const IntPtr ICON_SMALL = 0;
    private const IntPtr ICON_BIG = (IntPtr)1;

    private const int SM_CXSMICON = 49;
    private const int SM_CYSMICON = 50;
    private const int SM_CXICON = 11;
    private const int SM_CYICON = 12;

    private const int WM_NCHITTEST = 0x0084;
    private const int HTLEFT = 10;
    private const int HTRIGHT = 11;
    private const int HTTOP = 12;
    private const int HTTOPLEFT = 13;
    private const int HTTOPRIGHT = 14;
    private const int HTBOTTOM = 15;
    private const int HTBOTTOMLEFT = 16;
    private const int HTBOTTOMRIGHT = 17;

    private System.Drawing.Icon? _nativeIconSmall;
    private System.Drawing.Icon? _nativeIconBig;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (PresentationSource.FromVisual(this) is HwndSource source)
        {
            SetupNativeWindowIcons(source.Handle);

            // Apply native Windows 11 immersive dark mode and round corner hints
            DwmBackdropService.ApplyDarkMode(source.Handle, isDarkMode: true);
            DwmBackdropService.ApplyWindowCorners(source.Handle, DwmBackdropService.DWMWCP_ROUND);

            _restoreMsgId = SingleInstanceManager.RegisterWindowMessage(SingleInstanceManager.ShowWindowMessageName);
            if (_restoreMsgId != 0)
            {
                try
                {
                    ChangeWindowMessageFilter(_restoreMsgId, MSGFLT_ADD);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Trace.WriteLine($"[Deltempo] Suppressed exception: {ex.Message}");
                }
            }
            source.AddHook(WndProcInstanceHook);

            // Honour the stored MemoryGlobalHotkey setting. It shipped as "CTRL+SHIFT+M"
            // but was never read - the combination was hardcoded right here.
            uint hotkeyModifiers, hotkeyVirtualKey;
            if (!SettingsService.Current.MemoryCompactMode
                && HotkeyParser.TryParse(SettingsService.Current.MemoryGlobalHotkey, out hotkeyModifiers, out hotkeyVirtualKey))
            {
                try
                {
                    var hwnd = source.Handle;
                    if (RegisterHotKey(hwnd, _hotkeyIdAtom, hotkeyModifiers, hotkeyVirtualKey))
                    {
                        _isHotkeyRegistered = true;
                    }
                    else
                    {
                        System.Diagnostics.Trace.WriteLine($"[Deltempo] Global hotkey '{SettingsService.Current.MemoryGlobalHotkey}' registration failed: {Marshal.GetLastWin32Error()}");
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Trace.WriteLine($"[Deltempo] Global hotkey registration suppressed: {ex.Message}");
                }
            }
        }
    }

    private void SetupNativeWindowIcons(IntPtr hWnd)
    {
        try
        {
            var iconUri = new Uri("pack://application:,,,/app.ico", UriKind.Absolute);
            Icon = BitmapFrame.Create(iconUri);

            int smallWidth = GetSystemMetrics(SM_CXSMICON);
            int smallHeight = GetSystemMetrics(SM_CYSMICON);
            int bigWidth = GetSystemMetrics(SM_CXICON);
            int bigHeight = GetSystemMetrics(SM_CYICON);

            if (smallWidth <= 0) smallWidth = 16;
            if (smallHeight <= 0) smallHeight = 16;
            if (bigWidth <= 0) bigWidth = 32;
            if (bigHeight <= 0) bigHeight = 32;

            bool iconsApplied = false;

            var resInfo = System.Windows.Application.GetResourceStream(iconUri);
            if (resInfo != null)
            {
                using (var resStream = resInfo.Stream)
                using (var ms = new MemoryStream())
                {
                    resStream.CopyTo(ms);

                    ms.Seek(0, SeekOrigin.Begin);
                    _nativeIconSmall = new System.Drawing.Icon(ms, new System.Drawing.Size(smallWidth, smallHeight));

                    ms.Seek(0, SeekOrigin.Begin);
                    _nativeIconBig = new System.Drawing.Icon(ms, new System.Drawing.Size(bigWidth, bigHeight));

                    if (_nativeIconSmall.Handle != IntPtr.Zero && _nativeIconBig.Handle != IntPtr.Zero)
                    {
                        SendMessage(hWnd, WM_SETICON, ICON_SMALL, _nativeIconSmall.Handle);
                        SendMessage(hWnd, WM_SETICON, ICON_BIG, _nativeIconBig.Handle);
                        iconsApplied = true;
                    }
                }
            }

            if (!iconsApplied)
            {
                string exePath = Environment.ProcessPath ?? "";
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
                {
                    exePath = Path.Combine(AppContext.BaseDirectory, "Deltempo.exe");
                }

                if (File.Exists(exePath))
                {
                    var largeIcons = new IntPtr[1];
                    var smallIcons = new IntPtr[1];
                    uint count = ExtractIconEx(exePath, 0, largeIcons, smallIcons, 1);
                    if (count > 0)
                    {
                        if (smallIcons[0] != IntPtr.Zero)
                        {
                            SendMessage(hWnd, WM_SETICON, ICON_SMALL, smallIcons[0]);
                        }
                        if (largeIcons[0] != IntPtr.Zero)
                        {
                            SendMessage(hWnd, WM_SETICON, ICON_BIG, largeIcons[0]);
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"[Deltempo] Failed to set native window icons: {ex.Message}");
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        try
        {
            if (_isHotkeyRegistered && PresentationSource.FromVisual(this) is HwndSource source)
            {
                UnregisterHotKey(source.Handle, _hotkeyIdAtom);
                _isHotkeyRegistered = false;
            }
            _nativeIconSmall?.Dispose();
            _nativeIconBig?.Dispose();
        }
        catch
        {
        }
        base.OnClosed(e);
    }

    private IntPtr WndProcInstanceHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_restoreMsgId != 0 && msg == _restoreMsgId)
        {
            Dispatcher.Invoke(() =>
            {
                Show();
                Visibility = Visibility.Visible;
                if (WindowState == WindowState.Minimized)
                {
                    WindowState = WindowState.Normal;
                }
                Activate();
                Topmost = true;
                Topmost = false;
                Focus();
            });
            handled = true;
        }
        else if (msg == WM_HOTKEY && wParam.ToInt32() == _hotkeyIdAtom)
        {
            // Invoke(Action) returns at the first await and discards the lambda's Task, so
            // anything thrown by the optimize step was swallowed by the finalizer as an
            // UnobservedTaskException. Catch it and put it in the log where the user can
            // see that the hotkey did something other than what they asked.
            _ = Dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    var res = await MemoryOptimizerService.OptimizeRamAsync();
                    UpdateMemoryTelemetry();
                    AddLog($"[Hotkey Ctrl+Shift+M] Instant RAM optimization complete: {res.SucceededTargetCount}/{res.RequestedTargetCount} targets confirmed in {res.ExecutionTimeMs}ms. Available RAM moved {res.FormattedMeasuredDelta}; purged cache is re-read from disk on demand.", LogLevel.Success);
                }
                catch (Exception ex)
                {
                    AddLog($"[Hotkey Ctrl+Shift+M] RAM optimization failed: {ex.Message}", LogLevel.Error);
                }
            });
            handled = true;
        }
        else if (_isLoaded && msg == WM_NCHITTEST && WindowState == WindowState.Normal)
        {
            try
            {
                int x = (short)(lParam.ToInt32() & 0xFFFF);
                int y = (short)((lParam.ToInt32() >> 16) & 0xFFFF);
                Point pt = PointFromScreen(new Point(x, y));

                int border = 8;
                bool left = pt.X <= border;
                bool right = pt.X >= ActualWidth - border;
                bool top = pt.Y <= border;
                bool bottom = pt.Y >= ActualHeight - border;

                if (top && left) { handled = true; return (IntPtr)HTTOPLEFT; }
                if (top && right) { handled = true; return (IntPtr)HTTOPRIGHT; }
                if (bottom && left) { handled = true; return (IntPtr)HTBOTTOMLEFT; }
                if (bottom && right) { handled = true; return (IntPtr)HTBOTTOMRIGHT; }
                if (left) { handled = true; return (IntPtr)HTLEFT; }
                if (right) { handled = true; return (IntPtr)HTRIGHT; }
                if (top) { handled = true; return (IntPtr)HTTOP; }
                if (bottom) { handled = true; return (IntPtr)HTBOTTOM; }
            }
            catch
            {
            }
        }
        return IntPtr.Zero;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = true;

        ThemeService.SetMode(SettingsService.Current.ThemeMode);
        ThemeToggleIcon.Text = ThemeService.IsDarkMode ? "\uE708" : "\uE706";
        OnlineFileIntelligenceService.ApplyRetention(SettingsService.Current.AiCacheRetention);
        SystemEvents.UserPreferenceChanged += (_, args) =>
        {
            if (ThemeService.Mode != AppThemeMode.System) return;
            if (args.Category != UserPreferenceCategory.General &&
                args.Category != UserPreferenceCategory.VisualStyle) return;
            Dispatcher.Invoke(() =>
            {
                ThemeService.RefreshSystemTheme();
                ThemeToggleIcon.Text = ThemeService.IsDarkMode ? "\uE708" : "\uE706";
            });
        };

        try
        {
            var workArea = SystemParameters.WorkArea;
            if (workArea.Width > 0 && workArea.Height > 0)
            {
                // Under PerMonitorV2 the work area is in DIPs, so on a 150% laptop a 1360 DIP
                // window is 2040 physical pixels — wider than the screen. Clamp both the size AND
                // the minimums: a MinWidth that exceeds the work area would otherwise force the
                // window partly offscreen no matter how small the requested size is.
                const double margin = 32;

                double maxWidth = workArea.Width - margin;
                double maxHeight = workArea.Height - margin;

                if (MinWidth > maxWidth) MinWidth = Math.Max(720, maxWidth);
                if (MinHeight > maxHeight) MinHeight = Math.Max(520, maxHeight);

                if (Width > maxWidth) Width = Math.Max(MinWidth, maxWidth);
                if (Height > maxHeight) Height = Math.Max(MinHeight, maxHeight);
            }
        }
        catch { }

        CheckAdminPrivileges();
        UpdateDriveTelemetry();
        UpdateMemoryTelemetry();
        InitializeTargets();
        ApplyLocalization();

        // Initialize Tray and Auto-Pilot Guardian. MemoryShowInTray was previously
        // persisted and shown in Settings but never consulted - the icon was always
        // created. Close-to-tray additionally degrades to a real close when the tray
        // is off, because there would be no icon to restore from.
        if (SettingsService.Current.MemoryShowInTray)
        {
            TrayService.Initialize(
            this,
            () => Dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    await CleanSafeFromTrayAsync();
                }
                catch (Exception ex)
                {
                    AddLog($"[Tray] Clean & Optimize failed: {ex.Message}", LogLevel.Error);
                }
            }),
            () => Dispatcher.Invoke(() => OpenSettingsModal()),
            () => Dispatcher.Invoke(async () =>
            {
                var res = await MemoryOptimizerService.OptimizeRamAsync();
                UpdateMemoryTelemetry();
                AddLog($"[RAM Engine] {res.SucceededTargetCount}/{res.RequestedTargetCount} targets confirmed across {res.ProcessesOptimized} tasks in {res.ExecutionTimeMs}ms. Available RAM moved {res.FormattedMeasuredDelta}.", LogLevel.Success);
                return res;
            }),
            () => Dispatcher.Invoke(async () =>
            {
                var res = await MemoryOptimizerService.OptimizeRamAsync(new[] { MemoryTargetType.StandbyList, MemoryTargetType.StandbyListLowPriority });
                UpdateMemoryTelemetry();
                AddLog($"[RAM Engine] Standby purge: {res.SucceededTargetCount}/{res.RequestedTargetCount} zones confirmed in {res.ExecutionTimeMs}ms. Discarded cached pages are re-read from disk on next file open.", LogLevel.Success);
                return res;
            }),
            () => Dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    await CheckForUpdatesInternalAsync(silent: false);
                }
                catch (Exception ex)
                {
                    AddLog($"[Tray] Update check failed: {ex.Message}", LogLevel.Error);
                }
            }),
            ExitApplication);
        }

        AutoCleanService.Start();
        SettingsAboutVersion.Text = BuildInfo.VersionWithPatchDisplay;
        SettingsAboutVersion.ToolTip = $"Commit: {BuildInfo.CommitSha}\nBuilt: {BuildInfo.BuildDateUtc:yyyy-MM-dd HH:mm} UTC";
        LoadSettingsIntoUI();

        if (SettingsService.Current.CheckUpdatesOnStartup)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(2500);
                    await CheckForUpdatesInternalAsync(silent: true);
                }
                catch (Exception ex)
                {
                    // Fire-and-forget: without this the exception died in the finalizer.
                    Debug.WriteLine($"[Deltempo] Startup update check failed: {ex.Message}");
                }
            });
        }

        await RunScanAllAsync();

        // Load orphaned app leftovers and dynamic rulepacks asynchronously after initial scan completes
        try
        {
            var orphans = await CleanerService.LoadOrphanedTargetsAsync(_cts?.Token ?? default);
            foreach (var o in orphans)
            {
                _targets.Add(o);
            }

            // Store/MSIX orphans are invisible to the exe-name matcher above, because a
            // package data folder is named "Publisher.App_hash". Unchecked by default.
            var storeOrphans = await CleanerService.LoadStoreOrphanTargetsAsync(_cts?.Token ?? default);
            foreach (var s in storeOrphans)
            {
                if (!_targets.Any(t => t.Id == s.Id))
                {
                    _targets.Add(s);
                }
            }

            // Zero orphans means nothing when the AppModel repository could not be read.
            if (CleanerService.StoreOrphanDetectionStatus == StoreAppOrphanDetectionStatus.EvidenceUnavailable)
            {
                AddLog(StoreAppOrphanResolver.EvidenceUnavailableMessage, LogLevel.Warning);
            }

            var dynamicRules = await CleanerService.LoadDynamicRulepackTargetsAsync(_cts?.Token ?? default);
            foreach (var r in dynamicRules)
            {
                if (!_targets.Any(t => t.Id == r.Id))
                {
                    _targets.Add(r);
                }
            }

            RecalculateTotals();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"[Deltempo] Suppressed exception: {ex.Message}");
        }
    }

    private void LoadSettingsIntoUI()
    {
        SuppressSettingsLoad = true;
        try
        {
            // General & Audio
            SettingsAutoPilotCheckBox.IsChecked = SettingsService.Current.EnableAutoPilot;
            SettingsTrayCheckBox.IsChecked = SettingsService.Current.MinimizeToTray;
            SettingsNotifyCheckBox.IsChecked = SettingsService.Current.AutoCleanNotify;
            if (SettingsAutoCleanPreviewCheckBox != null)
            {
                SettingsAutoCleanPreviewCheckBox.IsChecked = SettingsService.Current.AutoCleanPreviewFirstRun;
                SettingsAutoCleanPerRunTextBox.Text = SettingsService.Current.AutoCleanMaxBytesPerRun > 0 ? TargetFolderInfo.FormatBytes(SettingsService.Current.AutoCleanMaxBytesPerRun) : string.Empty;
                SettingsAutoCleanPerWeekTextBox.Text = SettingsService.Current.AutoCleanMaxBytesPerWeek > 0 ? TargetFolderInfo.FormatBytes(SettingsService.Current.AutoCleanMaxBytesPerWeek) : string.Empty;
                SettingsAutoCleanAskAboveTextBox.Text = SettingsService.Current.AutoCleanAskAboveBytes > 0 ? TargetFolderInfo.FormatBytes(SettingsService.Current.AutoCleanAskAboveBytes) : string.Empty;
            }
            SettingsSoundCheckBox.IsChecked = SettingsService.Current.SoundEnabled;
            SettingsDiagnosticLoggingCheckBox.IsChecked = SettingsService.Current.DiagnosticLoggingEnabled;
            RefreshMcpSettingsStatus();
            RefreshUndoVaultSettingsStatus();

            // The runtime switch the cues actually read. It used to be written only by the
            // header toggle, at its default true otherwise, so a muted app came back loud and
            // the checkbox agreed with the setting while the audio did not.
            SoundService.IsSoundEnabled = SettingsService.Current.SoundEnabled;
            if (SettingsShellContextMenuCheckBox != null)
            {
                SettingsShellContextMenuCheckBox.IsChecked = SettingsService.Current.EnableShellContextMenu || ShellExtensionService.IsRegistered();
            }
            if (SettingsWeeklyTaskCheckBox != null)
            {
                SettingsWeeklyTaskCheckBox.IsChecked = SettingsService.Current.EnableWeeklyScheduledTask || TaskSchedulerService.IsTaskScheduled();
            }

            // Safety & Disk
            SettingsRecycleBinCheckBox.IsChecked = SettingsService.Current.SendToRecycleBin;
            SettingsLowDiskAlertCheckBox.IsChecked = SettingsService.Current.LowDiskAlertEnabled;
            if (SettingsAggressivePruneCheckBox != null)
            {
                SettingsAggressivePruneCheckBox.IsChecked = SettingsService.Current.AggressiveEmptyFolderPrune;
            }

            if (SettingsExcludedPathsListBox != null)
            {
                SettingsExcludedPathsListBox.ItemsSource = new ObservableCollection<string>(SettingsService.Current.CustomPathExclusions);
            }
            if (SettingsExcludedExtensionsListBox != null)
            {
                SettingsExcludedExtensionsListBox.ItemsSource = new ObservableCollection<string>(SettingsService.Current.CustomExtensionExclusions);
            }

            foreach (ComboBoxItem candidate in SettingsDiskThresholdComboBox.Items)
            {
                if (candidate.Tag is string dtag && int.TryParse(dtag, out int dval) && dval == SettingsService.Current.LowDiskAlertThresholdGb)
                {
                    SettingsDiskThresholdComboBox.SelectedItem = candidate;
                    break;
                }
            }

            // AutoPilot Idle Cleaning
            if (SettingsIdleCleanCheckBox != null)
            {
                SettingsIdleCleanCheckBox.IsChecked = SettingsService.Current.AutoCleanOnIdle;
            }
            if (SettingsIdleMinutesComboBox != null)
            {
                foreach (ComboBoxItem candidate in SettingsIdleMinutesComboBox.Items)
                {
                    if (candidate.Tag is string itag && int.TryParse(itag, out int ival) && ival == SettingsService.Current.AutoCleanIdleMinutes)
                    {
                        SettingsIdleMinutesComboBox.SelectedItem = candidate;
                        break;
                    }
                }
            }

            // Updates & Release Engine
            SettingsCheckUpdatesCheckBox.IsChecked = SettingsService.Current.CheckUpdatesOnStartup;
            SettingsAutoDownloadCheckBox.IsChecked = SettingsService.Current.AutoDownloadUpdates;
            SettingsVersionText.Text = BuildInfo.VersionWithPatchDisplay;
            ManualCheckStatusText.Text = $"Official Release: {BuildInfo.VersionWithPatchDisplay}";
            SettingsLastCheckedText.Text = string.IsNullOrEmpty(SettingsService.Current.LastUpdateCheckTimestamp)
                ? "Last checked: Never"
                : $"Last checked: {SettingsService.Current.LastUpdateCheckTimestamp}";

            foreach (ComboBoxItem uc in SettingsUpdateChannelComboBox.Items)
            {
                if (uc.Tag is string uct && string.Equals(uct, SettingsService.Current.UpdateChannel, StringComparison.OrdinalIgnoreCase))
                {
                    SettingsUpdateChannelComboBox.SelectedItem = uc;
                    break;
                }
            }

            foreach (ComboBoxItem uf in SettingsUpdateFrequencyComboBox.Items)
            {
                if (uf.Tag is string uft && int.TryParse(uft, out int ufval) && ufval == SettingsService.Current.UpdateCheckFrequencyDays)
                {
                    SettingsUpdateFrequencyComboBox.SelectedItem = uf;
                    break;
                }
            }

            // Find matching interval combo box item (no loop needed — just pick by tag)
            ComboBoxItem? foundInterval = null;
            foreach (ComboBoxItem candidate in SettingsIntervalComboBox.Items)
            {
                if (candidate.Tag is string itag && int.TryParse(itag, out int ival) && ival == SettingsService.Current.AutoCleanIntervalHours)
                {
                    foundInterval = candidate;
                    break;
                }
            }
            SettingsIntervalComboBox.SelectedItem = foundInterval;

            foreach (ComboBoxItem theme in SettingsThemeModeComboBox.Items)
            {
                if (theme.Tag is string themeTag && string.Equals(
                        themeTag, SettingsService.Current.ThemeMode.ToString(), StringComparison.OrdinalIgnoreCase))
                {
                    SettingsThemeModeComboBox.SelectedItem = theme;
                    break;
                }
            }

            // Memory Optimizer settings
            MemoryAutoOptCheckBox.IsChecked = SettingsService.Current.MemoryAutoOptimizeEnabled;
            MemoryShowInTrayCheckBox.IsChecked = SettingsService.Current.MemoryShowInTray;
            MemoryAlwaysOnTopCheckBox.IsChecked = SettingsService.Current.MemoryAlwaysOnTop;
            MemoryCompactModeCheckBox.IsChecked = SettingsService.Current.MemoryCompactMode;
            MemoryTrimExclusionsTextBox.Text = string.Join(", ", SettingsService.Current.TrimExcludedProcessNames);
            MemoryCloseToTrayCheckBox.IsChecked = SettingsService.Current.MemoryCloseToTray;
            MemoryShowNotifyCheckBox.IsChecked = SettingsService.Current.MemoryShowNotifications;

            foreach (ComboBoxItem mi in MemoryAutoOptIntervalComboBox.Items)
            {
                if (mi.Tag is string mt && int.TryParse(mt, out int mh) && mh == SettingsService.Current.MemoryAutoOptimizeIntervalHours)
                {
                    MemoryAutoOptIntervalComboBox.SelectedItem = mi;
                    break;
                }
            }

            foreach (ComboBoxItem mt in MemoryThresholdComboBox.Items)
            {
                if (mt.Tag is string ttt && int.TryParse(ttt, out int tv) && tv == SettingsService.Current.MemoryAutoOptimizeFreeRamThresholdPercent)
                {
                    MemoryThresholdComboBox.SelectedItem = mt;
                    break;
                }
            }

            // AI & Online Intelligence
            LoadAiSettingsIntoUi();

            ApplyMemorySettingsToWindow();
        }
        finally
        {
            SuppressSettingsLoad = false;
        }
    }


    private void CheckAdminPrivileges()
    {
        _isAdmin = ElevationService.IsRunAsAdmin();
        if (_isAdmin)
        {
            AdminBadgeText.Text = LocalizationService.Get("AdminLabel") ?? "Elevated";
            AdminBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "AdminBadgeTextBrush");
            AdminBadgeIcon.Text = "\uE73E";
            AdminBadgeIcon.SetResourceReference(TextBlock.ForegroundProperty, "AdminBadgeTextBrush");
            AdminBadgeBorder.SetResourceReference(Border.BackgroundProperty, "AdminBadgeBgBrush");
            AdminBadgeBorder.SetResourceReference(Border.BorderBrushProperty, "AdminBadgeBorderBrush");
            AdminElevationButton.ToolTip = "Administrator privileges are active. Full system cleanup and optimization enabled.";
            AddLog("Running with Administrator privileges (Full access to all system locations)", LogLevel.Success);
        }
        else
        {
            AdminBadgeText.Text = "Standard User";
            AdminBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "WarningBadgeTextBrush");
            AdminBadgeIcon.Text = "\uE7EF";
            AdminBadgeIcon.SetResourceReference(TextBlock.ForegroundProperty, "WarningBadgeTextBrush");
            AdminBadgeBorder.SetResourceReference(Border.BackgroundProperty, "WarningBadgeBgBrush");
            AdminBadgeBorder.SetResourceReference(Border.BorderBrushProperty, "WarningBadgeBorderBrush");
            AdminElevationButton.ToolTip = "Running as Standard User. Click to relaunch as Administrator for full system access.";
            AddLog("Running as Standard User. Windows system caches require Administrator rights.", LogLevel.Warning);
        }
    }

    private void AdminElevationButton_Click(object sender, RoutedEventArgs e)
    {
        if (!ElevationService.IsRunAsAdmin())
        {
            var result = MessageBox.Show(
                "Relaunch Deltempo with Administrator privileges?\n\nThis grants access to clean Windows Update cache, System Temp, Prefetch, and Driver packages.",
                "Elevate to Administrator",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                ElevationService.RestartAsAdmin();
            }
        }
    }

    private int _driveTelemetrySequence;

    private async void UpdateDriveTelemetry(long additionalFreedBytes = 0)
    {
        int sequence = Interlocked.Increment(ref _driveTelemetrySequence);

        // WMI/SMART queries are tens to hundreds of milliseconds each. Running them on
        // the UI handler made first paint and every post-clean refresh stutter.
        var snapshot = await Task.Run(() =>
        {
            var telemetry = DriveTelemetryService.GetSystemDriveTelemetry();
            string tooltip;
            string colorKey = "TextMutedBrush";
            try
            {
                var drives = DriveHealthService.GetAllDriveHealth();
                var worst = DriveHealthInfo.Worst(drives);
                tooltip = drives.Count switch
                {
                    0 => "No storage devices were found.",
                    1 => $"{drives[0].DisplayName}: {drives[0].HealthStatus}",
                    _ => worst is null
                        ? $"{drives.Count} storage devices connected. Windows reported no health verdict."
                        : $"{drives.Count} storage devices connected. Worst: {worst.DisplayName} - {worst.HealthStatus}"
                };
                colorKey = worst?.HealthScore switch
                {
                    null => "TextMutedBrush",
                    >= 90 => "SuccessAccentBrush",
                    >= 70 => "AmberWarningBrush",
                    _ => "RoseErrorBrush"
                };
            }
            catch
            {
                tooltip = "Drive health information is unavailable.";
            }
            return (telemetry, tooltip, colorKey);
        });

        if (sequence != _driveTelemetrySequence) return;

        _ = Dispatcher.BeginInvoke(() =>
        {
            var (telemetry, tooltip, colorKey) = snapshot;
            string osLabel = LocalizationService.Get("DriveOsLabel");
            DriveTelemetryLabel.Text = osLabel.Contains("C:")
                ? osLabel.Replace("C:", telemetry.DriveLetter.TrimEnd('\\'))
                : $"{osLabel} ({telemetry.DriveLetter})";

            if (!telemetry.MeasurementSucceeded)
            {
                DriveTelemetryPercentage.Text = "Unavailable";
                DriveTelemetryDetails.Text = "Windows did not report drive space";
                DriveUsageBar.Value = 0;
            }
            else
            {
                DriveTelemetryPercentage.Text = $"{telemetry.FreePercentage:F1}% {LocalizationService.Get("DriveFree")}";
                DriveTelemetryDetails.Text = $"{telemetry.FormattedFree} {LocalizationService.Get("DriveOf")} {telemetry.FormattedTotal}";
                DriveUsageBar.Value = telemetry.UsedPercentage;
            }

            DrivesHealthBtnText.Text = LocalizationService.Get("DrivesHealth");
            DrivesHealthBtn.ToolTip = tooltip;
            if (TryFindResource(colorKey) is Brush healthBrush)
                DrivesHealthBtnIcon.Foreground = healthBrush;

            if (additionalFreedBytes > 0)
            {
                _sessionTotalFreed += additionalFreedBytes;
                string freeText = telemetry.MeasurementSucceeded
                    ? $"{telemetry.FormattedFree} currently free"
                    : "drive space unavailable";
                HeroSubtext.Text = $"Reclaimed {TargetFolderInfo.FormatBytes(_sessionTotalFreed)} this session • {freeText}";
            }

            TrayService.CheckLowDiskSpaceAndNotify(telemetry);
        });
    }

    /// <summary>
    /// Opens the read-only all-drives health report. Nothing is written or deleted.
    /// </summary>
    private void DrivesHealthBtn_Click(object sender, RoutedEventArgs e)
    {
        SoundService.PlayClickSound();
        DrivesModalOverlay.Open(DriveReportMode.Health);
        RaiseOverlayToFront(DrivesModalOverlay);
    }

    /// <summary>
    /// Opens the drive report in speed-test mode. The test writes one temporary file
    /// per drive, reads it back with unbuffered I/O and deletes it - the button no
    /// longer reports a fabricated read number.
    /// </summary>
    private void DriveBenchmarkBtn_Click(object sender, RoutedEventArgs e)
    {
        SoundService.PlayClickSound();
        DrivesModalOverlay.Open(DriveReportMode.SpeedTest);
        RaiseOverlayToFront(DrivesModalOverlay);
    }

    /// <summary>
    /// Opens AI Clean: an agent-guided whole-partition cleanup. The scan is read-only and
    /// nothing is deleted until the user explicitly confirms the plan inside the modal.
    /// </summary>
    private void HeroAiCleanBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy || AiCleanModalOverlay.IsBusy) return;

        SoundService.PlayClickSound();
        AiCleanModalOverlay.Open();
        RaiseOverlayToFront(AiCleanModalOverlay);
        AddLog("Opened AI Clean (read-only scan; nothing is deleted without explicit confirmation)", LogLevel.Info);
    }

    private async void HeroGameBoostBtn_Click(object sender, RoutedEventArgs e)
    {
        SoundService.PlayClickSound();
        HeroGameBoostBtn.IsEnabled = false;

        bool targetState = !GameBoostService.IsBoostActive;
        HeroGameBoostBtnText.Text = targetState ? "Engaging..." : "Restoring...";

        try
        {
            var res = await GameBoostService.ToggleGameBoostAsync(targetState, CancellationToken.None);

            if (res.IsActive)
            {
                HeroGameBoostBtnText.Text = "Boost Active";
                HeroGameBoostIcon.Foreground = (Brush)FindResource("SuccessAccentBrush");
                HeroGameBoostBtn.ToolTip = "Game Boost Active: Ultimate Performance profile engaged, standby RAM purged, background tasks throttled. Click to disable.";
                AddLog($"[Game Boost] {res.Message}", LogLevel.Success);
                SoundService.PlaySuccessSound();
            }
            else
            {
                HeroGameBoostBtnText.Text = "Game Boost";
                HeroGameBoostIcon.Foreground = (Brush)FindResource("TextMutedBrush");
                HeroGameBoostBtn.ToolTip = "1-Click Game Boost: sets Windows to Ultimate Performance, flushes standby RAM & throttles background updaters";
                AddLog($"[Game Boost] {res.Message}", LogLevel.Info);
                SoundService.PlayClickSound();
            }

            UpdateDriveTelemetry();
        }
        catch (Exception ex)
        {
            AddLog($"[Game Boost Error] Failed to switch state: {ex.Message}", LogLevel.Warning);
            HeroGameBoostBtnText.Text = "Game Boost";
        }
        finally
        {
            HeroGameBoostBtn.IsEnabled = true;
        }
    }

    private void HeroWinUtilBtn_Click(object sender, RoutedEventArgs e)
    {
        SoundService.PlayClickSound();

        // Confirmation gate: this downloads and immediately executes a
        // third-party script with administrator rights (irm | iex). The user
        // must see the URL and the execution consequence before any launch.
        var confirm = System.Windows.MessageBox.Show(
            $"This downloads the Chris Titus Tech Windows Utility from {SystemRepairService.ChrisTitusWinUtilUrl} " +
            "and runs it immediately in an elevated PowerShell window.\n\n" +
            "The script is third-party, unpinned, and runs with administrator rights. Only continue if you trust its author.\n\nContinue?",
            "Run CTT WinUtil", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning);
        if (confirm != System.Windows.MessageBoxResult.Yes)
        {
            AddLog("[CTT WinUtil] Launch cancelled by user.", LogLevel.Info);
            return;
        }

        AddLog("[CTT WinUtil] Launching Chris Titus Tech Windows Utility in an elevated PowerShell session...", LogLevel.Info);
        AddLog($"[CTT WinUtil] Third-party tool by {SystemRepairService.ChrisTitusAuthor} - {SystemRepairService.ChrisTitusWinUtilUrl}", LogLevel.Info);
        bool launched = SystemRepairService.LaunchChrisTitusWinUtil(out string error);
        if (launched)
        {
            AddLog($"[CTT WinUtil] {SystemRepairService.ChrisTitusCreditLine}", LogLevel.Success);
        }
        else if (!string.IsNullOrEmpty(error))
        {
            AddLog($"[CTT WinUtil] {error}", LogLevel.Warning);
        }
    }

    /// <summary>
    /// Honours MemoryCloseToTray by hiding to the tray instead of quitting.
    /// </summary>
    /// <remarks>
    /// Two guards keep the app from becoming unquittable. <see cref="_isExiting"/> is set by
    /// <see cref="ExitApplication"/> so a real exit is never intercepted, and the tray must
    /// actually exist - if MemoryShowInTray is off there is no icon to restore from and no
    /// Exit menu, so closing has to quit for real.
    /// </remarks>
    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_isExiting)
        {
            return;
        }

        if (_closePromptBypass)
        {
            _closePromptBypass = false;
        }
        else if ((_isBusy || IsAiCleanBusy) && !_closePromptInProgress)
        {
            e.Cancel = true;
            _ = CloseWithBusyPromptAsync();
            return;
        }

        if (!SettingsService.Current.MemoryCloseToTray || !SettingsService.Current.MemoryShowInTray)
        {
            return;
        }

        e.Cancel = true;
        Hide();

        if (!TrayService.IsVisible)
        {
            // No icon was registered (tray failed to initialise); hiding would strand the app.
            e.Cancel = false;
        }
    }

    /// <summary>Real exit path: clears the close interception, then shuts down.</summary>
    private void ExitApplication()
    {
        _ = ExitApplicationAsync();
    }

    private async Task ExitApplicationAsync()
    {
        if (_isBusy || IsAiCleanBusy)
        {
            var res = MessageBox.Show("A cleanup operation is currently in progress. Do you really want to exit?",
                "Operation in Progress", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (res != MessageBoxResult.Yes) return;
            await WaitForAiCleanShutdownAsync();
        }

        _isExiting = true;
        TrayService.Dispose();
        Application.Current.Shutdown();
    }

    private async Task CloseWithBusyPromptAsync()
    {
        if (_closePromptInProgress) return;

        var res = MessageBox.Show("A cleanup operation is currently in progress. Do you really want to exit?",
            "Operation in Progress", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (res != MessageBoxResult.Yes) return;

        _closePromptInProgress = true;
        try
        {
            await WaitForAiCleanShutdownAsync();
        }
        finally
        {
            _closePromptInProgress = false;
        }

        // The user already confirmed exit; let the normal close-to-tray/exit handler run
        // without showing the busy prompt a second time.
        _closePromptBypass = true;
        Close();
    }

    private async Task WaitForAiCleanShutdownAsync()
    {
        if (AiCleanModalOverlay is null) return;

        await AiCleanModalOverlay.ShutdownAsync();
        if (AiCleanModalOverlay.Visibility == Visibility.Visible)
        {
            AiCleanModalOverlay.CloseModal();
        }
    }

    private void InitializeTargets()
    {
        _targets.Clear();
        var defaultTargets = CleanerService.GetDefaultTargets();
        foreach (var target in defaultTargets)
        {
            _targets.Add(target);
        }
    }

    internal void PopulateTargetsForScreenshots(IEnumerable<TargetFolderInfo> targets)
    {
        _targets.Clear();
        var materialized = targets as IList<TargetFolderInfo> ?? targets.ToList();
        foreach (var target in materialized)
        {
            _targets.Add(target);
        }
        HeroSizeText.Text = "14.8 GB";
        HeroSubtext.Text = $"14.8 GB Reclaimable across {materialized.Count} scopes • 0 Credentials Touched";
        UpdateDriveTelemetry();
        UpdateLayout();
    }

    /// <summary>
    /// Opens a modal by name for the offscreen capture harness. Modals are the highest-risk
    /// surface in a small window: several of them previously carried a fixed MaxHeight
    /// (Settings 680, Confirm 640, Inspector 520) that exceeded the 720x520 window floor, so
    /// their footer buttons were pushed off-screen and unreachable.
    /// </summary>
    internal void ShowModalForScreenshots(string modal)
    {
        switch (modal)
        {
            case "settings":
                LoadSettingsIntoUI();
                SettingsModalOverlay.Visibility = Visibility.Visible;
                ScheduleAiModelRefresh();
                break;
            case "about":
                AboutModalOverlay.Visibility = Visibility.Visible;
                break;
            case "celebration":
                CelebrationModalOverlay.Visibility = Visibility.Visible;
                break;
            default:
                throw new ArgumentException($"Unknown modal: {modal}", nameof(modal));
        }

        UpdateLayout();
    }

    /// <summary>Closes whatever <see cref="ShowModalForScreenshots"/> opened.</summary>
    internal void HideAllModalsForScreenshots()
    {
        StopAiModelAutoRefresh();
        SettingsModalOverlay.Visibility = Visibility.Collapsed;
        AboutModalOverlay.Visibility = Visibility.Collapsed;
        CelebrationModalOverlay.Visibility = Visibility.Collapsed;
        UpdateLayout();
    }

    /// <summary>
    /// Forces a theme for the offscreen capture harness. The semantic tokens this work
    /// introduced (danger/success/warning/info ramps) must be verified in BOTH themes:
    /// the light branch was previously missing EmeraldGreenBrush, RoseErrorBrush and
    /// AmberWarningBrush entirely, which left bright mint and amber on a white canvas.
    /// </summary>
    internal void SetThemeForScreenshots(bool dark)
    {
        Services.ThemeService.SetTheme(dark);
        ThemeToggleIcon.Text = dark ? "" : "";
        UpdateLayout();
    }

    private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        ToggleMaximize();
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void Window_StateChanged(object sender, EventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            if (MaximizeButton != null)
            {
                MaximizeButton.Content = "\uE923"; // Restore icon
                MaximizeButton.ToolTip = "Restore Window";
            }
            if (MasterShellBorder != null)
            {
                MasterShellBorder.Margin = new Thickness(0);
                MasterShellBorder.CornerRadius = new CornerRadius(0);
                MasterShellBorder.BorderThickness = new Thickness(0);
            }
            if (FindName("InnerClippingShell") is Border innerClip)
            {
                innerClip.CornerRadius = new CornerRadius(0);
            }
            if (FindName("TitleBarBorder") is Border titleBar)
            {
                titleBar.CornerRadius = new CornerRadius(0);
            }
            if (FindName("BottomActionDockBorder") is Border bottomDock)
            {
                bottomDock.CornerRadius = new CornerRadius(0);
            }
            if (FindName("LogDrawerBorder") is Border logDrawer)
            {
                logDrawer.CornerRadius = new CornerRadius(0);
            }
        }
        else
        {
            if (MaximizeButton != null)
            {
                MaximizeButton.Content = "\uE922"; // Maximize icon
                MaximizeButton.ToolTip = "Maximize Window";
            }
            if (MasterShellBorder != null)
            {
                MasterShellBorder.Margin = new Thickness(0);
                MasterShellBorder.CornerRadius = new CornerRadius(12);
                MasterShellBorder.BorderThickness = new Thickness(1);
            }
            if (FindName("InnerClippingShell") is Border innerClip)
            {
                innerClip.CornerRadius = new CornerRadius(11);
            }
            if (FindName("TitleBarBorder") is Border titleBar)
            {
                titleBar.CornerRadius = new CornerRadius(11, 11, 0, 0);
            }
            if (FindName("BottomActionDockBorder") is Border bottomDock)
            {
                bottomDock.CornerRadius = new CornerRadius(0, 0, 11, 11);
            }
            if (FindName("LogDrawerBorder") is Border logDrawer)
            {
                logDrawer.CornerRadius = new CornerRadius(0, 0, 11, 11);
            }
        }
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (SettingsModalOverlay.Visibility == Visibility.Visible)
            {
                CloseSettings_Click(sender, e);
                e.Handled = true;
            }
            else if (ConfirmModalOverlay.Visibility == Visibility.Visible)
            {
                CancelConfirmModal_Click(sender, e);
                e.Handled = true;
            }
            else if (CelebrationModalOverlay.Visibility == Visibility.Visible)
            {
                CloseCelebration_Click(sender, e);
                e.Handled = true;
            }
            else if (InspectorModalOverlay.Visibility == Visibility.Visible)
            {
                CloseInspector_Click(sender, e);
                e.Handled = true;
            }
            else if (StartupModalOverlay.Visibility == Visibility.Visible)
            {
                CloseStartupModal_Click(sender, e);
                e.Handled = true;
            }
            else if (LargeFilesModalOverlay.Visibility == Visibility.Visible)
            {
                CloseLargeFilesModal_Click(sender, e);
                e.Handled = true;
            }
            else if (ProcessModalOverlay.Visibility == Visibility.Visible)
            {
                CloseProcessModal_Click(sender, e);
                e.Handled = true;
            }
            else if (UpdateModalOverlay.Visibility == Visibility.Visible)
            {
                CloseUpdateModal_Click(sender, e);
                e.Handled = true;
            }
            else if (MemoryModalOverlay.Visibility == Visibility.Visible)
            {
                CloseMemoryCleanerModal_Click(sender, e);
                e.Handled = true;
            }
            else if (AboutModalOverlay.Visibility == Visibility.Visible)
            {
                CloseAbout_Click(sender, e);
                e.Handled = true;
            }
            else if (SystemRepairModalOverlay.Visibility == Visibility.Visible)
            {
                CloseSystemRepairModal_Click(sender, e);
                e.Handled = true;
            }
            else if (AppUninstallModalOverlay.Visibility == Visibility.Visible)
            {
                AppUninstallModalOverlay.CloseModal();
                e.Handled = true;
            }
            else if (LockedFilesModalOverlay.Visibility == Visibility.Visible)
            {
                LockedFilesModalOverlay.CloseModal();
                e.Handled = true;
            }
            else if (AppDataFootprintModalOverlay.Visibility == Visibility.Visible)
            {
                AppDataFootprintModalOverlay.CloseModal();
                e.Handled = true;
            }
            else if (DrivesModalOverlay.Visibility == Visibility.Visible)
            {
                DrivesModalOverlay.CloseModal();
                e.Handled = true;
            }
            else if (ForceDeleteModalOverlay.Visibility == Visibility.Visible)
            {
                ForceDeleteModalOverlay.CloseModal();
                e.Handled = true;
            }
            else if (AiCleanModalOverlay.Visibility == Visibility.Visible)
            {
                AiCleanModalOverlay.CloseModal();
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Tab)
        {
            // Focus Trap: when an overlay modal is active, keep Tab navigation inside the modal boundary
            FrameworkElement? activeModal = null;
            if (SettingsModalOverlay.Visibility == Visibility.Visible) activeModal = SettingsModalOverlay;
            else if (ConfirmModalOverlay.Visibility == Visibility.Visible) activeModal = ConfirmModalOverlay;
            else if (CelebrationModalOverlay.Visibility == Visibility.Visible) activeModal = CelebrationModalOverlay;
            else if (InspectorModalOverlay.Visibility == Visibility.Visible) activeModal = InspectorModalOverlay;
            else if (StartupModalOverlay.Visibility == Visibility.Visible) activeModal = StartupModalOverlay;
            else if (LargeFilesModalOverlay.Visibility == Visibility.Visible) activeModal = LargeFilesModalOverlay;
            else if (ProcessModalOverlay.Visibility == Visibility.Visible) activeModal = ProcessModalOverlay;
            else if (UpdateModalOverlay.Visibility == Visibility.Visible) activeModal = UpdateModalOverlay;
            else if (MemoryModalOverlay.Visibility == Visibility.Visible) activeModal = MemoryModalOverlay;
            else if (SystemRepairModalOverlay.Visibility == Visibility.Visible) activeModal = SystemRepairModalOverlay;
            else if (AppUninstallModalOverlay.Visibility == Visibility.Visible) activeModal = AppUninstallModalOverlay;
            else if (LockedFilesModalOverlay.Visibility == Visibility.Visible) activeModal = LockedFilesModalOverlay;
            else if (AppDataFootprintModalOverlay.Visibility == Visibility.Visible) activeModal = AppDataFootprintModalOverlay;
            else if (DrivesModalOverlay.Visibility == Visibility.Visible) activeModal = DrivesModalOverlay;
            else if (ForceDeleteModalOverlay.Visibility == Visibility.Visible) activeModal = ForceDeleteModalOverlay;
            else if (AiCleanModalOverlay.Visibility == Visibility.Visible) activeModal = AiCleanModalOverlay;
            else if (AboutModalOverlay.Visibility == Visibility.Visible) activeModal = AboutModalOverlay;

            if (activeModal != null)
            {
                var focused = Keyboard.FocusedElement as DependencyObject;
                if (focused == null || !IsDescendantOf(focused, activeModal))
                {
                    activeModal.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                    e.Handled = true;
                }
            }
        }
        else if (e.Key == Key.F5 || (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control))
        {
            if (!_isBusy && !IsAiCleanBusy)
            {
                ScanButton_Click(sender, e);
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (!_isBusy && !IsAiCleanBusy)
            {
                CleanButton_Click(sender, e);
                e.Handled = true;
            }
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (SettingsService.Current.MinimizeToTray)
        {
            TrayService.MinimizeToTray();
        }
        else
        {
            WindowState = WindowState.Minimized;
        }
    }

    private async void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_closePromptInProgress) return;

        if (_isBusy || IsAiCleanBusy)
        {
            var res = MessageBox.Show("A cleanup operation is currently in progress. Do you really want to exit?",
                "Operation in Progress", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (res != MessageBoxResult.Yes) return;

            _closePromptInProgress = true;
            try
            {
                await WaitForAiCleanShutdownAsync();
            }
            finally
            {
                _closePromptInProgress = false;
            }

            if (!SettingsService.Current.MinimizeToTray)
            {
                _closePromptBypass = true;
            }
        }

        if (SettingsService.Current.MinimizeToTray)
        {
            TrayService.MinimizeToTray();
        }
        else
        {
            TrayService.Dispose();
            Close();
        }
    }

    private static bool IsDescendantOf(DependencyObject child, DependencyObject parent)
    {
        var current = child;
        while (current != null)
        {
            if (ReferenceEquals(current, parent)) return true;
            current = VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current);
        }
        return false;
    }

    // ─── Integrated Workspace Navigation System ───────────────────────────────
    public enum WorkspaceView
    {
        Cleaner,
        LargeFiles,
        Startup,
        Processes,
        Memory,
        SystemRepair,
        Apps,
        ForceDelete
    }

    /// <summary>
    /// Every overlay that participates in top-bar navigation, in the order they should be
    /// stacked when more than one is visible (transient dialogs first, workspace last).
    /// </summary>
    private IEnumerable<FrameworkElement> WorkspaceOverlays()
    {
        yield return LargeFilesModalOverlay;
        yield return StartupModalOverlay;
        yield return ProcessModalOverlay;
        yield return MemoryModalOverlay;
        yield return SystemRepairModalOverlay;
        yield return AppUninstallModalOverlay;
        yield return ForceDeleteModalOverlay;
        yield return DrivesModalOverlay;
        yield return AiCleanModalOverlay;
    }

    /// <summary>True while the AI Clean modal holds a scan or cleanup in flight.</summary>
    private bool IsAiCleanBusy => AiCleanModalOverlay?.IsBusy == true;

    /// <summary>
    /// WPF paints later siblings on top, so an overlay that merely opens can end up *under*
    /// another one that happens to be declared after it in the XAML. Promoting the overlay that
    /// just became visible keeps the most recently opened surface on top regardless of the
    /// declaration order, so this class of bug cannot come back when a modal is added.
    /// </summary>
    private static void RaiseOverlayToFront(FrameworkElement overlay) => OverlayStack.RaiseToTop(overlay);

    /// <summary>Hooks overlay visibility changes so the newest overlay always paints on top.</summary>
    private void KeepNewestOverlayOnTop(FrameworkElement? overlay) => OverlayStack.TrackNewestOnTop(overlay);

    private WorkspaceView _currentWorkspace = WorkspaceView.Cleaner;

    public void SwitchWorkspaceView(WorkspaceView view)
    {
        if (_currentWorkspace == view && view != WorkspaceView.Cleaner)
        {
            SwitchWorkspaceView(WorkspaceView.Cleaner);
            return;
        }

        if (_currentWorkspace == WorkspaceView.LargeFiles && view != WorkspaceView.LargeFiles)
        {
            _largeFileScanCts?.Cancel();
        }

        _currentWorkspace = view;
        SoundService.PlayClickSound();

        if (CleanerWorkspaceView != null)
            CleanerWorkspaceView.Visibility = (view == WorkspaceView.Cleaner) ? Visibility.Visible : Visibility.Collapsed;

        if (LargeFilesModalOverlay != null)
            LargeFilesModalOverlay.Visibility = (view == WorkspaceView.LargeFiles) ? Visibility.Visible : Visibility.Collapsed;

        if (StartupModalOverlay != null)
            StartupModalOverlay.Visibility = (view == WorkspaceView.Startup) ? Visibility.Visible : Visibility.Collapsed;

        if (ProcessModalOverlay != null)
            ProcessModalOverlay.Visibility = (view == WorkspaceView.Processes) ? Visibility.Visible : Visibility.Collapsed;

        if (MemoryModalOverlay != null)
            MemoryModalOverlay.Visibility = (view == WorkspaceView.Memory) ? Visibility.Visible : Visibility.Collapsed;

        if (SystemRepairModalOverlay != null)
            SystemRepairModalOverlay.Visibility = (view == WorkspaceView.SystemRepair) ? Visibility.Visible : Visibility.Collapsed;

        if (AppUninstallModalOverlay != null)
            AppUninstallModalOverlay.Visibility = (view == WorkspaceView.Apps) ? Visibility.Visible : Visibility.Collapsed;

        // Force Delete is a top-bar tab like the others. It used to be opened directly without
        // participating in the workspace switch, so it stayed visible over every other surface
        // and — being declared last in the XAML — swallowed the tab the user clicked next.
        if (ForceDeleteModalOverlay != null)
            ForceDeleteModalOverlay.Visibility = (view == WorkspaceView.ForceDelete) ? Visibility.Visible : Visibility.Collapsed;

        // The one authored moment in the shipped shell: the surface that just appeared
        // lifts into place. Only the incoming surface animates - outgoing ones collapse
        // immediately, so a fast tab change never queues eight storyboards at once.
        FrameworkElement? incoming = ResolveWorkspaceSurface(view);
        if (incoming != null) ShellMotion.Enter(incoming);

        UpdateWorkspaceNavButtons(view);

        switch (view)
        {
            case WorkspaceView.Cleaner:
                UpdateMemoryTelemetry();
                break;
            case WorkspaceView.LargeFiles:
                // Populating the scope/size combos changes their selection; suppress that
                // event so the single explicit scan below is the only one that starts.
                _suppressLargeFileFilterChange = true;
                try
                {
                    PopulateLargeFileDrives();
                }
                finally
                {
                    _suppressLargeFileFilterChange = false;
                }
                _ = RunLargeFileScanAsync();
                break;
            case WorkspaceView.Startup:
                _ = ReloadStartupItemsAsync();
                break;
            case WorkspaceView.Processes:
                _ = ReloadProcessesAsync();
                break;
            case WorkspaceView.Memory:
                MemoryModalOverlay?.RefreshData();
                break;
            case WorkspaceView.SystemRepair:
                SystemRepairModalOverlay?.RefreshSystemRepairAdminStatus();
                break;
            case WorkspaceView.Apps:
                AppUninstallModalOverlay?.Open();
                break;
            case WorkspaceView.ForceDelete:
                ForceDeleteModalOverlay?.OpenEmpty();
                break;
        }
    }

    /// <summary>The single surface that owns the screen for a workspace view.</summary>
    private FrameworkElement? ResolveWorkspaceSurface(WorkspaceView view) => view switch
    {
        WorkspaceView.Cleaner => CleanerWorkspaceView,
        WorkspaceView.LargeFiles => LargeFilesModalOverlay,
        WorkspaceView.Startup => StartupModalOverlay,
        WorkspaceView.Processes => ProcessModalOverlay,
        WorkspaceView.Memory => MemoryModalOverlay,
        WorkspaceView.SystemRepair => SystemRepairModalOverlay,
        WorkspaceView.Apps => AppUninstallModalOverlay,
        WorkspaceView.ForceDelete => ForceDeleteModalOverlay,
        _ => null
    };

    private void UpdateWorkspaceNavButtons(WorkspaceView view)
    {
        if (ToolCleanerBtn != null) ToolCleanerBtn.Tag = (view == WorkspaceView.Cleaner) ? "Active" : null;
        if (ToolLargeFilesBtn != null) ToolLargeFilesBtn.Tag = (view == WorkspaceView.LargeFiles) ? "Active" : null;
        if (ToolStartupBtn != null) ToolStartupBtn.Tag = (view == WorkspaceView.Startup) ? "Active" : null;
        if (ToolProcessesBtn != null) ToolProcessesBtn.Tag = (view == WorkspaceView.Processes) ? "Active" : null;
        if (ToolMemoryBtn != null) ToolMemoryBtn.Tag = (view == WorkspaceView.Memory) ? "Active" : null;
        if (ToolSystemRepairBtn != null) ToolSystemRepairBtn.Tag = (view == WorkspaceView.SystemRepair) ? "Active" : null;
        if (ToolAppUninstallBtn != null) ToolAppUninstallBtn.Tag = (view == WorkspaceView.Apps) ? "Active" : null;
        if (ToolForceDeleteBtn != null) ToolForceDeleteBtn.Tag = (view == WorkspaceView.ForceDelete) ? "Active" : null;

        // Quiet selection cue: the chosen tab acknowledges the click without moving it.
        Button? active = view switch
        {
            WorkspaceView.Cleaner => ToolCleanerBtn,
            WorkspaceView.LargeFiles => ToolLargeFilesBtn,
            WorkspaceView.Startup => ToolStartupBtn,
            WorkspaceView.Processes => ToolProcessesBtn,
            WorkspaceView.Memory => ToolMemoryBtn,
            WorkspaceView.SystemRepair => ToolSystemRepairBtn,
            WorkspaceView.Apps => ToolAppUninstallBtn,
            WorkspaceView.ForceDelete => ToolForceDeleteBtn,
            _ => null
        };
        if (active != null) ShellMotion.Pulse(active);
    }

    private void OpenAppUninstallModal_Click(object sender, RoutedEventArgs e)
    {
        SwitchWorkspaceView(WorkspaceView.Apps);
    }

    private void NavCleaner_Click(object sender, RoutedEventArgs e)
    {
        SwitchWorkspaceView(WorkspaceView.Cleaner);
    }
}
