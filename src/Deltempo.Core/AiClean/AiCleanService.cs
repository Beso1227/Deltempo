using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Core.Cleaning;
using WinTempCleaner.Core.Discovery;
using WinTempCleaner.Core.Safety;
using WinTempCleaner.Models;
using WinTempCleaner.Services;

namespace WinTempCleaner.Core.AiClean;

/// <summary>
/// Orchestrator for AI Clean: read-only deterministic scan, optional grounded AI
/// narration, mandatory validated confirmation, execution through the existing
/// CleanerService/CleanupPlanner/CleanupExecutor pipeline, and truthful report persistence.
///
/// AI output is advisory text/rank only. It is never allowed to add scopes, paths,
/// planned actions, or measurements.
/// </summary>
public sealed class AiCleanService : IAiCleanService
{
    public static readonly TimeSpan DefaultGreetingBudget = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan DefaultNarrationTimeout = TimeSpan.FromSeconds(20);

    /// <summary>
    /// True while any AI Clean scan or execution is holding the shared
    /// <see cref="CleanupRunCoordinator"/> slot. AutoClean reads the same slot, so the two
    /// cleanup paths are mutually exclusive through one atomic gate.
    /// </summary>
    public static bool IsRunning => CleanupRunCoordinator.IsRunning(CleanupRunKind.AiClean);

    private readonly Func<IReadOnlyList<AiCleanDriveInfo>> _driveProvider;
    private readonly Func<IReadOnlyList<TargetFolderInfo>> _targetProvider;
    private readonly Func<CancellationToken, Task<IReadOnlyList<TargetFolderInfo>>>? _dynamicTargetLoader;
    private readonly Func<AiCleanAiSettings> _settingsProvider;
    private readonly IAiCleanCompletionClient _aiClient;
    private readonly AiCleanReportStore _reportStore;
    private readonly Func<bool> _externalBusyPredicate;
    private readonly Func<string, long?> _freeSpaceProbe;
    private readonly TimeSpan _greetingBudget;
    private readonly TimeSpan _narrationTimeout;

    /// <summary>
    /// Test-only seam: when set, replaces the <see cref="CleanerService"/> call for one
    /// confirmed scope so failure/warning branches can be exercised deterministically.
    /// Production leaves this null and always executes through a fresh CleanerService.
    /// </summary>
    internal Func<TargetFolderInfo, string, IReadOnlySet<string>, bool, CancellationToken, Task>? ScopeExecutor { get; set; }

    public AiCleanService(
        Func<IReadOnlyList<AiCleanDriveInfo>>? driveProvider = null,
        Func<IReadOnlyList<TargetFolderInfo>>? targetProvider = null,
        Func<AiCleanAiSettings>? settingsProvider = null,
        IAiCleanCompletionClient? aiClient = null,
        AiCleanReportStore? reportStore = null,
        Func<bool>? externalBusyPredicate = null,
        TimeSpan? greetingBudget = null,
        TimeSpan? narrationTimeout = null,
        Func<CancellationToken, Task<IReadOnlyList<TargetFolderInfo>>>? dynamicTargetLoader = null,
        Func<string, long?>? freeSpaceProbe = null)
    {
        _driveProvider = driveProvider ?? ReadMeasuredReadyDrives;
        _targetProvider = targetProvider ?? (() => CleanerService.GetDefaultTargets());
        // Dynamic user/built-in rulepack scopes are appended only for the default production
        // target list (or when a loader is injected explicitly). A test that injects its own
        // targetProvider stays deterministic and never reads the real rulepack directories.
        if (dynamicTargetLoader is not null)
        {
            _dynamicTargetLoader = dynamicTargetLoader;
        }
        else if (targetProvider is null)
        {
            _dynamicTargetLoader = async token =>
                await CleanerService.LoadDynamicRulepackTargetsAsync(token).ConfigureAwait(false);
        }
        _settingsProvider = settingsProvider ?? (() => AiCleanAiSettings.FromSettings(SettingsService.Current));
        _aiClient = aiClient ?? new AiProviderCompletionClient();
        _reportStore = reportStore ?? new AiCleanReportStore();
        _externalBusyPredicate = externalBusyPredicate ?? (() => false);
        _freeSpaceProbe = freeSpaceProbe ?? TryGetFreeBytes;
        _greetingBudget = greetingBudget is { } greeting && greeting > TimeSpan.Zero
            ? greeting
            : DefaultGreetingBudget;
        _narrationTimeout = narrationTimeout is { } narration && narration > TimeSpan.Zero
            ? narration
            : DefaultNarrationTimeout;
    }

    /// <summary>Returns measured facts for every ready fixed/removable drive.</summary>
    public async Task<IReadOnlyList<AiCleanDriveInfo>> GetDrivesAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return await Task.Run(() => _driveProvider(), ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Read-only deterministic scan of filesystem-backed cleaning scopes on one volume.
    /// No execute call is made; files on disk are never modified.
    /// </summary>
    public async Task<AiCleanScanResult> ScanAsync(
        string volumeRoot,
        Action<AiCleanProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (!VolumeScopeFilter.TryNormalizeVolumeRoot(volumeRoot, out string root))
        {
            throw new ArgumentException(
                LocalizationService.Get("AiCleanErrorDriveRootRequired"), nameof(volumeRoot));
        }

        if (!TryEnterRun(out CleanupRunLease lease, out string busyError))
        {
            throw new InvalidOperationException(busyError);
        }

        try
        {
            ThrowIfExternallyBusy();
            ct.ThrowIfCancellationRequested();

            IReadOnlyList<AiCleanDriveInfo> drives = await Task.Run(() => _driveProvider(), ct).ConfigureAwait(false);
            AiCleanDriveInfo? drive = drives.FirstOrDefault(d =>
                VolumeScopeFilter.TryNormalizeVolumeRoot(d.RootPath, out string driveRoot) &&
                string.Equals(driveRoot, root, StringComparison.OrdinalIgnoreCase));

            if (drive is null)
            {
                throw new InvalidOperationException(LocalizationService.Get("AiCleanErrorDriveUnavailable"));
            }

            if (!drive.IsAvailable)
            {
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(drive.UnavailableReason)
                    ? LocalizationService.Get("AiCleanErrorDriveUnavailable")
                    : drive.UnavailableReason);
            }

            AiCleanAiSettings settings = _settingsProvider() ?? new AiCleanAiSettings();
            var targets = new List<TargetFolderInfo>();
            targets.AddRange((_targetProvider() ?? Array.Empty<TargetFolderInfo>()).Where(t => t is not null));
            if (_dynamicTargetLoader is { } dynamicLoader)
            {
                try
                {
                    IReadOnlyList<TargetFolderInfo> dynamicTargets =
                        await dynamicLoader(ct).ConfigureAwait(false) ?? Array.Empty<TargetFolderInfo>();
                    var knownIds = new HashSet<string>(
                        targets.Where(t => t is not null).Select(t => t.Id),
                        StringComparer.OrdinalIgnoreCase);
                    foreach (TargetFolderInfo dynamicTarget in dynamicTargets)
                    {
                        if (dynamicTarget is null || string.IsNullOrWhiteSpace(dynamicTarget.Id))
                        {
                            continue;
                        }

                        if (knownIds.Add(dynamicTarget.Id))
                        {
                            targets.Add(dynamicTarget);
                        }
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Trace.WriteLine($"[AI Clean] Dynamic rulepack target loading failed: {ex.Message}");
                }
            }

            var scopes = new List<AiCleanScanScope>();
            var skipped = new List<AiCleanSkippedScope>();
            int total = targets.Count;
            int processed = 0;

            progress?.Invoke(new AiCleanProgress(
                AiCleanStage.Agent, 0, total, string.Empty,
                LocalizationService.Get("AiCleanProgressScanning"), 0));

            foreach (TargetFolderInfo target in targets)
            {
                ct.ThrowIfCancellationRequested();
                processed++;

                string? skipReason = GetSkipReason(target, root);
                if (skipReason is not null)
                {
                    skipped.Add(new AiCleanSkippedScope(target.Id, target.Name, skipReason));
                    ReportScopeProgress(progress, processed, total, target.Name);
                    continue;
                }

                List<string> resolved;
                try
                {
                    resolved = CleanerService.ResolveDirectoriesForFolderPublic(target);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Trace.WriteLine($"[AI Clean] Resolve failed for '{target.Id}': {ex.Message}");
                    skipped.Add(new AiCleanSkippedScope(
                        target.Id, target.Name, LocalizationService.Get("AiCleanSkipNoLocations")));
                    ReportScopeProgress(progress, processed, total, target.Name);
                    continue;
                }

                List<string> filtered = VolumeScopeFilter.FilterDirectoriesForVolume(resolved, root);
                if (filtered.Count == 0)
                {
                    string reason = resolved.Count == 0
                        ? LocalizationService.Get("AiCleanSkipNoLocations")
                        : LocalizationService.Get("AiCleanSkipOffVolume");
                    skipped.Add(new AiCleanSkippedScope(target.Id, target.Name, reason));
                    ReportScopeProgress(progress, processed, total, target.Name);
                    continue;
                }

                TargetFolderInfo scanTarget = CopyTargetForScan(target, filtered);
                // GetSkipReason above already excluded every target that does not support the
                // 24-hour shield, so scanning always applies the shield unconditionally.
                CleanupPlan plan = CleanupPlanner.CreatePlan(
                    scopeId: scanTarget.Id,
                    scopeName: scanTarget.Name,
                    directories: filtered,
                    category: scanTarget.Category,
                    apply24HourShield: true,
                    sendToRecycleBin: settings.SendToRecycleBin,
                    ct: ct,
                    volumeRoot: root);

                ct.ThrowIfCancellationRequested();

                scopes.Add(new AiCleanScanScope
                {
                    Target = scanTarget,
                    Plan = plan
                });

                ReportScopeProgress(progress, processed, total, target.Name);
            }

            progress?.Invoke(new AiCleanProgress(
                AiCleanStage.Agent, total, total, string.Empty,
                LocalizationService.Get("AiCleanProgressScanComplete"), 1));

            return new AiCleanScanResult
            {
                VolumeRoot = root,
                Drive = drive,
                ScannedUtc = DateTime.UtcNow,
                SafetyShieldEnabled = true,
                SendToRecycleBin = settings.SendToRecycleBin,
                Scopes = scopes.ToArray(),
                SkippedScopes = skipped.ToArray()
            };
        }
        finally
        {
            lease.Dispose();
        }
    }

    /// <summary>
    /// Optional AI ranking/narration for a completed scan. Falls back to deterministic
    /// local prose whenever consent/settings are missing, the provider fails, or the
    /// response fails strict validation.
    /// </summary>
    public async Task<AiCleanNarration> RequestNarrationAsync(
        AiCleanScanResult scan,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(scan);

        AiCleanAiSettings settings = _settingsProvider() ?? new AiCleanAiSettings();
        AiCleanAiAvailability availability = settings.GetAvailability(out _);
        if (availability != AiCleanAiAvailability.Available)
        {
            AiCleanNarration local = BuildLocalNarration(scan, MapFallback(availability));
            scan.Narration = local;
            return local;
        }

        AiCleanDigest digest = AiCleanDigestBuilder.Build(scan);
        if (digest.Scopes.Count == 0)
        {
            AiCleanNarration local = BuildLocalNarration(scan, AiCleanFallbackReason.None);
            scan.Narration = local;
            return local;
        }

        // Best-effort interactive lease: never make an AI provider call while any cleanup
        // run (auto-clean or an AI Clean execution) owns the shared coordinator slot. The
        // lease is released as soon as this call returns; it is never held across idle
        // user review time. ExecuteAsync reacquires the slot for the actual mutation.
        if (!CleanupRunCoordinator.TryEnter(CleanupRunKind.AiClean, out CleanupRunLease lease))
        {
            AiCleanNarration busy = BuildLocalNarration(scan, AiCleanFallbackReason.CleanupRunning);
            scan.Narration = busy;
            return busy;
        }

        using (lease)
        {
            AiChatRequest request = AiCleanPromptBuilder.BuildNarrationRequest(settings, digest);
            try
            {
                string raw = await CompleteWithBudgetAsync(request, _narrationTimeout, ct).ConfigureAwait(false);
                IReadOnlyList<string> allowedIds = AiCleanDigestBuilder.AllowedScopeIds(digest);
                if (AiCleanResponseParser.TryParseNarration(raw, allowedIds, out AiCleanParsedNarration? parsed, out _) &&
                    parsed is not null)
                {
                    AiCleanNarration result = new()
                    {
                        Headline = parsed.Headline,
                        Narration = parsed.Narration,
                        Priorities = parsed.Priorities,
                        Provenance = AiCleanProvenance.Ai,
                        ProviderUsed = DescribeProvider(settings),
                        FallbackReason = AiCleanFallbackReason.None
                    };
                    scan.Narration = result;
                    return result;
                }

                AiCleanNarration malformed = BuildLocalNarration(scan, AiCleanFallbackReason.MalformedResponse);
                scan.Narration = malformed;
                return malformed;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                AiCleanNarration cancelled = BuildLocalNarration(scan, AiCleanFallbackReason.Cancelled);
                scan.Narration = cancelled;
                return cancelled;
            }
            catch (TimeoutException)
            {
                AiCleanNarration timeout = BuildLocalNarration(scan, AiCleanFallbackReason.Timeout);
                scan.Narration = timeout;
                return timeout;
            }
            catch (AiProviderException ex) when (ex.Kind == AiFailureKind.Timeout)
            {
                AiCleanNarration timeout = BuildLocalNarration(scan, AiCleanFallbackReason.Timeout);
                scan.Narration = timeout;
                return timeout;
            }
            catch (Exception)
            {
                AiCleanNarration failed = BuildLocalNarration(scan, AiCleanFallbackReason.ProviderFailure);
                scan.Narration = failed;
                return failed;
            }
        }
    }

    /// <summary>
    /// Optional AI greeting with a strict short budget. The local greeting is used
    /// immediately by the UI; this returns the AI text only when it arrives in time and
    /// passes validation, otherwise it returns the local fallback and the reason.
    /// </summary>
    public async Task<AiCleanGreeting> GenerateGreetingAsync(
        AiCleanGreetingContext context,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        string localText = LocalizationService.Get("AiCleanWelcomeGreeting");
        if (ct.IsCancellationRequested)
        {
            return new AiCleanGreeting(localText, AiCleanProvenance.Local, string.Empty, AiCleanFallbackReason.Cancelled);
        }

        AiCleanAiSettings settings = _settingsProvider() ?? new AiCleanAiSettings();
        AiCleanAiAvailability availability = settings.GetAvailability(out _);
        if (availability != AiCleanAiAvailability.Available)
        {
            return new AiCleanGreeting(localText, AiCleanProvenance.Local, string.Empty, MapFallback(availability));
        }

        // Best-effort interactive lease: skip the provider call entirely while a cleanup
        // sweep owns the coordinator slot, then return the deterministic local greeting.
        if (!CleanupRunCoordinator.TryEnter(CleanupRunKind.AiClean, out CleanupRunLease lease))
        {
            return new AiCleanGreeting(localText, AiCleanProvenance.Local, string.Empty, AiCleanFallbackReason.CleanupRunning);
        }

        using (lease)
        {
            try
            {
                AiChatRequest request = AiCleanPromptBuilder.BuildGreetingRequest(settings, context);
                string raw = await CompleteWithBudgetAsync(request, _greetingBudget, ct).ConfigureAwait(false);
                if (AiCleanResponseParser.TryParseGreeting(raw, out string greeting, out _))
                {
                    return new AiCleanGreeting(greeting, AiCleanProvenance.Ai, DescribeProvider(settings), AiCleanFallbackReason.None);
                }

                return new AiCleanGreeting(localText, AiCleanProvenance.Local, string.Empty, AiCleanFallbackReason.MalformedResponse);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return new AiCleanGreeting(localText, AiCleanProvenance.Local, string.Empty, AiCleanFallbackReason.Cancelled);
            }
            catch (TimeoutException)
            {
                return new AiCleanGreeting(localText, AiCleanProvenance.Local, string.Empty, AiCleanFallbackReason.Timeout);
            }
            catch (AiProviderException ex) when (ex.Kind == AiFailureKind.Timeout)
            {
                return new AiCleanGreeting(localText, AiCleanProvenance.Local, string.Empty, AiCleanFallbackReason.Timeout);
            }
            catch (Exception)
            {
                return new AiCleanGreeting(localText, AiCleanProvenance.Local, string.Empty, AiCleanFallbackReason.ProviderFailure);
            }
        }
    }

    /// <summary>
    /// Validates a user-confirmed scope selection against the scan allowlist and volume
    /// containment and returns an immutable confirmed plan. AI output cannot influence
    /// anything here beyond the advisory narration attached to the scan.
    /// </summary>
    public AiCleanPlanValidationResult ConfirmPlan(AiCleanScanResult scan, IEnumerable<string>? selectedScopeIds)
    {
        if (scan is null)
        {
            return AiCleanPlanValidationResult.Invalid(LocalizationService.Get("AiCleanErrorScanRequired"));
        }

        if (!VolumeScopeFilter.TryNormalizeVolumeRoot(scan.VolumeRoot, out string root))
        {
            return AiCleanPlanValidationResult.Invalid(LocalizationService.Get("AiCleanErrorVolumeRootInvalid"));
        }

        if (!scan.SafetyShieldEnabled)
        {
            return AiCleanPlanValidationResult.Invalid(LocalizationService.Get("AiCleanErrorShieldRequired"));
        }

        if (!TryIndexScannedScopes(scan, root, out Dictionary<string, AiCleanScanScope> scanById, out string scanError))
        {
            return AiCleanPlanValidationResult.Invalid(scanError);
        }

        if (selectedScopeIds is null)
        {
            return AiCleanPlanValidationResult.Invalid(LocalizationService.Get("AiCleanErrorSelectScope"));
        }

        List<string> rawIds = selectedScopeIds.ToList();
        if (rawIds.Count == 0)
        {
            return AiCleanPlanValidationResult.Invalid(LocalizationService.Get("AiCleanErrorSelectScope"));
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var selected = new List<AiCleanScanScope>();
        foreach (string? rawId in rawIds)
        {
            string id = rawId?.Trim() ?? string.Empty;
            if (id.Length == 0)
            {
                return AiCleanPlanValidationResult.Invalid(LocalizationService.Get("AiCleanErrorEmptyScopeId"));
            }

            if (!seen.Add(id))
            {
                return AiCleanPlanValidationResult.Invalid(string.Format(
                    LocalizationService.Get("AiCleanErrorScopeDuplicate"), id));
            }

            if (!scanById.TryGetValue(id, out AiCleanScanScope? scope))
            {
                return AiCleanPlanValidationResult.Invalid(string.Format(
                    LocalizationService.Get("AiCleanErrorScopeNotInPlan"), id));
            }

            selected.Add(scope);
        }

        if (!TryCollectAllowedRoots(selected, root, out List<string> allowedRoots, out string rootError))
        {
            return AiCleanPlanValidationResult.Invalid(rootError);
        }

        string fingerprint = ComputeFingerprint(root, selected, scan.SafetyShieldEnabled, scan.SendToRecycleBin);
        var plan = new AiCleanConfirmedPlan(
            volumeRoot: root,
            drive: scan.Drive,
            confirmedUtc: DateTime.UtcNow,
            scopes: selected.ToArray(),
            allowedRoots: allowedRoots.ToArray(),
            fingerprint: fingerprint,
            safetyShieldEnabled: scan.SafetyShieldEnabled,
            sendToRecycleBin: scan.SendToRecycleBin,
            narration: scan.Narration,
            scannedDiscoveredBytes: scan.DiscoveredBytes,
            scannedDiscoveredCount: scan.DiscoveredCount,
            scannedEligibleBytes: scan.EligibleBytes,
            scannedEligibleCount: scan.EligibleCount,
            scannedProtectedBytes: scan.ProtectedBytes,
            scannedReviewRequiredBytes: scan.ReviewRequiredBytes,
            scannedUnknownBytes: scan.UnknownBytes);

        return new AiCleanPlanValidationResult(true, plan, null);
    }

    /// <summary>
    /// Revalidates a confirmed plan before execution (containment, allowlist, shield,
    /// fingerprint). A forged or drifted plan fails closed and no scope is executed.
    /// </summary>
    public bool ValidateConfirmedPlan(AiCleanConfirmedPlan plan, out string error)
    {
        error = string.Empty;
        if (plan is null)
        {
            error = LocalizationService.Get("AiCleanErrorPlanRequired");
            return false;
        }

        if (!VolumeScopeFilter.TryNormalizeVolumeRoot(plan.VolumeRoot, out string root) ||
            !string.Equals(root, plan.VolumeRoot, StringComparison.OrdinalIgnoreCase))
        {
            error = LocalizationService.Get("AiCleanErrorPlanRootInvalid");
            return false;
        }

        if (!plan.SafetyShieldEnabled)
        {
            error = LocalizationService.Get("AiCleanErrorShieldRequired");
            return false;
        }

        if (plan.Scopes.Count == 0)
        {
            error = LocalizationService.Get("AiCleanErrorPlanNoScopes");
            return false;
        }

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (AiCleanScanScope scope in plan.Scopes)
        {
            if (scope is null || !IsScopeEligibleForVolume(scope, root, out error))
            {
                if (string.IsNullOrEmpty(error)) error = LocalizationService.Get("AiCleanErrorScopeInvalid");
                return false;
            }

            if (!ids.Add(scope.ScopeId))
            {
                error = string.Format(
                    LocalizationService.Get("AiCleanErrorPlanDuplicateScope"), scope.ScopeId);
                return false;
            }
        }

        if (!TryCollectAllowedRoots(plan.Scopes, root, out List<string> allowedRoots, out error))
        {
            return false;
        }

        if (!allowedRoots.SequenceEqual(plan.AllowedRoots, StringComparer.OrdinalIgnoreCase))
        {
            error = LocalizationService.Get("AiCleanErrorPlanRootsMismatch");
            return false;
        }

        string fingerprint = ComputeFingerprint(root, plan.Scopes, plan.SafetyShieldEnabled, plan.SendToRecycleBin);
        if (!string.Equals(fingerprint, plan.Fingerprint, StringComparison.Ordinal))
        {
            error = LocalizationService.Get("AiCleanErrorPlanFingerprintMismatch");
            return false;
        }

        return true;
    }

    /// <summary>
    /// Executes only the scopes in a validated, confirmed plan through the existing
    /// CleanerService pipeline. Attempts to persist a truthful report (including for
    /// cancelled or failed runs) and surfaces any persistence failure on the returned
    /// report's <see cref="AiCleanReport.PersistenceError"/> field.
    /// </summary>
    public async Task<AiCleanReport> ExecuteAsync(
        AiCleanConfirmedPlan confirmedPlan,
        Action<AiCleanProgress>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(confirmedPlan);

        if (!ValidateConfirmedPlan(confirmedPlan, out string validationError))
        {
            throw new InvalidOperationException(validationError);
        }

        if (!TryEnterRun(out CleanupRunLease lease, out string busyError))
        {
            throw new InvalidOperationException(busyError);
        }

        try
        {
            ThrowIfExternallyBusy();
            VolumeScopeFilter.TryNormalizeVolumeRoot(confirmedPlan.VolumeRoot, out string root);

            AiCleanAiSettings settings = _settingsProvider() ?? new AiCleanAiSettings();
            if (settings.SendToRecycleBin != confirmedPlan.SendToRecycleBin)
            {
                throw new InvalidOperationException(
                    LocalizationService.Get("AiCleanErrorRecycleSettingChanged"));
            }

            var stopwatch = Stopwatch.StartNew();
            DateTime startedUtc = DateTime.UtcNow;
            long? freeBefore = _freeSpaceProbe(root);
            var outcomes = new List<AiCleanScopeOutcome>();
            bool wasCancelled = false;
            string? runError = null;
            int totalScopes = confirmedPlan.Scopes.Count;

            for (int i = 0; i < totalScopes; i++)
            {
                AiCleanScanScope scope = confirmedPlan.Scopes[i];
                if (ct.IsCancellationRequested)
                {
                    wasCancelled = true;
                    break;
                }

                progress?.Invoke(new AiCleanProgress(
                    AiCleanStage.Clean,
                    i,
                    totalScopes,
                    scope.Name,
                    scope.Name,
                    totalScopes == 0 ? 0 : (double)i / totalScopes));

                TargetFolderInfo executable = CreateExecutableTarget(scope);
                var confirmedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var confirmedActions = new Dictionary<string, PlannedFileAction>(StringComparer.OrdinalIgnoreCase);
                foreach (PlannedFileAction action in scope.Plan.Actions)
                {
                    // Keep every confirmed action so execution can report skipped/protected
                    // items truthfully, but pin each path to its confirmed decision so a
                    // time-sensitive reclassification (e.g. 24h shield elapsing) can never
                    // promote a skipped file into a deletion.
                    string canonicalAction = PathSecurity.NormalizeCanonicalPath(action.FilePath);
                    if (!string.IsNullOrEmpty(canonicalAction))
                    {
                        confirmedPaths.Add(canonicalAction);
                        confirmedActions[canonicalAction] = action;
                    }
                }

                AiCleanScopeOutcome outcome;
                try
                {
                    await ExecuteScopeAsync(
                        executable,
                        root,
                        confirmedPaths,
                        confirmedActions,
                        confirmedPlan.SendToRecycleBin,
                        ct).ConfigureAwait(false);

                    CleanupTransactionResult? tx = executable.LastTransactionResult;
                    bool txCancelled = tx?.WasCancelled ?? false;
                    if (txCancelled)
                    {
                        wasCancelled = true;
                    }

                    outcome = BuildOutcome(scope, executable, attempted: true, cancelled: txCancelled, error: null);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    wasCancelled = true;
                    outcome = BuildOutcome(scope, executable, attempted: true, cancelled: true, error: null);
                }
                catch (Exception ex)
                {
                    Trace.WriteLine($"[AI Clean] Scope '{scope.ScopeId}' failed: {ex}");
                    runError = BuildScopeFailureMessage(scope.ScopeId, ex);
                    outcome = BuildOutcome(scope, executable, attempted: true, cancelled: false, error: runError);
                    outcomes.Add(outcome);
                    break;
                }

                outcomes.Add(outcome);
                progress?.Invoke(new AiCleanProgress(
                    AiCleanStage.Clean,
                    i + 1,
                    totalScopes,
                    scope.Name,
                    scope.Name,
                    totalScopes == 0 ? 1 : (double)(i + 1) / totalScopes));

                if (wasCancelled)
                {
                    break;
                }
            }

            for (int i = outcomes.Count; i < totalScopes; i++)
            {
                outcomes.Add(new AiCleanScopeOutcome
                {
                    ScopeId = confirmedPlan.Scopes[i].ScopeId,
                    Name = confirmedPlan.Scopes[i].Name,
                    Category = confirmedPlan.Scopes[i].Category,
                    Attempted = false,
                    Completed = false,
                    PlannedEligibleBytes = confirmedPlan.Scopes[i].EligibleBytes,
                    PlannedEligibleCount = confirmedPlan.Scopes[i].EligibleCount,
                    Status = AiCleanScopeStatus.NotStarted,
                    StatusMessage = LocalizationService.Get("AiCleanScopeStatusNotStarted")
                });
            }

            long? freeAfter = _freeSpaceProbe(root);
            long? freeDelta = freeBefore.HasValue && freeAfter.HasValue
                ? freeAfter.Value - freeBefore.Value
                : null;

            stopwatch.Stop();

            int filesDeleted = outcomes.Sum(o => o.FilesDeleted);
            int filesRecycled = outcomes.Sum(o => o.FilesRecycled);
            int filesSkipped = outcomes.Sum(o => o.FilesSkipped);
            int filesFailed = outcomes.Sum(o => o.FilesFailed);
            int inUse = outcomes.Sum(o => o.FilesInUseLocked);
            int recentShielded = outcomes.Sum(o => o.FilesRecentShielded);
            int policyProtected = outcomes.Sum(o => o.FilesPolicyProtected);

            AiCleanReportStatus status;
            if (runError is not null)
            {
                status = AiCleanReportStatus.Failed;
            }
            else if (wasCancelled || ct.IsCancellationRequested)
            {
                wasCancelled = true;
                status = AiCleanReportStatus.Cancelled;
            }
            else if (filesFailed > 0 ||
                     outcomes.Any(o => o.Attempted && (!o.Completed || !string.IsNullOrWhiteSpace(o.ErrorMessage))))
            {
                status = AiCleanReportStatus.CompletedWithWarnings;
            }
            else
            {
                status = AiCleanReportStatus.Completed;
            }

            AiCleanNarration? narration = confirmedPlan.Narration;
            var report = new AiCleanReport
            {
                VolumeRoot = root,
                DriveDisplayName = confirmedPlan.Drive.DisplayName,
                DriveVolumeLabel = confirmedPlan.Drive.VolumeLabel,
                DriveFileSystem = confirmedPlan.Drive.FileSystem,
                StartedUtc = startedUtc,
                CompletedUtc = DateTime.UtcNow,
                Status = status,
                WasCancelled = wasCancelled,
                SafetyShieldEnabled = confirmedPlan.SafetyShieldEnabled,
                SendToRecycleBin = confirmedPlan.SendToRecycleBin,
                ScannedDiscoveredBytes = confirmedPlan.ScannedDiscoveredBytes,
                ScannedDiscoveredCount = confirmedPlan.ScannedDiscoveredCount,
                ScannedEligibleBytes = confirmedPlan.ScannedEligibleBytes,
                ScannedEligibleCount = confirmedPlan.ScannedEligibleCount,
                ScannedProtectedBytes = confirmedPlan.ScannedProtectedBytes,
                ScannedReviewRequiredBytes = confirmedPlan.ScannedReviewRequiredBytes,
                ScannedUnknownBytes = confirmedPlan.ScannedUnknownBytes,
                SelectedEligibleBytes = confirmedPlan.SelectedEligibleBytes,
                SelectedEligibleCount = confirmedPlan.SelectedEligibleCount,
                SelectedProtectedBytes = confirmedPlan.SelectedProtectedBytes,
                SelectedReviewRequiredBytes = confirmedPlan.SelectedReviewRequiredBytes,
                VerifiedReclaimedBytes = outcomes.Sum(o => o.VerifiedReclaimedBytes),
                RecycledBytes = outcomes.Sum(o => o.RecycledBytes),
                FilesDeleted = filesDeleted,
                FilesRecycled = filesRecycled,
                FilesSkipped = filesSkipped,
                FilesFailed = filesFailed,
                TotalFilesInUse = inUse,
                TotalFilesRecentShielded = recentShielded,
                TotalFilesPolicyProtected = policyProtected,
                VolumeFreeSpaceBeforeBytes = freeBefore,
                VolumeFreeSpaceAfterBytes = freeAfter,
                VolumeFreeSpaceDeltaBytes = freeDelta,
                VolumeFreeSpaceError = freeBefore.HasValue && freeAfter.HasValue
                    ? null
                    : LocalizationService.Get("AiCleanVolumeFreeSpaceError"),
                ElapsedMilliseconds = stopwatch.ElapsedMilliseconds,
                Scopes = outcomes,
                AiProvenance = narration?.Provenance ?? AiCleanProvenance.Local,
                AiProviderUsed = narration?.ProviderUsed ?? string.Empty,
                AiFallbackReason = narration?.FallbackReason ?? AiCleanFallbackReason.None,
                AiHeadline = narration?.Headline,
                AiNarration = narration?.Narration,
                ErrorMessage = runError
            };

            AiCleanReportSaveResult saveResult = _reportStore.Save(report);
            if (!saveResult.Success)
            {
                Trace.WriteLine($"[AI Clean] Report persistence failed: {saveResult.Error}");
            }

            progress?.Invoke(new AiCleanProgress(
                AiCleanStage.Report,
                totalScopes,
                totalScopes,
                string.Empty,
                LocalizationService.Get("AiCleanProgressReportReady"),
                1));

            return await Task.FromResult(report).ConfigureAwait(false);
        }
        finally
        {
            lease.Dispose();
        }
    }

    private async Task ExecuteScopeAsync(
        TargetFolderInfo executable,
        string root,
        IReadOnlySet<string> confirmedPaths,
        IReadOnlyDictionary<string, PlannedFileAction> confirmedActions,
        bool sendToRecycleBin,
        CancellationToken ct)
    {
        if (ScopeExecutor is { } executor)
        {
            await executor(executable, root, confirmedPaths, sendToRecycleBin, ct).ConfigureAwait(false);
            return;
        }

        var cleaner = new CleanerService();
        await cleaner.CleanFolderAsync(
            executable,
            safeMode24Hours: true,
            logAction: (_, _) => { },
            progressReport: _ => { },
            ct,
            root,
            confirmedFilePaths: confirmedPaths,
            sendToRecycleBinOverride: sendToRecycleBin,
            confirmedActions: confirmedActions).ConfigureAwait(false);
    }

    private static string BuildScopeFailureMessage(string scopeId, Exception ex)
    {
        string detail = SanitizeFailureDetail(ex.Message);
        return string.IsNullOrEmpty(detail)
            ? string.Format(
                LocalizationService.Get("AiCleanScopeFailure"), scopeId, ex.GetType().Name)
            : string.Format(
                LocalizationService.Get("AiCleanScopeFailureDetail"), scopeId, ex.GetType().Name, detail);
    }

    private static string SanitizeFailureDetail(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(message.Length);
        foreach (char c in message)
        {
            builder.Append(char.IsControl(c) ? ' ' : c);
        }

        // Redact drive/UNC/relative path fragments and file-like tokens so persisted
        // failure reports never carry user paths or file names.
        string cleaned = System.Text.RegularExpressions.Regex.Replace(
            builder.ToString(),
            @"(?:[A-Za-z]:[^\s""']*|\\\\[^\s""']*|[^\s""']*[\\/][^\s""']*|[^\s""']+\.[A-Za-z0-9]{1,8}\b)",
            "[redacted]",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        cleaned = System.Text.RegularExpressions.Regex.Replace(cleaned, @"\s+", " ").Trim();
        if (cleaned.Length > 160)
        {
            cleaned = cleaned[..160].TrimEnd() + "...";
        }

        return cleaned;
    }

    private static void ReportScopeProgress(Action<AiCleanProgress>? progress, int processed, int total, string scopeName)
    {
        if (progress is null)
        {
            return;
        }

        double fraction = total <= 0 ? 1 : (double)processed / total;
        progress(new AiCleanProgress(AiCleanStage.Agent, processed, total, scopeName, scopeName, fraction));
    }

    private static string? GetSkipReason(TargetFolderInfo target, string canonicalRoot)
    {
        if (CleaningScopePolicy.IsNonVolumeFolderScope(target))
        {
            return LocalizationService.Get("AiCleanSkipSpecial");
        }

        if (!target.IsSafeModeEligible)
        {
            return LocalizationService.Get("AiCleanSkipUnshielded");
        }

        if (!target.HasAccess)
        {
            return LocalizationService.Get("AiCleanSkipAdmin");
        }

        return null;
    }

    private static TargetFolderInfo CopyTargetForScan(TargetFolderInfo source, List<string> directories)
    {
        return new TargetFolderInfo
        {
            Id = source.Id,
            Name = source.Name,
            Category = source.Category,
            CategoryColor = source.CategoryColor,
            Description = source.Description,
            FolderPath = source.FolderPath,
            IconGlyph = source.IconGlyph,
            IsSpecialShellTarget = source.IsSpecialShellTarget,
            IsSafeModeEligible = source.IsSafeModeEligible,
            IsOrphanedAppFolder = source.IsOrphanedAppFolder,
            RequiresAdmin = source.RequiresAdmin,
            HasAccess = source.HasAccess,
            SafetyBadge = source.SafetyBadge,
            SafetyBadgeColor = source.SafetyBadgeColor,
            IrreversibleWarning = source.IrreversibleWarning,
            ResolvedDirectoriesOverride = directories.ToList()
        };
    }

    private static TargetFolderInfo CreateExecutableTarget(AiCleanScanScope scope)
    {
        TargetFolderInfo source = scope.Target;
        return new TargetFolderInfo
        {
            Id = source.Id,
            Name = source.Name,
            Category = source.Category,
            CategoryColor = source.CategoryColor,
            Description = source.Description,
            FolderPath = source.FolderPath,
            IconGlyph = source.IconGlyph,
            IsSpecialShellTarget = false,
            IsSafeModeEligible = source.IsSafeModeEligible,
            IsOrphanedAppFolder = false,
            RequiresAdmin = source.RequiresAdmin,
            HasAccess = source.HasAccess,
            SafetyBadge = source.SafetyBadge,
            SafetyBadgeColor = source.SafetyBadgeColor,
            ResolvedDirectoriesOverride = scope.ResolvedDirectories.ToList()
        };
    }

    private static AiCleanScopeOutcome BuildOutcome(
        AiCleanScanScope scope,
        TargetFolderInfo executable,
        bool attempted,
        bool cancelled,
        string? error)
    {
        CleanupTransactionResult? tx = executable.LastTransactionResult;
        bool txCancelled = cancelled || (tx?.WasCancelled ?? false);
        bool completed = attempted && !txCancelled && error is null && tx is not null;

        int filesFailed = tx?.FailedCount ?? 0;
        AiCleanScopeStatus scopeStatus;
        if (error is not null)
        {
            scopeStatus = AiCleanScopeStatus.Failed;
        }
        else if (!attempted)
        {
            scopeStatus = AiCleanScopeStatus.NotStarted;
        }
        else if (txCancelled)
        {
            scopeStatus = AiCleanScopeStatus.Cancelled;
        }
        else if (completed)
        {
            scopeStatus = filesFailed > 0
                ? AiCleanScopeStatus.CompletedWithWarnings
                : AiCleanScopeStatus.Completed;
        }
        else
        {
            scopeStatus = AiCleanScopeStatus.Stopped;
        }

        string status = LocalizationService.Get(ScopeStatusKey(scopeStatus));

        return new AiCleanScopeOutcome
        {
            ScopeId = scope.ScopeId,
            Name = scope.Name,
            Category = scope.Category,
            Attempted = attempted,
            Completed = completed,
            PlannedEligibleBytes = scope.EligibleBytes,
            PlannedEligibleCount = scope.EligibleCount,
            VerifiedReclaimedBytes = tx?.TotalFreedBytes ?? 0,
            RecycledBytes = tx?.RecycledBytes ?? 0,
            FilesDeleted = tx?.DeletedCount ?? 0,
            FilesRecycled = tx?.RecycledCount ?? 0,
            FilesSkipped = (tx?.SkippedCount ?? 0) + (tx?.ReviewRequiredCount ?? 0) + (tx?.UnknownCount ?? 0),
            FilesFailed = filesFailed,
            FilesInUseLocked = tx?.InUseLockedCount ?? 0,
            FilesRecentShielded = tx?.RecentShieldedCount ?? 0,
            FilesPolicyProtected = tx?.PolicyProtectedCount ?? 0,
            Status = scopeStatus,
            StatusMessage = status,
            ErrorMessage = error
        };
    }

    private static string ScopeStatusKey(AiCleanScopeStatus status) => status switch
    {
        AiCleanScopeStatus.Completed => "AiCleanReportStatusCompleted",
        AiCleanScopeStatus.CompletedWithWarnings => "AiCleanScopeStatusCompletedWithWarnings",
        AiCleanScopeStatus.Cancelled => "AiCleanReportStatusCancelled",
        AiCleanScopeStatus.Failed => "AiCleanReportStatusFailed",
        AiCleanScopeStatus.Stopped => "AiCleanScopeStatusStopped",
        _ => "AiCleanScopeStatusNotStarted"
    };

    private static AiCleanNarration BuildLocalNarration(AiCleanScanResult scan, AiCleanFallbackReason reason)
    {
        bool noScopes = scan.Scopes.Count == 0;
        string headline = LocalizationService.Get("AiCleanLocalHeadline");
        string narration = LocalizationService.Get(noScopes ? "AiCleanLocalNarrationNoScopes" : "AiCleanLocalNarration");

        var priorities = noScopes
            ? Array.Empty<AiCleanPlanPriority>()
            : scan.Scopes
                .Where(s => s.EligibleBytes > 0)
                .OrderByDescending(s => s.EligibleBytes)
                .ThenBy(s => s.ScopeId, StringComparer.OrdinalIgnoreCase)
                .Take(5)
                .Select((s, index) => new AiCleanPlanPriority(
                    s.ScopeId,
                    index + 1,
                    LocalizationService.Get("AiCleanLocalPriorityReason")))
                .ToArray();

        return new AiCleanNarration
        {
            Headline = headline,
            Narration = narration,
            Priorities = priorities,
            Provenance = AiCleanProvenance.Local,
            ProviderUsed = string.Empty,
            FallbackReason = reason
        };
    }

    private static AiCleanFallbackReason MapFallback(AiCleanAiAvailability availability) => availability switch
    {
        AiCleanAiAvailability.Disabled => AiCleanFallbackReason.Disabled,
        AiCleanAiAvailability.ConsentRequired => AiCleanFallbackReason.ConsentRequired,
        AiCleanAiAvailability.BuiltInProvider => AiCleanFallbackReason.BuiltInProvider,
        AiCleanAiAvailability.InvalidSettings => AiCleanFallbackReason.InvalidSettings,
        _ => AiCleanFallbackReason.None
    };

    private static string DescribeProvider(AiCleanAiSettings settings)
    {
        string provider = string.IsNullOrWhiteSpace(settings.Provider) ? "BuiltIn" : settings.Provider.Trim();
        string model = AiModelCatalog.ResolveModelId(provider, settings.ModelName);
        return string.IsNullOrWhiteSpace(model) ? provider : $"{provider} / {model}";
    }

    private async Task<string> CompleteWithBudgetAsync(AiChatRequest request, TimeSpan budget, CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Task<string> callTask = _aiClient.CompleteAsync(request, linked.Token);
        Task delayTask = Task.Delay(budget, linked.Token);
        Task winner = await Task.WhenAny(callTask, delayTask).ConfigureAwait(false);

        if (winner == callTask)
        {
            linked.Cancel();
            return await callTask.ConfigureAwait(false);
        }

        linked.Cancel();
        _ = callTask.ContinueWith(
            static t => { _ = t.Exception; },
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

        if (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException(ct);
        }

        throw new TimeoutException(LocalizationService.Get("AiCleanErrorAiTimeout"));
    }

    private void ThrowIfExternallyBusy()
    {
        if (_externalBusyPredicate())
        {
            throw new InvalidOperationException(LocalizationService.Get("AiCleanErrorAnotherCleanupRunning"));
        }
    }

    private static bool TryEnterRun(out CleanupRunLease lease, out string error)
    {
        // Single process-wide gate shared with AutoCleanService (CleanupRunCoordinator).
        // When the slot is busy, report which cleanup path owns it so the message stays
        // accurate for both AutoClean and a concurrent AI Clean run.
        if (!CleanupRunCoordinator.TryEnter(CleanupRunKind.AiClean, out lease))
        {
            error = CleanupRunCoordinator.IsRunning(CleanupRunKind.AutoClean)
                ? LocalizationService.Get("AiCleanErrorAnotherCleanupRunning")
                : LocalizationService.Get("AiCleanErrorBusy");
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool TryIndexScannedScopes(
        AiCleanScanResult scan,
        string canonicalRoot,
        out Dictionary<string, AiCleanScanScope> index,
        out string error)
    {
        index = new Dictionary<string, AiCleanScanScope>(StringComparer.OrdinalIgnoreCase);
        error = string.Empty;
        foreach (AiCleanScanScope scope in scan.Scopes)
        {
            if (scope is null)
            {
                error = LocalizationService.Get("AiCleanErrorScanEmptyScope");
                return false;
            }

            if (string.IsNullOrWhiteSpace(scope.ScopeId))
            {
                error = LocalizationService.Get("AiCleanErrorScanScopeNoId");
                return false;
            }

            if (!index.TryAdd(scope.ScopeId, scope))
            {
                error = string.Format(
                    LocalizationService.Get("AiCleanErrorScanDuplicateScope"), scope.ScopeId);
                return false;
            }

            if (!IsScopeEligibleForVolume(scope, canonicalRoot, out error))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsScopeEligibleForVolume(AiCleanScanScope scope, string canonicalRoot, out string error)
    {
        error = string.Empty;
        TargetFolderInfo target = scope.Target;
        if (target is null)
        {
            error = string.Format(
                LocalizationService.Get("AiCleanErrorScopeNoTarget"), scope.ScopeId);
            return false;
        }

        if (string.IsNullOrWhiteSpace(scope.ScopeId))
        {
            error = LocalizationService.Get("AiCleanErrorScannedScopeNoId");
            return false;
        }

        if (!string.Equals(scope.Plan.ScopeId, scope.ScopeId, StringComparison.OrdinalIgnoreCase))
        {
            error = string.Format(
                LocalizationService.Get("AiCleanErrorScopePlanMismatch"), scope.ScopeId);
            return false;
        }

        if (CleaningScopePolicy.IsNonVolumeFolderScope(target))
        {
            error = string.Format(
                LocalizationService.Get("AiCleanErrorScopeNotFolderTarget"), scope.ScopeId);
            return false;
        }

        if (!target.IsSafeModeEligible)
        {
            error = string.Format(
                LocalizationService.Get("AiCleanErrorScopeNoShield"), scope.ScopeId);
            return false;
        }

        if (!target.HasAccess)
        {
            error = string.Format(
                LocalizationService.Get("AiCleanErrorScopeInaccessible"), scope.ScopeId);
            return false;
        }

        IReadOnlyList<string> dirs = scope.ResolvedDirectories;
        if (dirs.Count == 0)
        {
            error = string.Format(
                LocalizationService.Get("AiCleanErrorScopeNoDirectories"), scope.ScopeId);
            return false;
        }

        foreach (string dir in dirs)
        {
            if (string.IsNullOrWhiteSpace(dir))
            {
                error = string.Format(
                    LocalizationService.Get("AiCleanErrorScopeEmptyDirectory"), scope.ScopeId);
                return false;
            }

            if (!VolumeScopeFilter.IsPathOnVolume(dir, canonicalRoot))
            {
                error = string.Format(
                    LocalizationService.Get("AiCleanErrorScopeOutsideVolume"), scope.ScopeId);
                return false;
            }

            string canonical = PathSecurity.NormalizeCanonicalPath(dir);
            if (string.IsNullOrEmpty(canonical) ||
                !string.Equals(canonical, dir, StringComparison.OrdinalIgnoreCase))
            {
                error = string.Format(
                    LocalizationService.Get("AiCleanErrorScopeNonCanonicalDirectory"), scope.ScopeId);
                return false;
            }
        }

        foreach (PlannedFileAction action in scope.Plan.Actions)
        {
            if (string.IsNullOrWhiteSpace(action.FilePath))
            {
                error = string.Format(
                    LocalizationService.Get("AiCleanErrorScopeActionNoPath"), scope.ScopeId);
                return false;
            }

            if (!VolumeScopeFilter.IsPathOnVolume(action.FilePath, canonicalRoot) ||
                !VolumeScopeFilter.IsPathInsideAnyRoot(action.FilePath, dirs))
            {
                error = string.Format(
                    LocalizationService.Get("AiCleanErrorScopeActionOutside"), scope.ScopeId);
                return false;
            }
        }

        return true;
    }

    private static bool TryCollectAllowedRoots(
        IReadOnlyList<AiCleanScanScope> scopes,
        string canonicalRoot,
        out List<string> allowedRoots,
        out string error)
    {
        allowedRoots = new List<string>();
        error = string.Empty;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (AiCleanScanScope scope in scopes)
        {
            if (!IsScopeEligibleForVolume(scope, canonicalRoot, out error))
            {
                return false;
            }

            foreach (string dir in scope.ResolvedDirectories)
            {
                string canonical = PathSecurity.NormalizeCanonicalPath(dir);
                if (string.IsNullOrEmpty(canonical) ||
                    !VolumeScopeFilter.IsPathOnVolume(canonical, canonicalRoot))
                {
                    error = string.Format(
                        LocalizationService.Get("AiCleanErrorScopeOutsideVolume"), scope.ScopeId);
                    return false;
                }

                if (seen.Add(canonical))
                {
                    allowedRoots.Add(canonical);
                }
            }
        }

        if (allowedRoots.Count == 0)
        {
            error = LocalizationService.Get("AiCleanErrorScopesNoLocations");
            return false;
        }

        return true;
    }

    private static string ComputeFingerprint(
        string canonicalRoot,
        IReadOnlyList<AiCleanScanScope> scopes,
        bool safetyShieldEnabled,
        bool sendToRecycleBin)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        StringBuilder builder = new();
        builder.Append("v2|")
            .Append(canonicalRoot.ToUpperInvariant())
            .Append('|')
            .Append(safetyShieldEnabled ? '1' : '0')
            .Append(sendToRecycleBin ? '1' : '0');

        foreach (AiCleanScanScope scope in scopes)
        {
            builder.Append("|scope|")
                .Append(scope.ScopeId.ToUpperInvariant())
                .Append('|')
                .Append(scope.Plan.Actions.Count)
                .Append('|')
                .Append(scope.Plan.DiscoveredBytes)
                .Append('|')
                .Append(scope.Plan.EligibleBytes)
                .Append('|')
                .Append(scope.Plan.ProtectedBytes)
                .Append('|')
                .Append(scope.Plan.ReviewRequiredBytes)
                .Append('|')
                .Append(scope.Plan.UnknownBytes);

            foreach (string dir in scope.ResolvedDirectories)
            {
                builder.Append("|dir|").Append(dir.ToUpperInvariant());
            }

            foreach (PlannedFileAction action in scope.Plan.Actions)
            {
                builder.Append("|action|")
                    .Append(PathSecurity.NormalizeCanonicalPath(action.FilePath).ToUpperInvariant())
                    .Append('|')
                    .Append(action.SizeBytes)
                    .Append('|')
                    .Append(action.LastModified.ToUniversalTime().Ticks)
                    .Append('|')
                    .Append((int)action.Action);
            }
        }

        hash.AppendData(Encoding.UTF8.GetBytes(builder.ToString()));
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static long? TryGetFreeBytes(string canonicalRoot)
    {
        try
        {
            var drive = new DriveInfo(canonicalRoot);
            if (!drive.IsReady)
            {
                return null;
            }

            return drive.AvailableFreeSpace;
        }
        catch
        {
            return null;
        }
    }

    private static IReadOnlyList<AiCleanDriveInfo> ReadMeasuredReadyDrives()
    {
        var results = new List<AiCleanDriveInfo>();
        string systemRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? string.Empty;
        string normalizedSystemRoot = PathSecurity.NormalizeCanonicalPath(systemRoot);

        foreach (string root in MultiDriveDetector.GetReadyDriveRoots())
        {
            string canonicalRoot = VolumeScopeFilter.TryNormalizeVolumeRoot(root, out string normalized)
                ? normalized
                : root;

            bool isSystem = !string.IsNullOrEmpty(normalizedSystemRoot) &&
                            string.Equals(canonicalRoot, normalizedSystemRoot, StringComparison.OrdinalIgnoreCase);

            try
            {
                var drive = new DriveInfo(canonicalRoot);
                bool isReady = drive.IsReady;
                DriveType driveType = drive.DriveType;
                string label = string.Empty;
                string fileSystem = string.Empty;
                long totalBytes = 0;
                long freeBytes = 0;
                string? unavailable = null;

                if (!isReady)
                {
                    unavailable = LocalizationService.Get("AiCleanErrorDriveNotReady");
                }
                else
                {
                    try { label = drive.VolumeLabel ?? string.Empty; }
                    catch { label = string.Empty; }

                    try { fileSystem = drive.DriveFormat ?? string.Empty; }
                    catch { fileSystem = string.Empty; }

                    try { totalBytes = drive.TotalSize; }
                    catch
                    {
                        unavailable = LocalizationService.Get("AiCleanErrorDriveCapacityUnavailable");
                    }

                    try { freeBytes = drive.AvailableFreeSpace; }
                    catch
                    {
                        if (unavailable is null)
                        {
                            unavailable = LocalizationService.Get("AiCleanErrorDriveFreeSpaceUnavailable");
                        }
                    }
                }

                long usedBytes = Math.Max(0, totalBytes - freeBytes);
                string display = string.IsNullOrWhiteSpace(label)
                    ? canonicalRoot.TrimEnd(Path.DirectorySeparatorChar)
                    : $"{canonicalRoot.TrimEnd(Path.DirectorySeparatorChar)} - {label}";

                results.Add(new AiCleanDriveInfo(
                    canonicalRoot,
                    display,
                    label,
                    fileSystem,
                    driveType,
                    isReady,
                    totalBytes,
                    freeBytes,
                    usedBytes,
                    isSystem,
                    unavailable));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"[AI Clean] Drive probe failed for '{root}': {ex.Message}");
                results.Add(new AiCleanDriveInfo(
                    canonicalRoot,
                    canonicalRoot.TrimEnd(Path.DirectorySeparatorChar),
                    string.Empty,
                    string.Empty,
                    DriveType.Unknown,
                    false,
                    0,
                    0,
                    0,
                    isSystem,
                    LocalizationService.Get("AiCleanErrorDriveQueryFailed")));
            }
        }

        return results
            .OrderBy(d => d.RootPath, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
