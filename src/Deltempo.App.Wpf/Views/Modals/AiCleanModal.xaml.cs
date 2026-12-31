using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using WinTempCleaner.Core.AiClean;
using WinTempCleaner.Models;
using WinTempCleaner.Services;

namespace WinTempCleaner.Views.Modals;

/// <summary>
/// AI Clean is an agent-guided, whole-partition cleanup surface.
///
/// The AI only explains and prioritizes the deterministic scan: it never supplies paths
/// and never adds targets. The local scan, protection policy, 24-hour shield and
/// transaction pipeline do all measuring and deleting, and nothing runs until the user
/// checks the explicit confirmation box and presses Clean selected.
/// </summary>
public partial class AiCleanModal : UserControl
{
    private readonly ObservableCollection<DriveRow> _drives = new();
    private readonly ObservableCollection<PlanScopeRow> _planScopes = new();
    private readonly ObservableCollection<SkippedScopeRow> _skippedScopes = new();
    private readonly ObservableCollection<ReportScopeRow> _reportScopes = new();
    private readonly (Border Dot, TextBlock Number, TextBlock Label)[] _stageIndicators;
    private readonly DispatcherTimer _progressTimer;
    private readonly AiCleanWorkflow _workflow;

    private CancellationTokenSource? _greetingCts;
    private CancellationTokenSource? _driveCts;
    private AiCleanProgress? _pendingProgress;

    private string? _selectedDriveRoot;
    private bool _isOpen;
    private bool _isClosing;
    private bool _suppressPlanSelectionEvents;
    private int _greetingGeneration;

    public event Action<string, LogLevel>? LogRequested;
    public event Action? Closed;

    /// <summary>
    /// Host busy state (for example a shell cleanup already running). The service checks
    /// this before scan/prepare/execute so two operations can never overlap.
    /// </summary>
    public Func<bool>? ExternalBusyPredicate { get; set; }

    /// <summary>True while a scan or cleanup is in flight inside this modal.</summary>
    public bool IsBusy => _workflow.IsBusy;

    public AiCleanModal()
    {
        InitializeComponent();

        DrivesItemsControl.ItemsSource = _drives;
        PlanScopesItemsControl.ItemsSource = _planScopes;
        PlanSkippedItemsControl.ItemsSource = _skippedScopes;
        ReportScopesItemsControl.ItemsSource = _reportScopes;

        _stageIndicators = new[]
        {
            (StageWelcomeDot, StageWelcomeNumber, StageWelcomeText),
            (StageDriveDot, StageDriveNumber, StageDriveText),
            (StageAgentDot, StageAgentNumber, StageAgentText),
            (StagePlanDot, StagePlanNumber, StagePlanText),
            (StageCleanDot, StageCleanNumber, StageCleanText),
            (StageReportDot, StageReportNumber, StageReportText)
        };

        Func<bool> isExternallyBusy = () => ExternalBusyPredicate?.Invoke() ?? false;
        _workflow = new AiCleanWorkflow(
            new AiCleanService(externalBusyPredicate: isExternallyBusy),
            isExternallyBusy,
            message => LogRequested?.Invoke(message, LogLevel.Warning));
        _workflow.StageChanged += ApplyStage;
        _workflow.NarrationStarted += OnNarrationStarted;
        _workflow.ScanReady += OnScanReady;
        _workflow.ReportReady += OnReportReady;

        // Progress callbacks arrive from worker threads; coalescing them into one
        // dispatcher tick keeps the UI responsive during large scans and cleans.
        _progressTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(90)
        };
        _progressTimer.Tick += (_, _) =>
        {
            AiCleanProgress? pending = Interlocked.Exchange(ref _pendingProgress, null);
            if (pending is not null) ApplyProgress(pending);
        };

        ShellMotion.AttachMicroInteractions(
            WelcomeStartButton, DriveBackButton, DriveScanButton, AgentCancelButton,
            PlanSelectAllButton, PlanSelectNoneButton, PlanBackButton, PlanRescanButton,
            PlanCleanButton, CleanCancelButton, ReportExportButton, ReportCloseButton,
            HeaderCloseButton);

        ApplyLocalization();
        Unloaded += (_, _) =>
        {
            CancelAllOperations();
            _greetingCts?.Cancel();
            _greetingGeneration++;
            _workflow.MarkClosed();
        };
    }

    /// <summary>Opens the modal at the animated welcome stage.</summary>
    public void Open()
    {
        if (_isOpen && Visibility == Visibility.Visible && !_isClosing) return;

        CancelAllOperations();
        _isOpen = true;
        _isClosing = false;
        _selectedDriveRoot = null;
        _drives.Clear();
        _planScopes.Clear();
        _skippedScopes.Clear();
        _reportScopes.Clear();
        _suppressPlanSelectionEvents = true;
        PlanConfirmCheckBox.IsChecked = false;
        _suppressPlanSelectionEvents = false;

        ResetProgress(AgentProgressBar, AgentProgressText);
        ResetProgress(CleanProgressBar, CleanProgressText);
        AgentStatusText.Text = LocalizationService.Get("AiCleanStatusScanning");
        AgentScopeText.Text = string.Empty;
        CleanStatusText.Text = LocalizationService.Get("AiCleanCleanHeading");
        PlanStatusText.Text = string.Empty;
        PlanSummaryText.Text = string.Empty;
        PlanSelectedSummaryText.Text = string.Empty;
        DriveStatusText.Text = string.Empty;
        ReportFooterStatusText.Text = string.Empty;
        FooterStatusText.Text = string.Empty;

        ApplyLocalization();
        SoundService.PlayClickSound();
        _workflow.Open();
        ShellMotion.OpenOverlay(this);
        StartGreeting();
    }

    /// <summary>
    /// Cancels active AI Clean work and waits until execution, report persistence, and the
    /// report UI state have completed. The shell calls this before exiting/minimizing or
    /// disposing the tray while a cleanup is in flight.
    /// </summary>
    public Task ShutdownAsync() => _workflow.ShutdownAsync();

    /// <summary>
    /// Cancels any read-only scan and closes the modal. While a cleanup is executing this
    /// only requests cancellation and keeps the surface open until the truthful report
    /// (including cancelled/partial outcomes) has been rendered.
    /// </summary>
    public void CloseModal()
    {
        if (_isClosing) return;

        if (!_workflow.RequestClose())
        {
            CancelOperation();
            return;
        }

        _isClosing = true;
        _greetingGeneration++;
        _greetingCts?.Cancel();
        CancelAllOperations();
        SoundService.PlayClickSound();
        ShellMotion.CloseOverlay(this, () =>
        {
            _isClosing = false;
            _isOpen = false;
            ShellMotion.StopTree(this);
            _workflow.CompleteClose();
            Closed?.Invoke();
        });
    }

    // ─── Welcome ────────────────────────────────────────────────────────────

    private void StartGreeting()
    {
        _greetingCts?.Cancel();
        _greetingCts?.Dispose();
        _greetingCts = new CancellationTokenSource();
        CancellationToken ct = _greetingCts.Token;
        int generation = ++_greetingGeneration;

        string local = LocalizationService.Get("AiCleanWelcomeGreeting");
        WelcomeGreetingText.Text = local;
        WelcomeSourceBadgeText.Text = SourceBadge(AiCleanProvenance.Local);

        _ = Task.Run(async () =>
        {
            AiCleanGreeting greeting;
            try
            {
                greeting = await _workflow.GenerateGreetingAsync(
                    new AiCleanGreetingContext(string.Empty, string.Empty, HasDrive: false),
                    ct).ConfigureAwait(false);
            }
            catch (Exception)
            {
                greeting = new AiCleanGreeting(
                    local,
                    AiCleanProvenance.Local,
                    string.Empty,
                    AiCleanFallbackReason.ProviderFailure);
            }

            _ = Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_isOpen || generation != _greetingGeneration || _workflow.Stage != AiCleanStage.Welcome) return;
                WelcomeGreetingText.Text = string.IsNullOrWhiteSpace(greeting.Text) ? local : greeting.Text;
                WelcomeSourceBadgeText.Text = SourceBadge(greeting.Provenance);
                ShellMotion.Pulse(WelcomeGreetingText);
            }), DispatcherPriority.Background);
        });
    }

    private void WelcomeStart_Click(object sender, RoutedEventArgs e)
    {
        if (_workflow.IsBusy) return;
        _greetingGeneration++;
        _greetingCts?.Cancel();
        SoundService.PlayClickSound();
        _workflow.Navigate(AiCleanStage.Drive);
        _ = LoadDrivesAsync();
    }

    // ─── Drive picker ───────────────────────────────────────────────────────

    private async Task LoadDrivesAsync()
    {
        _driveCts?.Cancel();
        _driveCts?.Dispose();
        _driveCts = new CancellationTokenSource();
        CancellationToken ct = _driveCts.Token;

        _drives.Clear();
        _selectedDriveRoot = null;
        NoDrivesText.Visibility = Visibility.Collapsed;
        DriveScanButton.IsEnabled = false;
        DriveStatusText.Text = LocalizationService.Get("AiCleanStatusScanning");

        try
        {
            IReadOnlyList<AiCleanDriveInfo> drives = await _workflow.GetDrivesAsync(ct);
            if (ct.IsCancellationRequested) return;

            foreach (AiCleanDriveInfo drive in drives)
            {
                _drives.Add(new DriveRow(drive));
            }

            DriveRow? firstAvailable = _drives.FirstOrDefault(row => row.IsAvailable);
            if (firstAvailable is not null)
            {
                SelectDrive(firstAvailable);
            }

            NoDrivesText.Visibility = _drives.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            DriveStatusText.Text = string.Empty;
        }
        catch (OperationCanceledException)
        {
            // Closed or navigated away mid-load.
        }
        catch (Exception ex)
        {
            NoDrivesText.Visibility = Visibility.Visible;
            DriveStatusText.Text = FormatError(ex.Message);
            LogRequested?.Invoke($"[AI Clean] Drive list failed: {ex.Message}", LogLevel.Warning);
        }
    }

    private void SelectDrive(DriveRow row)
    {
        if (!row.IsAvailable) return;
        foreach (DriveRow drive in _drives) drive.IsSelected = ReferenceEquals(drive, row);
        _selectedDriveRoot = row.RootPath;
        DriveScanButton.IsEnabled = true;
        DriveStatusText.Text = string.Empty;
    }

    private void DriveRow_Click(object sender, RoutedEventArgs e)
    {
        if (_workflow.IsBusy) return;
        if (sender is Button { DataContext: DriveRow row } && row.IsAvailable)
        {
            SoundService.PlayClickSound();
            SelectDrive(row);
        }
    }

    private void DriveBack_Click(object sender, RoutedEventArgs e)
    {
        if (_workflow.IsBusy) return;
        _driveCts?.Cancel();
        SoundService.PlayClickSound();
        _workflow.Navigate(AiCleanStage.Welcome);
        ShellMotion.Pulse(WelcomeCard);
    }

    private void DriveScan_Click(object sender, RoutedEventArgs e)
    {
        if (_workflow.IsBusy) return;
        string? root = _selectedDriveRoot;
        if (string.IsNullOrWhiteSpace(root)) return;
        _ = RunScanAsync(root);
    }

    // ─── Agent: read-only scan + optional narration ──────────────────────────

    private async Task RunScanAsync(string volumeRoot)
    {
        if (_workflow.IsBusy) return;

        _planScopes.Clear();
        _skippedScopes.Clear();
        _reportScopes.Clear();
        _suppressPlanSelectionEvents = true;
        PlanConfirmCheckBox.IsChecked = false;
        _suppressPlanSelectionEvents = false;
        Interlocked.Exchange(ref _pendingProgress, null);

        AgentStatusText.Text = LocalizationService.Get("AiCleanStatusScanning");
        AgentScopeText.Text = string.Empty;
        AgentCancelButton.IsEnabled = true;
        AgentCancelButton.Content = LocalizationService.Get("AiCleanCancelButton");
        ResetProgress(AgentProgressBar, AgentProgressText);
        StartProgressPump();

        AiCleanScanOutcome outcome = await _workflow.ScanAsync(volumeRoot, OnProgress);

        switch (outcome.Kind)
        {
            case AiCleanWorkflowOutcomeKind.Cancelled:
                if (_isOpen && !_isClosing)
                {
                    DriveStatusText.Text = string.Empty;
                }
                break;
            case AiCleanWorkflowOutcomeKind.Busy:
                if (_isOpen && !_isClosing)
                {
                    DriveStatusText.Text = FormatError(outcome.ErrorMessage ?? string.Empty);
                }
                break;
            case AiCleanWorkflowOutcomeKind.Error:
                LogRequested?.Invoke($"[AI Clean] Scan failed: {outcome.ErrorMessage}", LogLevel.Error);
                if (_isOpen && !_isClosing)
                {
                    DriveStatusText.Text = FormatError(outcome.ErrorMessage ?? string.Empty);
                }
                break;
        }

        StopProgressPump();
        AgentCancelButton.IsEnabled = true;
    }

    private void OnNarrationStarted()
    {
        AgentProgressBar.Value = 100;
        AgentProgressText.Text = "100%";
        AgentStatusText.Text = LocalizationService.Get("AiCleanAgentAnalyzing");
        AgentScopeText.Text = string.Empty;
    }

    private void OnScanReady(AiCleanScanResult scan)
    {
        AiCleanProvenance provenance = scan.Narration?.Provenance ?? AiCleanProvenance.Local;
        PopulatePlan(scan);
        LogRequested?.Invoke(
            $"[AI Clean] Read-only scan complete on {scan.VolumeRoot}: {scan.Scopes.Count} scope(s), " +
            $"{TargetFolderInfo.FormatBytes(scan.EligibleBytes)} eligible, {SourceBadge(provenance)}.",
            LogLevel.Info);
    }

    private void OnReportReady(AiCleanReport report)
    {
        PopulateReport(report);
        LogReport(report);
    }

    private void OnProgress(AiCleanProgress progress) =>
        Interlocked.Exchange(ref _pendingProgress, progress);

    private void StartProgressPump() => _progressTimer.Start();

    private void StopProgressPump()
    {
        _progressTimer.Stop();
        Interlocked.Exchange(ref _pendingProgress, null);
    }

    private void ApplyProgress(AiCleanProgress progress)
    {
        double percent = Math.Clamp(progress.Fraction * 100.0, 0, 100);
        if (progress.Stage == AiCleanStage.Agent)
        {
            AgentProgressBar.Value = percent;
            AgentProgressText.Text = $"{percent:0}%";
            if (!string.IsNullOrWhiteSpace(progress.ScopeName))
            {
                AgentStatusText.Text = string.Format(
                    LocalizationService.Get("AiCleanAgentReading"), progress.ScopeName);
                AgentScopeText.Text = progress.Total > 0
                    ? $"{progress.Completed:N0} / {progress.Total:N0}"
                    : string.Empty;
            }
        }
        else if (progress.Stage == AiCleanStage.Clean)
        {
            CleanProgressBar.Value = percent;
            CleanProgressText.Text = $"{percent:0}%";
            if (!string.IsNullOrWhiteSpace(progress.ScopeName))
            {
                CleanStatusText.Text = string.Format(
                    LocalizationService.Get("AiCleanCleaningScope"), progress.ScopeName);
            }
        }
    }

    private void AgentCancel_Click(object sender, RoutedEventArgs e)
    {
        if (!_workflow.IsBusy || _workflow.Stage != AiCleanStage.Agent) return;
        CancelOperation();
    }

    // ─── Plan review + explicit confirmation ─────────────────────────────────

    private void PopulatePlan(AiCleanScanResult scan)
    {
        _suppressPlanSelectionEvents = true;
        _planScopes.Clear();
        _skippedScopes.Clear();

        AiCleanNarration? narration = scan.Narration;
        AiCleanProvenance provenance = narration?.Provenance ?? AiCleanProvenance.Local;
        PlanSourceBadgeText.Text = SourceBadge(provenance);
        PlanHeadlineText.Text = string.IsNullOrWhiteSpace(narration?.Headline)
            ? LocalizationService.Get("AiCleanLocalHeadline")
            : narration!.Headline;
        PlanNarrationText.Text = string.IsNullOrWhiteSpace(narration?.Narration)
            ? LocalizationService.Get(scan.Scopes.Count == 0
                ? "AiCleanLocalNarrationNoScopes"
                : "AiCleanLocalNarration")
            : narration!.Narration;

        Dictionary<string, AiCleanPlanPriority> priorities = (narration?.Priorities ?? Array.Empty<AiCleanPlanPriority>())
            .Where(p => p is not null && !string.IsNullOrWhiteSpace(p.ScopeId))
            .GroupBy(p => p.ScopeId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        IEnumerable<AiCleanScanScope> ordered = scan.Scopes
            .OrderBy(s => priorities.TryGetValue(s.ScopeId, out AiCleanPlanPriority? priority)
                ? priority.Rank
                : int.MaxValue)
            .ThenByDescending(s => s.EligibleBytes)
            .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase);

        foreach (AiCleanScanScope scope in ordered)
        {
            priorities.TryGetValue(scope.ScopeId, out AiCleanPlanPriority? priority);
            _planScopes.Add(new PlanScopeRow(scope, priority, OnPlanRowSelectionChanged));
        }

        foreach (AiCleanSkippedScope skipped in scan.SkippedScopes)
        {
            _skippedScopes.Add(new SkippedScopeRow(skipped.Name, skipped.Reason));
        }

        PlanNoScopesText.Visibility = _planScopes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        PlanSkippedSection.Visibility = _skippedScopes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        PlanSkippedHeaderText.Text = $"{LocalizationService.Get("AiCleanScopeSkipped")} ({_skippedScopes.Count:N0})";

        string protectedPart = scan.ProtectedBytes > 0 || scan.ProtectedCount > 0
            ? $"  ·  {LocalizationService.Get("AiCleanScopeProtected")}: {TargetFolderInfo.FormatBytes(scan.ProtectedBytes)} ({scan.ProtectedCount:N0})"
            : string.Empty;
        string reviewPart = scan.ReviewRequiredBytes > 0 || scan.ReviewRequiredCount > 0
            ? $"  ·  {LocalizationService.Get("AiCleanScopeReview")}: {TargetFolderInfo.FormatBytes(scan.ReviewRequiredBytes)} ({scan.ReviewRequiredCount:N0})"
            : string.Empty;
        PlanSummaryText.Text =
            $"{TargetFolderInfo.FormatBytes(scan.EligibleBytes)} {LocalizationService.Get("AiCleanScopeEligible")} ({scan.EligibleCount:N0})" +
            protectedPart + reviewPart;

        _suppressPlanSelectionEvents = false;
        UpdatePlanSelectionState();
    }

    private void OnPlanRowSelectionChanged()
    {
        if (_suppressPlanSelectionEvents) return;
        UpdatePlanSelectionState();
    }

    private void UpdatePlanSelectionState()
    {
        List<PlanScopeRow> selected = _planScopes
            .Where(row => row.IsSelectable && row.IsSelected)
            .ToList();
        long selectedBytes = selected.Sum(row => row.EligibleBytes);
        int selectedCount = selected.Sum(row => row.EligibleCount);

        PlanSelectedSummaryText.Text = selected.Count == 0
            ? string.Empty
            : $"{selected.Count:N0}  ·  {TargetFolderInfo.FormatBytes(selectedBytes)} ({selectedCount:N0})";

        bool confirmed = PlanConfirmCheckBox.IsChecked == true;
        PlanCleanButton.IsEnabled = _workflow.CanStartClean(confirmed, selected.Count);
        PlanStatusText.Text = confirmed && selected.Count > 0
            ? string.Empty
            : LocalizationService.Get("AiCleanConfirmRequired");
    }

    private void PlanSelectAll_Click(object sender, RoutedEventArgs e)
    {
        if (_workflow.IsBusy) return;
        _suppressPlanSelectionEvents = true;
        foreach (PlanScopeRow row in _planScopes.Where(row => row.IsSelectable))
        {
            row.IsSelected = true;
        }
        _suppressPlanSelectionEvents = false;
        UpdatePlanSelectionState();
    }

    private void PlanSelectNone_Click(object sender, RoutedEventArgs e)
    {
        if (_workflow.IsBusy) return;
        _suppressPlanSelectionEvents = true;
        foreach (PlanScopeRow row in _planScopes)
        {
            row.IsSelected = false;
        }
        _suppressPlanSelectionEvents = false;
        UpdatePlanSelectionState();
    }

    private void PlanConfirmCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressPlanSelectionEvents) return;
        UpdatePlanSelectionState();
    }

    private void PlanBack_Click(object sender, RoutedEventArgs e)
    {
        if (_workflow.IsBusy) return;
        SoundService.PlayClickSound();
        _workflow.Navigate(AiCleanStage.Drive);
        if (_drives.Count == 0)
        {
            _ = LoadDrivesAsync();
        }
        else
        {
            DriveScanButton.IsEnabled = _selectedDriveRoot is not null;
        }
    }

    private void PlanRescan_Click(object sender, RoutedEventArgs e)
    {
        if (_workflow.IsBusy) return;
        string? root = _workflow.Scan?.VolumeRoot ?? _selectedDriveRoot;
        if (string.IsNullOrWhiteSpace(root)) return;
        _ = RunScanAsync(root);
    }

    private void PlanClean_Click(object sender, RoutedEventArgs e)
    {
        if (_workflow.IsBusy) return;
        if (_workflow.Scan is null)
        {
            PlanStatusText.Text = LocalizationService.Get("AiCleanConfirmRequired");
            return;
        }

        List<string> selectedIds = _planScopes
            .Where(row => row.IsSelectable && row.IsSelected)
            .Select(row => row.ScopeId)
            .ToList();
        bool confirmed = PlanConfirmCheckBox.IsChecked == true;
        if (!_workflow.CanStartClean(confirmed, selectedIds.Count))
        {
            UpdatePlanSelectionState();
            return;
        }

        AiCleanPlanValidationResult validation = _workflow.ConfirmSelection(selectedIds);
        if (!validation.IsValid || validation.Plan is null)
        {
            PlanStatusText.Text = validation.Error ?? LocalizationService.Get("AiCleanConfirmRequired");
            LogRequested?.Invoke(
                $"[AI Clean] Plan confirmation rejected: {validation.Error}",
                LogLevel.Warning);
            return;
        }

        AiCleanConfirmedPlan confirmedPlan = validation.Plan;
        SoundService.PlayClickSound();
        LogRequested?.Invoke(
            $"[AI Clean] Plan confirmed by user: {confirmedPlan.Scopes.Count} scope(s), " +
            $"{TargetFolderInfo.FormatBytes(confirmedPlan.SelectedEligibleBytes)} eligible.",
            LogLevel.Info);
        _ = RunCleanAsync(confirmedPlan);
    }

    // ─── Clean: validated execution through the existing pipeline ─────────────

    private async Task RunCleanAsync(AiCleanConfirmedPlan plan)
    {
        if (_workflow.IsBusy) return;

        _reportScopes.Clear();
        Interlocked.Exchange(ref _pendingProgress, null);

        CleanHeadingText.Text = LocalizationService.Get("AiCleanCleanHeading");
        CleanSummaryText.Text =
            $"{plan.Drive.DisplayName}  ·  {plan.Scopes.Count:N0}  ·  {TargetFolderInfo.FormatBytes(plan.SelectedEligibleBytes)}";
        CleanStatusText.Text = LocalizationService.Get("AiCleanCleanHeading");
        CleanCancelButton.IsEnabled = true;
        CleanCancelButton.Content = LocalizationService.Get("AiCleanCancelButton");
        ResetProgress(CleanProgressBar, CleanProgressText);
        StartProgressPump();

        AiCleanCleanOutcome outcome = await _workflow.CleanAsync(plan, OnProgress);

        switch (outcome.Kind)
        {
            case AiCleanWorkflowOutcomeKind.Cancelled:
                if (_isOpen && !_isClosing)
                {
                    PlanStatusText.Text = string.Format(
                        LocalizationService.Get("AiCleanErrorPrefix"),
                        LocalizationService.Get("AiCleanReportStatusCancelled"));
                }
                break;
            case AiCleanWorkflowOutcomeKind.Busy:
                if (_isOpen && !_isClosing)
                {
                    PlanStatusText.Text = FormatError(outcome.ErrorMessage ?? string.Empty);
                }
                break;
            case AiCleanWorkflowOutcomeKind.Error:
                LogRequested?.Invoke($"[AI Clean] Cleanup failed: {outcome.ErrorMessage}", LogLevel.Error);
                if (_isOpen && !_isClosing)
                {
                    UpdatePlanSelectionState();
                    PlanStatusText.Text = FormatError(outcome.ErrorMessage ?? string.Empty);
                }
                break;
        }

        StopProgressPump();
        CleanCancelButton.IsEnabled = true;
        if (_workflow.Stage == AiCleanStage.Plan) UpdatePlanSelectionState();
    }

    private void CleanCancel_Click(object sender, RoutedEventArgs e)
    {
        if (!_workflow.IsBusy || _workflow.Stage != AiCleanStage.Clean) return;
        CancelOperation();
    }

    private void CancelOperation()
    {
        _workflow.Cancel();

        if (_workflow.Stage == AiCleanStage.Clean)
        {
            CleanCancelButton.IsEnabled = false;
            CleanStatusText.Text = LocalizationService.Get("AiCleanCancelling");
        }
        else if (_workflow.Stage == AiCleanStage.Agent)
        {
            AgentCancelButton.IsEnabled = false;
            AgentStatusText.Text = LocalizationService.Get("AiCleanCancelling");
        }
    }

    private void CancelAllOperations()
    {
        _progressTimer.Stop();
        Interlocked.Exchange(ref _pendingProgress, null);
        _workflow.Cancel();
        try { _driveCts?.Cancel(); } catch (ObjectDisposedException) { }
        try { _greetingCts?.Cancel(); } catch (ObjectDisposedException) { }
    }

    // ─── Report ─────────────────────────────────────────────────────────────

    private void PopulateReport(AiCleanReport report)
    {
        _reportScopes.Clear();

        ReportStatusText.Text = ReportStatusLabel(report.Status);
        ReportStatusText.Foreground = report.Status switch
        {
            AiCleanReportStatus.Completed => ResolveBrush("SuccessTextBrightBrush"),
            AiCleanReportStatus.CompletedWithWarnings => ResolveBrush("WarningBadgeTextBrush"),
            AiCleanReportStatus.Cancelled => ResolveBrush("AmberWarningBrush"),
            AiCleanReportStatus.Failed => ResolveBrush("RoseErrorBrush"),
            _ => ResolveBrush("TextHighBrush")
        };

        ReportVerifiedValue.Text = TargetFolderInfo.FormatBytes(report.VerifiedReclaimedBytes);
        ReportVerifiedCountText.Text = $"{LocalizationService.Get("AiCleanFilesDeleted")}: {report.FilesDeleted:N0}";

        ReportRecycledValue.Text = TargetFolderInfo.FormatBytes(report.RecycledBytes);
        ReportRecycledCountText.Text = $"{LocalizationService.Get("AiCleanFilesRecycled")}: {report.FilesRecycled:N0}";
        ReportRecycledNoteText.Text = LocalizationService.Get("AiCleanRecycledNote");

        if (report.VolumeFreeSpaceDeltaBytes is long delta)
        {
            ReportFreeDeltaValue.Text = delta >= 0
                ? $"+{TargetFolderInfo.FormatBytes(delta)}"
                : $"-{TargetFolderInfo.FormatBytes(-delta)}";
            ReportFreeDeltaNoteText.Text = LocalizationService.Get("AiCleanFreeDeltaNote");
        }
        else
        {
            ReportFreeDeltaValue.Text = LocalizationService.Get("AiCleanDriveUnavailable");
            ReportFreeDeltaNoteText.Text = string.IsNullOrWhiteSpace(report.VolumeFreeSpaceError)
                ? LocalizationService.Get("AiCleanFreeDeltaNote")
                : $"{LocalizationService.Get("AiCleanFreeDeltaNote")} ({report.VolumeFreeSpaceError})";
        }

        string fileSystem = string.IsNullOrWhiteSpace(report.DriveFileSystem)
            ? string.Empty
            : $"  ·  {report.DriveFileSystem}";
        ReportVolumeText.Text =
            $"{LocalizationService.Get("AiCleanReportVolume")}: {report.DriveDisplayName}{fileSystem}";
        ReportFilesText.Text =
            $"{LocalizationService.Get("AiCleanFilesDeleted")}: {report.FilesDeleted:N0}  ·  " +
            $"{LocalizationService.Get("AiCleanFilesRecycled")}: {report.FilesRecycled:N0}  ·  " +
            $"{LocalizationService.Get("AiCleanFilesSkipped")}: {report.FilesSkipped:N0}  ·  " +
            $"{LocalizationService.Get("AiCleanFilesFailed")}: {report.FilesFailed:N0}";
        ReportProtectionText.Text =
            $"{LocalizationService.Get("AiCleanShielded")}: {report.TotalFilesRecentShielded:N0}  ·  " +
            $"{LocalizationService.Get("AiCleanPolicyProtected")}: {report.TotalFilesPolicyProtected:N0}  ·  " +
            $"{LocalizationService.Get("AiCleanInUse")}: {report.TotalFilesInUse:N0}";
        TimeSpan elapsed = TimeSpan.FromMilliseconds(Math.Max(0, report.ElapsedMilliseconds));
        ReportElapsedText.Text =
            $"{LocalizationService.Get("AiCleanElapsed")}: {elapsed.TotalSeconds:N1}s";

        string provider = string.IsNullOrWhiteSpace(report.AiProviderUsed)
            ? string.Empty
            : $" ({report.AiProviderUsed})";
        ReportSourceText.Text =
            $"{LocalizationService.Get("AiCleanAiSource")}: {SourceBadge(report.AiProvenance)}{provider}";

        if (!string.IsNullOrWhiteSpace(report.PersistedPath))
        {
            ReportSavedText.Text = string.Format(
                LocalizationService.Get("AiCleanReportSaved"), report.PersistedPath);
            ReportSavedText.Foreground = ResolveBrush("TextMutedBrush");
        }
        else if (!string.IsNullOrWhiteSpace(report.PersistenceError))
        {
            ReportSavedText.Text = string.Format(
                LocalizationService.Get("AiCleanReportSaveFailed"), report.PersistenceError);
            ReportSavedText.Foreground = ResolveBrush("WarningBadgeTextBrush");
        }
        else
        {
            ReportSavedText.Text = string.Empty;
        }

        if (!string.IsNullOrWhiteSpace(report.ErrorMessage))
        {
            ReportErrorText.Text = report.ErrorMessage;
            ReportErrorText.Visibility = Visibility.Visible;
        }
        else
        {
            ReportErrorText.Text = string.Empty;
            ReportErrorText.Visibility = Visibility.Collapsed;
        }

        if (!string.IsNullOrWhiteSpace(report.AiHeadline) || !string.IsNullOrWhiteSpace(report.AiNarration))
        {
            ReportNarrationCard.Visibility = Visibility.Visible;
            ReportNarrationHeadlineText.Text = report.AiHeadline ?? string.Empty;
            ReportNarrationText.Text = report.AiNarration ?? string.Empty;
        }
        else
        {
            ReportNarrationCard.Visibility = Visibility.Collapsed;
            ReportNarrationHeadlineText.Text = string.Empty;
            ReportNarrationText.Text = string.Empty;
        }

        foreach (AiCleanScopeOutcome outcome in report.Scopes)
        {
            _reportScopes.Add(new ReportScopeRow(outcome));
        }

        ReportFooterStatusText.Text = string.Empty;
        ReportScroll.ScrollToTop();
    }

    private void LogReport(AiCleanReport report)
    {
        LogLevel level = report.Status is AiCleanReportStatus.Failed or AiCleanReportStatus.Cancelled
            ? LogLevel.Warning
            : LogLevel.Info;
        LogRequested?.Invoke(
            $"[AI Clean] {ReportStatusLabel(report.Status)}: " +
            $"{TargetFolderInfo.FormatBytes(report.VerifiedReclaimedBytes)} verified reclaimed, " +
            $"{TargetFolderInfo.FormatBytes(report.RecycledBytes)} recycled, " +
            $"{report.FilesDeleted} deleted, {report.FilesRecycled} recycled, " +
            $"{report.FilesSkipped} skipped, {report.FilesFailed} failed.",
            level);
    }

    private void ReportExport_Click(object sender, RoutedEventArgs e)
    {
        AiCleanReport? report = _workflow.Report;
        if (report is null) return;

        try
        {
            var dialog = new SaveFileDialog
            {
                Title = LocalizationService.Get("AiCleanExportReport"),
                Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*",
                FileName = $"ai-clean-report-{report.CompletedUtc:yyyyMMdd-HHmmss}.txt"
            };
            if (dialog.ShowDialog() != true) return;

            string audit = AiCleanReportBuilder.BuildAuditText(report);
            File.WriteAllText(dialog.FileName, audit);
            ReportFooterStatusText.Text = string.Format(
                LocalizationService.Get("AiCleanReportSaved"), dialog.FileName);
            LogRequested?.Invoke($"[AI Clean] Audit exported: {dialog.FileName}", LogLevel.Info);
        }
        catch (Exception ex)
        {
            ReportFooterStatusText.Text = string.Format(
                LocalizationService.Get("AiCleanReportSaveFailed"), ex.Message);
            LogRequested?.Invoke($"[AI Clean] Audit export failed: {ex.Message}", LogLevel.Error);
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => CloseModal();

    // ─── Chrome, localization, helpers ───────────────────────────────────────

    private void ApplyStage(AiCleanStage stage)
    {
        WelcomeStage.Visibility = stage == AiCleanStage.Welcome ? Visibility.Visible : Visibility.Collapsed;
        DriveStage.Visibility = stage == AiCleanStage.Drive ? Visibility.Visible : Visibility.Collapsed;
        AgentStage.Visibility = stage == AiCleanStage.Agent ? Visibility.Visible : Visibility.Collapsed;
        PlanStage.Visibility = stage == AiCleanStage.Plan ? Visibility.Visible : Visibility.Collapsed;
        CleanStage.Visibility = stage == AiCleanStage.Clean ? Visibility.Visible : Visibility.Collapsed;
        ReportStage.Visibility = stage == AiCleanStage.Report ? Visibility.Visible : Visibility.Collapsed;

        UpdateStageRail(stage);

        FrameworkElement? animated = stage switch
        {
            AiCleanStage.Welcome => WelcomeCard,
            AiCleanStage.Drive => DriveStage,
            AiCleanStage.Agent => AgentStage,
            AiCleanStage.Plan => PlanStage,
            AiCleanStage.Clean => CleanStage,
            AiCleanStage.Report => ReportStage,
            _ => null
        };
        if (animated is not null) ShellMotion.Enter(animated, risePx: 8, ms: 180);

        FocusStagePrimary(stage);
    }

    private void FocusStagePrimary(AiCleanStage stage)
    {
        FrameworkElement? target = stage switch
        {
            AiCleanStage.Welcome => WelcomeStartButton,
            AiCleanStage.Drive => DriveScanButton.IsEnabled ? DriveScanButton : DriveBackButton,
            AiCleanStage.Agent => AgentCancelButton,
            AiCleanStage.Plan => PlanCleanButton.IsEnabled ? PlanCleanButton : PlanSelectNoneButton,
            AiCleanStage.Clean => CleanCancelButton,
            AiCleanStage.Report => ReportCloseButton,
            _ => null
        };
        if (target is null || !target.IsLoaded) return;
        _ = Dispatcher.BeginInvoke(new Action(() =>
        {
            if (target.IsEnabled && target.Visibility == Visibility.Visible) target.Focus();
        }), DispatcherPriority.Input);
    }

    private void UpdateStageRail(AiCleanStage current)
    {
        int currentIndex = (int)current;
        for (int i = 0; i < _stageIndicators.Length; i++)
        {
            (Border dot, TextBlock number, TextBlock label) = _stageIndicators[i];
            bool isCurrent = i == currentIndex;
            bool isDone = i < currentIndex;
            dot.Background = ResolveBrush(isCurrent ? "SurfaceCardSelectedBrush" : "SurfaceCardBrush");
            dot.BorderBrush = ResolveBrush(isCurrent || isDone ? "ElectricCyanBrush" : "HairlineBorderBrush");
            dot.BorderThickness = isCurrent ? new Thickness(1.5) : new Thickness(1);
            Brush foreground = ResolveBrush(isCurrent
                ? "TextHighBrush"
                : isDone ? "ElectricCyanBrush" : "TextMutedBrush");
            number.Foreground = ResolveBrush(isCurrent || isDone ? "ElectricCyanBrush" : "TextMutedBrush");
            label.Foreground = foreground;
            label.FontWeight = isCurrent ? FontWeights.Bold : FontWeights.SemiBold;
        }
    }

    private void ApplyLocalization()
    {
        TitleText.Text = LocalizationService.Get("AiCleanTitle");
        SubtitleText.Text = LocalizationService.Get("AiCleanSubtitle");
        AutomationProperties.SetName(this, LocalizationService.Get("AiCleanTitle"));
        AutomationProperties.SetName(HeaderCloseButton, LocalizationService.Get("AiCleanA11yClose"));
        AutomationProperties.SetName(StageRailBorder, LocalizationService.Get("AiCleanA11yStages"));

        StageWelcomeText.Text = LocalizationService.Get("AiCleanStageWelcome");
        StageDriveText.Text = LocalizationService.Get("AiCleanStageDrive");
        StageAgentText.Text = LocalizationService.Get("AiCleanStageAgent");
        StagePlanText.Text = LocalizationService.Get("AiCleanStagePlan");
        StageCleanText.Text = LocalizationService.Get("AiCleanStageClean");
        StageReportText.Text = LocalizationService.Get("AiCleanStageReport");

        WelcomeGreetingText.Text = LocalizationService.Get("AiCleanWelcomeGreeting");
        WelcomePrivacyText.Text = LocalizationService.Get("AiCleanPrivacyNote");
        WelcomeStartButton.Content = LocalizationService.Get("AiCleanStartButton");
        AutomationProperties.SetName(WelcomeStartButton, LocalizationService.Get("AiCleanStartButton"));

        DriveHeadingText.Text = LocalizationService.Get("AiCleanDriveHeading");
        DriveSubtextText.Text = LocalizationService.Get("AiCleanDriveSubtext");
        NoDrivesText.Text = LocalizationService.Get("AiCleanNoDrives");
        DriveBackButton.Content = LocalizationService.Get("AiCleanBackButton");
        AutomationProperties.SetName(DriveBackButton, LocalizationService.Get("AiCleanA11yBackToWelcome"));
        DriveScanButton.Content = LocalizationService.Get("AiCleanScanButton");
        AutomationProperties.SetName(DriveScanButton, LocalizationService.Get("AiCleanA11yScanSelectedDrive"));

        AgentHeadingText.Text = LocalizationService.Get("AiCleanAgentHeading");
        AgentHeadingSubtextText.Text = LocalizationService.Get("AiCleanAgentSubtext");
        AgentPrivacyText.Text = LocalizationService.Get("AiCleanPrivacyNote");
        AgentFooterText.Text = LocalizationService.Get("AiCleanAgentFooter");
        AgentCancelButton.Content = LocalizationService.Get("AiCleanCancelButton");
        AutomationProperties.SetName(AgentProgressBar, LocalizationService.Get("AiCleanA11yScanProgress"));
        AutomationProperties.SetName(AgentCancelButton, LocalizationService.Get("AiCleanA11yCancelScan"));

        PlanHeadingText.Text = LocalizationService.Get("AiCleanPlanHeading");
        PlanSubtextText.Text = LocalizationService.Get("AiCleanPlanSubtext");
        PlanSelectAllButton.Content = LocalizationService.Get("AiCleanSelectAll");
        AutomationProperties.SetName(PlanSelectAllButton, LocalizationService.Get("AiCleanA11ySelectAllScopes"));
        PlanSelectNoneButton.Content = LocalizationService.Get("AiCleanSelectNone");
        AutomationProperties.SetName(PlanSelectNoneButton, LocalizationService.Get("AiCleanA11yClearSelection"));
        PlanNoScopesText.Text = LocalizationService.Get("AiCleanNoScopes");
        PlanConfirmText.Text = LocalizationService.Get("AiCleanConfirmCheckbox");
        PlanBackButton.Content = LocalizationService.Get("AiCleanBackButton");
        AutomationProperties.SetName(PlanBackButton, LocalizationService.Get("AiCleanA11yBackToDrive"));
        PlanRescanButton.Content = LocalizationService.Get("AiCleanRescanButton");
        AutomationProperties.SetName(PlanRescanButton, LocalizationService.Get("AiCleanA11yScanAgain"));
        PlanCleanButton.Content = LocalizationService.Get("AiCleanCleanButton");
        AutomationProperties.SetName(PlanCleanButton, LocalizationService.Get("AiCleanA11yCleanSelected"));

        CleanHeadingText.Text = LocalizationService.Get("AiCleanCleanHeading");
        CleanStatusText.Text = LocalizationService.Get("AiCleanCleanHeading");
        CleanShieldNoteText.Text = LocalizationService.Get("AiCleanCleanShieldNote");
        CleanFooterText.Text = LocalizationService.Get("AiCleanCleanFooter");
        CleanCancelButton.Content = LocalizationService.Get("AiCleanCancelButton");
        AutomationProperties.SetName(CleanProgressBar, LocalizationService.Get("AiCleanA11yCleanupProgress"));
        AutomationProperties.SetName(CleanCancelButton, LocalizationService.Get("AiCleanA11yCancelCleanup"));

        ReportHeadingText.Text = LocalizationService.Get("AiCleanReportHeading");
        ReportSubtextText.Text = LocalizationService.Get("AiCleanReportSubtext");
        ReportStatusText.Text = ReportStatusLabel(AiCleanReportStatus.Completed);
        ReportVerifiedLabel.Text = LocalizationService.Get("AiCleanVerifiedReclaimed");
        ReportRecycledLabel.Text = LocalizationService.Get("AiCleanRecycled");
        ReportRecycledNoteText.Text = LocalizationService.Get("AiCleanRecycledNote");
        ReportFreeDeltaLabel.Text = LocalizationService.Get("AiCleanFreeDelta");
        ReportFreeDeltaNoteText.Text = LocalizationService.Get("AiCleanFreeDeltaNote");
        ReportExportButton.Content = LocalizationService.Get("AiCleanExportReport");
        AutomationProperties.SetName(ReportExportButton, LocalizationService.Get("AiCleanA11yExportAudit"));
        ReportCloseButton.Content = LocalizationService.Get("AiCleanCloseButton");
        AutomationProperties.SetName(ReportCloseButton, LocalizationService.Get("AiCleanA11yCloseReport"));

        WelcomeSourceBadgeText.Text = SourceBadge(AiCleanProvenance.Local);
        PlanSourceBadgeText.Text = SourceBadge(AiCleanProvenance.Local);
    }

    private static string ScopeStatusLabel(AiCleanScopeStatus status) => status switch
    {
        AiCleanScopeStatus.Completed => LocalizationService.Get("AiCleanReportStatusCompleted"),
        AiCleanScopeStatus.CompletedWithWarnings => LocalizationService.Get("AiCleanScopeStatusCompletedWithWarnings"),
        AiCleanScopeStatus.Cancelled => LocalizationService.Get("AiCleanReportStatusCancelled"),
        AiCleanScopeStatus.Failed => LocalizationService.Get("AiCleanReportStatusFailed"),
        AiCleanScopeStatus.Stopped => LocalizationService.Get("AiCleanScopeStatusStopped"),
        _ => LocalizationService.Get("AiCleanScopeStatusNotStarted")
    };

    private static string SourceBadge(AiCleanProvenance provenance) =>
        LocalizationService.Get(provenance == AiCleanProvenance.Ai ? "AiCleanAiBadge" : "AiCleanLocalBadge");

    private static string ReportStatusLabel(AiCleanReportStatus status) => status switch
    {
        AiCleanReportStatus.Completed => LocalizationService.Get("AiCleanReportStatusCompleted"),
        AiCleanReportStatus.CompletedWithWarnings => LocalizationService.Get("AiCleanReportStatusCompletedWithWarnings"),
        AiCleanReportStatus.Cancelled => LocalizationService.Get("AiCleanReportStatusCancelled"),
        AiCleanReportStatus.Failed => LocalizationService.Get("AiCleanReportStatusFailed"),
        _ => status.ToString()
    };

    private static string FormatError(string message) =>
        string.Format(LocalizationService.Get("AiCleanErrorPrefix"), message);

    private static void ResetProgress(System.Windows.Controls.Primitives.RangeBase bar, TextBlock text)
    {
        bar.Value = 0;
        text.Text = "0%";
    }

    private Brush ResolveBrush(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;

    // ─── Presentation-only row models (one-way data, no filesystem powers) ────

    private sealed class DriveRow : INotifyPropertyChanged
    {
        private bool _isSelected;

        public DriveRow(AiCleanDriveInfo drive)
        {
            RootPath = drive.RootPath;
            Title = drive.DisplayName;
            IsAvailable = drive.IsAvailable;
            bool hasCapacity = drive.IsAvailable && drive.TotalBytes > 0;

            string type = drive.DriveType.ToString();
            Subtitle = string.IsNullOrWhiteSpace(drive.FileSystem)
                ? type
                : $"{type}  ·  {drive.FileSystem}";
            CapacityLine = hasCapacity
                ? $"{TargetFolderInfo.FormatBytes(drive.TotalBytes)}  ·  {TargetFolderInfo.FormatBytes(drive.FreeBytes)} {LocalizationService.Get("DriveFree")}"
                : string.Empty;

            if (drive.IsAvailable)
            {
                UnavailableLine = string.Empty;
                UnavailableVisibility = Visibility.Collapsed;
            }
            else
            {
                string reason = string.IsNullOrWhiteSpace(drive.UnavailableReason)
                    ? string.Empty
                    : $": {drive.UnavailableReason}";
                UnavailableLine = $"{LocalizationService.Get("AiCleanDriveUnavailable")}{reason}";
                UnavailableVisibility = Visibility.Visible;
            }

            BadgeText = LocalizationService.Get("DriveOsLabel");
            BadgeVisibility = drive.IsSystemDrive ? Visibility.Visible : Visibility.Collapsed;
            FreePercentText = hasCapacity ? $"{drive.FreeBytes * 100.0 / drive.TotalBytes:0}%" : "—";
            FreeLabelText = LocalizationService.Get("DriveFree");
            AccessibilityName = drive.IsAvailable
                ? $"{Title}, {CapacityLine}"
                : $"{Title}, {LocalizationService.Get("AiCleanDriveUnavailable")}";
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public string RootPath { get; }
        public string Title { get; }
        public string Subtitle { get; }
        public string CapacityLine { get; }
        public string UnavailableLine { get; }
        public Visibility UnavailableVisibility { get; }
        public string BadgeText { get; }
        public Visibility BadgeVisibility { get; }
        public string FreePercentText { get; }
        public string FreeLabelText { get; }
        public string AccessibilityName { get; }
        public bool IsAvailable { get; }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value) return;
                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }
    }

    private sealed class PlanScopeRow : INotifyPropertyChanged
    {
        private readonly Action _selectionChanged;
        private bool _isSelected;

        public PlanScopeRow(AiCleanScanScope scope, AiCleanPlanPriority? priority, Action selectionChanged)
        {
            _selectionChanged = selectionChanged;
            ScopeId = scope.ScopeId;
            Name = scope.Name;
            Category = scope.Category;
            EligibleBytes = scope.EligibleBytes;
            EligibleCount = scope.EligibleCount;
            IsSelectable = scope.EligibleCount > 0 || scope.EligibleBytes > 0;
            _isSelected = IsSelectable;

            EligibleText = TargetFolderInfo.FormatBytes(scope.EligibleBytes);
            EligibleLabel = LocalizationService.Get("AiCleanScopeEligible");

            var parts = new List<string>();
            if (EligibleCount > 0)
            {
                parts.Add($"{EligibleCount:N0} {LocalizationService.Get("AiCleanScopeEligible")}");
            }
            if (scope.ProtectedBytes > 0 || scope.ProtectedCount > 0)
            {
                parts.Add($"{TargetFolderInfo.FormatBytes(scope.ProtectedBytes)} {LocalizationService.Get("AiCleanScopeProtected")} ({scope.ProtectedCount:N0})");
            }
            if (scope.ReviewRequiredBytes > 0 || scope.ReviewRequiredCount > 0)
            {
                parts.Add($"{TargetFolderInfo.FormatBytes(scope.ReviewRequiredBytes)} {LocalizationService.Get("AiCleanScopeReview")} ({scope.ReviewRequiredCount:N0})");
            }
            StatsText = string.Join("  ·  ", parts);

            if (priority is null)
            {
                PriorityText = string.Empty;
                PriorityVisibility = Visibility.Collapsed;
            }
            else
            {
                PriorityText = $"{priority.Rank}. {priority.Reason}";
                PriorityVisibility = Visibility.Visible;
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public string ScopeId { get; }
        public string Name { get; }
        public string Category { get; }
        public long EligibleBytes { get; }
        public int EligibleCount { get; }
        public bool IsSelectable { get; }
        public string StatsText { get; }
        public string EligibleText { get; }
        public string EligibleLabel { get; }
        public string PriorityText { get; }
        public Visibility PriorityVisibility { get; }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value) return;
                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
                _selectionChanged();
            }
        }
    }

    private sealed class SkippedScopeRow
    {
        public SkippedScopeRow(string name, string reason)
        {
            Name = name;
            Reason = reason;
        }

        public string Name { get; }
        public string Reason { get; }
    }

    private sealed class ReportScopeRow
    {
        public ReportScopeRow(AiCleanScopeOutcome outcome)
        {
            Name = outcome.Name;
            Status = !outcome.Attempted
                ? LocalizationService.Get("AiCleanScopeSkipped")
                : ScopeStatusLabel(outcome.Status);

            var parts = new List<string>
            {
                $"{LocalizationService.Get("AiCleanFilesDeleted")}: {outcome.FilesDeleted:N0}",
                $"{LocalizationService.Get("AiCleanFilesRecycled")}: {outcome.FilesRecycled:N0}"
            };
            if (outcome.RecycledBytes > 0)
            {
                parts.Add($"{LocalizationService.Get("AiCleanRecycled")}: {TargetFolderInfo.FormatBytes(outcome.RecycledBytes)}");
            }
            parts.Add($"{LocalizationService.Get("AiCleanFilesSkipped")}: {outcome.FilesSkipped:N0}");
            parts.Add($"{LocalizationService.Get("AiCleanFilesFailed")}: {outcome.FilesFailed:N0}");
            if (outcome.FilesRecentShielded > 0)
            {
                parts.Add($"{LocalizationService.Get("AiCleanShielded")}: {outcome.FilesRecentShielded:N0}");
            }
            if (outcome.FilesPolicyProtected > 0)
            {
                parts.Add($"{LocalizationService.Get("AiCleanPolicyProtected")}: {outcome.FilesPolicyProtected:N0}");
            }
            if (outcome.FilesInUseLocked > 0)
            {
                parts.Add($"{LocalizationService.Get("AiCleanInUse")}: {outcome.FilesInUseLocked:N0}");
            }
            Details = string.Join("  ·  ", parts);

            Error = outcome.ErrorMessage ?? string.Empty;
            ErrorVisibility = string.IsNullOrWhiteSpace(outcome.ErrorMessage)
                ? Visibility.Collapsed
                : Visibility.Visible;
            ReclaimedText = TargetFolderInfo.FormatBytes(outcome.VerifiedReclaimedBytes);
            ReclaimedLabel = LocalizationService.Get("AiCleanVerifiedReclaimed");
        }

        public string Name { get; }
        public string Status { get; }
        public string Details { get; }
        public string Error { get; }
        public Visibility ErrorVisibility { get; }
        public string ReclaimedText { get; }
        public string ReclaimedLabel { get; }
    }
}
