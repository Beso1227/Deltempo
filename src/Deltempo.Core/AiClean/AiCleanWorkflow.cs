using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Services;

namespace WinTempCleaner.Core.AiClean;

public enum AiCleanWorkflowOutcomeKind
{
    Completed,
    Cancelled,
    Busy,
    Error,
    Stale
}

public sealed class AiCleanScanOutcome
{
    private AiCleanScanOutcome(
        AiCleanWorkflowOutcomeKind kind,
        AiCleanScanResult? scan,
        string? errorMessage)
    {
        Kind = kind;
        Scan = scan;
        ErrorMessage = errorMessage;
    }

    public AiCleanWorkflowOutcomeKind Kind { get; }
    public AiCleanScanResult? Scan { get; }
    public string? ErrorMessage { get; }

    internal static AiCleanScanOutcome Completed(AiCleanScanResult scan) =>
        new(AiCleanWorkflowOutcomeKind.Completed, scan, null);

    internal static AiCleanScanOutcome Cancelled() =>
        new(AiCleanWorkflowOutcomeKind.Cancelled, null, null);

    internal static AiCleanScanOutcome Stale() =>
        new(AiCleanWorkflowOutcomeKind.Stale, null, null);

    internal static AiCleanScanOutcome Busy(string message) =>
        new(AiCleanWorkflowOutcomeKind.Busy, null, message);

    internal static AiCleanScanOutcome Error(string message) =>
        new(AiCleanWorkflowOutcomeKind.Error, null, message);
}

public sealed class AiCleanCleanOutcome
{
    private AiCleanCleanOutcome(
        AiCleanWorkflowOutcomeKind kind,
        AiCleanReport? report,
        string? errorMessage)
    {
        Kind = kind;
        Report = report;
        ErrorMessage = errorMessage;
    }

    public AiCleanWorkflowOutcomeKind Kind { get; }
    public AiCleanReport? Report { get; }
    public string? ErrorMessage { get; }

    internal static AiCleanCleanOutcome Completed(AiCleanReport report) =>
        new(AiCleanWorkflowOutcomeKind.Completed, report, null);

    internal static AiCleanCleanOutcome Cancelled() =>
        new(AiCleanWorkflowOutcomeKind.Cancelled, null, null);

    internal static AiCleanCleanOutcome Stale() =>
        new(AiCleanWorkflowOutcomeKind.Stale, null, null);

    internal static AiCleanCleanOutcome Busy(string message) =>
        new(AiCleanWorkflowOutcomeKind.Busy, null, message);

    internal static AiCleanCleanOutcome Error(string message) =>
        new(AiCleanWorkflowOutcomeKind.Error, null, message);
}

/// <summary>
/// Presentation-agnostic state machine for the AI Clean modal. It owns the active
/// operation generation, cancellation token, serialization gate, stage transitions,
/// confirmation gating, and shutdown waiting so the WPF code-behind only binds visuals.
///
/// Operations are serialized through one gate: a scan or clean started after a previous
/// operation was closed/cancelled waits for the previous operation to fully unwind before
/// entering the service. That removes the false "already running" error that occurred when
/// the user closed and reopened the modal while a cancelled scan was still finishing.
/// </summary>
public sealed class AiCleanWorkflow
{
    private static string BusyMessage => LocalizationService.Get("AiCleanErrorBusy");

    private readonly IAiCleanService _service;
    private readonly Func<bool> _externalBusyPredicate;
    private readonly Action<string>? _logWarning;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _taskSync = new();
    private readonly List<Task> _operationTasks = new();

    private CancellationTokenSource? _operationCts;
    private int _generation;
    private int _activeGeneration;
    private int _operationToken;
    private bool _hasActiveOperation;
    private bool _open;
    private AiCleanStage _stage = AiCleanStage.Welcome;

    public AiCleanWorkflow(
        IAiCleanService service,
        Func<bool>? externalBusyPredicate = null,
        Action<string>? logWarning = null)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _externalBusyPredicate = externalBusyPredicate ?? (() => false);
        _logWarning = logWarning;
    }

    public AiCleanStage Stage => _stage;

    /// <summary>True while an operation belonging to the current modal generation is active.</summary>
    public bool IsBusy => _hasActiveOperation && _activeGeneration == _generation;

    public AiCleanScanResult? Scan { get; private set; }
    public AiCleanConfirmedPlan? ConfirmedPlan { get; private set; }
    public AiCleanReport? Report { get; private set; }

    public event Action<AiCleanStage>? StageChanged;
    public event Action? NarrationStarted;
    public event Action<AiCleanScanResult>? ScanReady;
    public event Action<AiCleanReport>? ReportReady;

    /// <summary>Resets the modal state for a fresh open without clearing busy state of a stopping run.</summary>
    public void Open()
    {
        Cancel();
        _generation++;
        _open = true;
        Scan = null;
        ConfirmedPlan = null;
        Report = null;
        _stage = AiCleanStage.Welcome;
        StageChanged?.Invoke(AiCleanStage.Welcome);
    }

    /// <summary>
    /// Requests modal close. While a clean is executing this only cancels and returns
    /// false so the surface stays open for the truthful cancelled report.
    /// </summary>
    public bool RequestClose()
    {
        if (_stage == AiCleanStage.Clean && IsBusy)
        {
            Cancel();
            return false;
        }

        _generation++;
        _open = false;
        Cancel();
        return true;
    }

    /// <summary>Marks the modal closed after its close animation completes.</summary>
    public void CompleteClose()
    {
        _open = false;
        _stage = AiCleanStage.Welcome;
    }

    /// <summary>Marks the modal closed (for example on unload) and cancels any active work.</summary>
    public void MarkClosed()
    {
        _generation++;
        _open = false;
        Cancel();
    }

    public void Navigate(AiCleanStage stage)
    {
        if (!_open) return;
        if (_stage == stage) return;
        SetStage(stage);
    }

    public void Cancel()
    {
        try
        {
            _operationCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public Task<IReadOnlyList<AiCleanDriveInfo>> GetDrivesAsync(CancellationToken ct = default) =>
        _service.GetDrivesAsync(ct);

    public Task<AiCleanGreeting> GenerateGreetingAsync(
        AiCleanGreetingContext context,
        CancellationToken ct = default) =>
        _service.GenerateGreetingAsync(context, ct);

    /// <summary>
    /// Explicit confirmation gate: the confirmation checkbox must be checked and at least
    /// one selectable scope chosen while no operation is active.
    /// </summary>
    public bool CanStartClean(bool confirmChecked, int selectedCount) =>
        !IsBusy && confirmChecked && selectedCount > 0;

    public AiCleanPlanValidationResult ConfirmSelection(IEnumerable<string>? selectedScopeIds)
    {
        if (IsBusy)
        {
            return AiCleanPlanValidationResult.Invalid(BusyMessage);
        }

        if (Scan is null)
        {
            return AiCleanPlanValidationResult.Invalid(LocalizationService.Get("AiCleanErrorScanBeforeConfirm"));
        }

        List<string> ids = selectedScopeIds?.ToList() ?? new List<string>();
        if (ids.Count == 0)
        {
            return AiCleanPlanValidationResult.Invalid(LocalizationService.Get("AiCleanErrorSelectScope"));
        }

        AiCleanPlanValidationResult result = _service.ConfirmPlan(Scan, ids);
        if (result.IsValid && result.Plan is not null)
        {
            ConfirmedPlan = result.Plan;
        }

        return result;
    }

    public Task<AiCleanScanOutcome> ScanAsync(
        string volumeRoot,
        Action<AiCleanProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(volumeRoot))
        {
            throw new ArgumentException(
                LocalizationService.Get("AiCleanErrorDriveRootRequired"), nameof(volumeRoot));
        }

        Task<AiCleanScanOutcome> task = RunScanAsync(volumeRoot, progress, ct);
        Track(task);
        return task;
    }

    public Task<AiCleanCleanOutcome> CleanAsync(
        AiCleanConfirmedPlan confirmedPlan,
        Action<AiCleanProgress>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(confirmedPlan);
        Task<AiCleanCleanOutcome> task = RunCleanAsync(confirmedPlan, progress, ct);
        Track(task);
        return task;
    }

    /// <summary>Cancels active work and waits for it (including report persistence) to finish.</summary>
    public async Task ShutdownAsync()
    {
        Cancel();
        await WaitForOperationsAsync().ConfigureAwait(false);
    }

    public async Task WaitForOperationsAsync()
    {
        Task[] pending;
        lock (_taskSync)
        {
            pending = _operationTasks.Where(t => !t.IsCompleted).ToArray();
        }

        if (pending.Length == 0) return;

        try
        {
            await Task.WhenAll(pending).ConfigureAwait(false);
        }
        catch
        {
            // Operation outcomes carry failures; shutdown only waits for completion.
        }
    }

    private void Track(Task task)
    {
        lock (_taskSync)
        {
            _operationTasks.RemoveAll(t => t.IsCompleted);
            _operationTasks.Add(task);
        }
    }

    private async Task<AiCleanScanOutcome> RunScanAsync(
        string volumeRoot,
        Action<AiCleanProgress>? progress,
        CancellationToken ct)
    {
        if (!_open)
        {
            return AiCleanScanOutcome.Stale();
        }

        int generation = _generation;
        if (IsBusy)
        {
            return AiCleanScanOutcome.Busy(BusyMessage);
        }

        if (_externalBusyPredicate())
        {
            return AiCleanScanOutcome.Busy(BusyMessage);
        }

        int operationToken = BeginOperation(generation);
        CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _operationCts = linked;
        Scan = null;
        ConfirmedPlan = null;
        Report = null;
        SetStageIfCurrent(generation, AiCleanStage.Agent);

        bool gateTaken = false;
        try
        {
            await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(true);
            gateTaken = true;

            if (!_open || generation != _generation || linked.IsCancellationRequested)
            {
                return FinishStaleOrCancelled(generation);
            }

            try
            {
                AiCleanScanResult scan = await _service.ScanAsync(
                    volumeRoot,
                    WrapProgress(progress, generation),
                    linked.Token).ConfigureAwait(true);

                if (linked.IsCancellationRequested || generation != _generation || !_open)
                {
                    return FinishStaleOrCancelled(generation);
                }

                if (IsCurrentOpen(generation))
                {
                    NarrationStarted?.Invoke();
                }

                AiCleanNarration narration;
                try
                {
                    narration = await _service.RequestNarrationAsync(scan, linked.Token).ConfigureAwait(true);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logWarning?.Invoke($"[AI Clean] Narration fallback: {ex.Message}");
                    narration = scan.Narration ?? new AiCleanNarration
                    {
                        Headline = LocalizationService.Get("AiCleanLocalHeadline"),
                        Narration = LocalizationService.Get("AiCleanLocalNarration"),
                        Provenance = AiCleanProvenance.Local,
                        FallbackReason = AiCleanFallbackReason.ProviderFailure
                    };
                }

                // A cancelled narration can return a local fallback instead of throwing.
                // Treat cancellation as a real cancel and return to the Drive stage rather
                // than stranding the surface on Agent at 100%.
                if (linked.IsCancellationRequested || generation != _generation || !_open)
                {
                    return FinishStaleOrCancelled(generation);
                }

                scan.Narration = narration;
                Scan = scan;
                if (IsCurrentOpen(generation))
                {
                    ScanReady?.Invoke(scan);
                    SetStage(AiCleanStage.Plan);
                }

                return AiCleanScanOutcome.Completed(scan);
            }
            catch (OperationCanceledException)
            {
                if (IsCurrentOpen(generation))
                {
                    SetStageIfCurrent(generation, AiCleanStage.Drive);
                    return AiCleanScanOutcome.Cancelled();
                }

                return AiCleanScanOutcome.Stale();
            }
            catch (Exception ex)
            {
                if (IsCurrentOpen(generation))
                {
                    SetStageIfCurrent(generation, AiCleanStage.Drive);
                    return AiCleanScanOutcome.Error(ex.Message);
                }

                return AiCleanScanOutcome.Stale();
            }
        }
        finally
        {
            if (gateTaken) _gate.Release();
            if (ReferenceEquals(_operationCts, linked)) _operationCts = null;
            linked.Dispose();
            EndOperation(generation, operationToken);
        }
    }

    private async Task<AiCleanCleanOutcome> RunCleanAsync(
        AiCleanConfirmedPlan confirmedPlan,
        Action<AiCleanProgress>? progress,
        CancellationToken ct)
    {
        if (!_open)
        {
            return AiCleanCleanOutcome.Stale();
        }

        int generation = _generation;
        if (IsBusy)
        {
            return AiCleanCleanOutcome.Busy(BusyMessage);
        }

        if (_externalBusyPredicate())
        {
            return AiCleanCleanOutcome.Busy(BusyMessage);
        }

        int operationToken = BeginOperation(generation);
        CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _operationCts = linked;
        Report = null;
        SetStageIfCurrent(generation, AiCleanStage.Clean);

        bool gateTaken = false;
        try
        {
            await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(true);
            gateTaken = true;

            if (!_open || generation != _generation)
            {
                return AiCleanCleanOutcome.Stale();
            }

            if (linked.IsCancellationRequested)
            {
                SetStageIfCurrent(generation, AiCleanStage.Plan);
                return AiCleanCleanOutcome.Cancelled();
            }

            try
            {
                AiCleanReport report = await _service.ExecuteAsync(
                    confirmedPlan,
                    WrapProgress(progress, generation),
                    linked.Token).ConfigureAwait(true);

                if (generation != _generation || !_open)
                {
                    return AiCleanCleanOutcome.Stale();
                }

                Report = report;
                if (IsCurrentOpen(generation))
                {
                    ReportReady?.Invoke(report);
                    SetStage(AiCleanStage.Report);
                }

                return AiCleanCleanOutcome.Completed(report);
            }
            catch (OperationCanceledException)
            {
                if (IsCurrentOpen(generation))
                {
                    SetStageIfCurrent(generation, AiCleanStage.Plan);
                    return AiCleanCleanOutcome.Cancelled();
                }

                return AiCleanCleanOutcome.Stale();
            }
            catch (Exception ex)
            {
                if (IsCurrentOpen(generation))
                {
                    SetStageIfCurrent(generation, AiCleanStage.Plan);
                    return AiCleanCleanOutcome.Error(ex.Message);
                }

                return AiCleanCleanOutcome.Stale();
            }
        }
        finally
        {
            if (gateTaken) _gate.Release();
            if (ReferenceEquals(_operationCts, linked)) _operationCts = null;
            linked.Dispose();
            EndOperation(generation, operationToken);
        }
    }

    private int BeginOperation(int generation)
    {
        int operationToken = Interlocked.Increment(ref _operationToken);
        _activeGeneration = generation;
        _hasActiveOperation = true;
        return operationToken;
    }

    private void EndOperation(int generation, int operationToken)
    {
        if (operationToken == _operationToken)
        {
            _hasActiveOperation = false;
        }
    }

    private Action<AiCleanProgress> WrapProgress(Action<AiCleanProgress>? progress, int generation)
    {
        return p =>
        {
            if (IsCurrentOpen(generation))
            {
                progress?.Invoke(p);
            }
        };
    }

    private bool IsCurrentOpen(int generation) => _open && generation == _generation;

    private void SetStageIfCurrent(int generation, AiCleanStage stage)
    {
        if (IsCurrentOpen(generation)) SetStage(stage);
    }

    private void SetStage(AiCleanStage stage)
    {
        if (_stage == stage) return;
        _stage = stage;
        StageChanged?.Invoke(stage);
    }

    private AiCleanScanOutcome FinishStaleOrCancelled(int generation)
    {
        if (IsCurrentOpen(generation))
        {
            SetStage(AiCleanStage.Drive);
            return AiCleanScanOutcome.Cancelled();
        }

        return AiCleanScanOutcome.Stale();
    }
}
