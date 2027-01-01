using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using WinTempCleaner.Core.Diagnostics;
using WinTempCleaner.Core.Safety;
using WinTempCleaner.Models;

namespace WinTempCleaner.Core.Cleaning;

/// <summary>
/// Reasons a file was rejected during pre-deletion revalidation.
/// </summary>
public enum FileCleanupFailureReason
{
    Unknown,
    FileMissing,
    SizeChanged,
    TimestampChanged,
    PathEscapedRoot,
    ReparsePointDetected,
    ProtectedByPolicy,
    SafetyTierChanged,
    AccessDenied,
    FileChanged,
    SystemAttributeSet
}

/// <summary>
/// Two-phase execution engine with strict pre-deletion TOCTOU revalidation.
/// Verifies path canonicalization, reparse-point absence, attribute consistency,
/// size consistency, and protection policy right before every destructive action.
/// </summary>
public static class CleanupExecutor
{
    #region Native Win32 Deletion APIs

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteFileW(string lpFileName);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveDirectoryW(string lpPathName);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool MoveFileExW(string lpExistingFileName, string? lpNewFileName, uint dwFlags);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileAttributesW(string lpFileName, uint dwFileAttributes);

    private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;
    public const uint MOVEFILE_DELAY_UNTIL_REBOOT = 0x00000004;

    [StructLayout(LayoutKind.Sequential)]
    private struct FILE_DISPOSITION_INFO_EX
    {
        public uint Flags;
    }

    private const int FileDispositionInfoEx = 21;
    private const uint FILE_DISPOSITION_FLAG_DELETE = 0x00000001;
    private const uint FILE_DISPOSITION_FLAG_POSIX_SEMANTICS = 0x00000002;
    private const uint FILE_DISPOSITION_FLAG_IGNORE_READONLY_ATTRIBUTE = 0x00000010;
    private const uint DELETE_ACCESS = 0x00010000;
    private const uint FILE_SHARE_ALL = 0x00000001 | 0x00000002 | 0x00000004; // READ | WRITE | DELETE
    private const uint OPEN_EXISTING = 3;
    private const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(
        Microsoft.Win32.SafeHandles.SafeFileHandle hFile,
        int FileInformationClass,
        ref FILE_DISPOSITION_INFO_EX lpFileInformation,
        uint dwBufferSize);

    #endregion

    public static Task<CleanupTransactionResult> ExecutePlanAsync(
        CleanupPlan plan,
        string allowedRoot,
        Action<string, LogLevel>? logAction = null,
        Action<double>? progressReport = null,
        CancellationToken ct = default)
    {
        var roots = string.IsNullOrEmpty(allowedRoot) ? null : new[] { allowedRoot };
        return ExecutePlanAsync(plan, roots, logAction, progressReport, ct);
    }

    public static async Task<CleanupTransactionResult> ExecutePlanAsync(
        CleanupPlan plan,
        IEnumerable<string>? allowedRoots,
        Action<string, LogLevel>? logAction = null,
        Action<double>? progressReport = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(plan);

        using var operation = LiveDiagnostics.BeginOperation("clean");
        LiveDiagnostics.Event("clean", "scope", new { scope = plan.ScopeId, actions = plan.Actions.Count });

        var result = new CleanupTransactionResult
        {
            ScopeId = plan.ScopeId,
            ScopeName = plan.ScopeName,
            DiscoveredCount = plan.DiscoveredCount,
            DiscoveredBytes = plan.DiscoveredBytes,
            EligibleCount = plan.EligibleCount,
            EligibleBytes = plan.EligibleBytes,
            StartTimeUtc = DateTime.UtcNow
        };

        // Fail closed: a null or empty root set must never authorize unrestricted deletion.
        // Canonicalize ONCE here: revalidation runs per file under 16 parallel workers, and
        // re-canonicalizing every root for every file was redundant work for strings that
        // cannot change between plan and execution.
        var canonicalRoots = allowedRoots == null
            ? []
            : allowedRoots
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .Select(r => PathSecurity.NormalizeCanonicalPath(r))
                .Where(r => !string.IsNullOrEmpty(r))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

        // Enforce maximum file management privileges (Backup, Restore, TakeOwnership, Debug)
        ProcessPrivilegeService.EnableRequiredPrivileges();

        try
        {
            await Task.Run(() =>
            {
                int total = plan.Actions.Count;
                var actionable = new List<PlannedFileAction>(total);

                foreach (var action in plan.Actions)
                {
                    if (action.Action is IntendedCleanupAction.SkipProtected or
                        IntendedCleanupAction.SkipRecent or
                        IntendedCleanupAction.SkipError)
                    {
                        result.SkippedCount++;
                        result.SkippedBytes += action.SizeBytes;
                        // Tier tallies: informational breakdown of the same skipped set
                        // (plan.ProtectedCount semantics), not an additional skip class.
                        if (action.SafetyTier == WinTempCleaner.Core.Safety.SafetyRiskTier.Protected)
                        {
                            result.ProtectedCount++;
                            result.ProtectedBytes += action.SizeBytes;
                        }
                        else if (action.SafetyTier == WinTempCleaner.Core.Safety.SafetyRiskTier.Unknown)
                        {
                            result.UnknownCount++;
                            result.UnknownBytes += action.SizeBytes;
                        }
                        result.AuditRecords.Add(new DeletionAuditRecord
                        {
                            FilePath = action.FilePath,
                            FileName = action.FileName,
                            RiskTier = action.SafetyTier,
                            MatchedRule = action.MatchedRule,
                            IntendedAction = action.Action,
                            Status = DeletionAuditStatus.SkippedPolicy,
                            ErrorCategory = CleanupErrorCategory.ProtectedPath,
                            SizeBytes = action.SizeBytes,
                            TimestampUtc = DateTime.UtcNow,
                            ErrorOrSkipReason = action.Reason
                        });
                        continue;
                    }

                    if (action.Action == IntendedCleanupAction.SkipReviewRequired)
                    {
                        result.ReviewRequiredCount++;
                        result.ReviewRequiredBytes += action.SizeBytes;
                        result.AuditRecords.Add(new DeletionAuditRecord
                        {
                            FilePath = action.FilePath,
                            FileName = action.FileName,
                            RiskTier = action.SafetyTier,
                            MatchedRule = action.MatchedRule,
                            IntendedAction = action.Action,
                            Status = DeletionAuditStatus.SkippedPolicy,
                            ErrorCategory = CleanupErrorCategory.ProtectedPath,
                            SizeBytes = action.SizeBytes,
                            TimestampUtc = DateTime.UtcNow,
                            ErrorOrSkipReason = action.Reason
                        });
                        continue;
                    }

                    if (action.Action is IntendedCleanupAction.DeletePermanently or IntendedCleanupAction.MoveToRecycleBin)
                    {
                        actionable.Add(action);
                    }
                }

                int actionableTotal = actionable.Count;
                if (actionableTotal == 0)
                {
                    result.EndTimeUtc = DateTime.UtcNow;
                    progressReport?.Invoke(1.0);
                    return;
                }

                int processed = 0;
                long lastProgressReportTicks = Stopwatch.GetTimestamp();

                // Success-path bookkeeping used to take the SAME lock on every file as the
                // failure paths. On a 100k-file cache that is 100k lock acquisitions plus
                // 100k List.Add calls signed by 16 workers. Successes are independent, so
                // collect them lock-free and merge once before the totals are memoized.
                var successAudits = new ConcurrentQueue<DeletionAuditRecord>();
                var affectedParents = new ConcurrentQueue<string>();

                int deletedCount = 0;
                long deletedBytes = 0;
                int recycledCount = 0;
                long recycledBytes = 0;
                int failedCount = 0;
                long failedBytes = 0;
                int skippedCount = 0;
                long skippedBytes = 0;

                int maxDegree = Math.Min(16, Math.Max(2, Environment.ProcessorCount * 2));
                var pOptions = new ParallelOptions
                {
                    MaxDegreeOfParallelism = maxDegree,
                    CancellationToken = ct
                };

                var syncLock = new object(); // failures only: capped reason lists, rare in a healthy run

                try
                {
                    // One Restart Manager session per worker thread for the WHOLE run,
                    // rather than one per lock query per file.
                    //
                    // Lock queries are only reached on a failure path, but that failure
                    // path asks about the same file up to three times (GetLockingProcesses,
                    // IsFileLocked, then GetLockingProcesses again to attribute the lock).
                    // With a session per query, a batch of 10^5 files across 16 workers paid
                    // 16 * N session create/destroy pairs - and each session costs more than
                    // the query it wraps. RmRegisterResources replaces the resource set on
                    // each call, so per-file attribution is unchanged; nothing is batched.
                    using var restartManagerScope = RestartManagerService.BeginQueryScope();

                    Parallel.ForEach(actionable, pOptions, (action, loopState) =>
                    {
                        if (ct.IsCancellationRequested)
                        {
                            result.WasCancelled = true;
                            loopState.Stop();
                            return;
                        }

                        int cur = Interlocked.Increment(ref processed);
                        if (actionableTotal > 0 && cur % 25 == 0)
                        {
                            long now = Stopwatch.GetTimestamp();
                            if (Stopwatch.GetElapsedTime(Interlocked.Read(ref lastProgressReportTicks)).TotalMilliseconds > 40)
                            {
                                Interlocked.Exchange(ref lastProgressReportTicks, now);
                                progressReport?.Invoke((double)cur / actionableTotal);
                            }
                        }

                        // PHASE 2: PRE-DELETION REVALIDATION (TOCTOU Defense)
                        DateTime? expectedTimestamp = action.LastModified != default ? action.LastModified : null;
                        long? expectedSize = action.PlannedSizeBytes > 0 ? action.PlannedSizeBytes : action.SizeBytes;

                        FileCleanupFailureReason revalidationReasonCode;
                        // Call the core with the roots canonicalized once for the whole plan.
                        // The public overload re-canonicalizes the entire root set on EVERY
                        // file (LINQ + Path.GetFullPath per root per file), which is pure
                        // overhead on the hottest path in the app - its own comment already
                        // said the executor should be calling RevalidateCore directly.
                        if (!RevalidateCore(action.FilePath, canonicalRoots, expectedSize, expectedTimestamp,
                                out string validatedPath, out string revalidationReason,
                                out revalidationReasonCode, out long currentSize))
                        {
                            Interlocked.Increment(ref skippedCount);
                            Interlocked.Add(ref skippedBytes, action.SizeBytes);
                            lock (syncLock)
                            {
                                if (result.SkippedReasons.Count < 50)
                                {
                                    result.SkippedReasons.Add($"{action.FileName}: {revalidationReason}");
                                }
                                result.AuditRecords.Add(new DeletionAuditRecord
                                {
                                    FilePath = action.FilePath,
                                    FileName = action.FileName,
                                    RiskTier = action.SafetyTier,
                                    MatchedRule = action.MatchedRule,
                                    IntendedAction = action.Action,
                                    Status = DeletionAuditStatus.SkippedRevalidation,
                                    ErrorCategory = MapFailureReasonToCategory(revalidationReasonCode),
                                    SizeBytes = action.SizeBytes,
                                    TimestampUtc = DateTime.UtcNow,
                                    ErrorOrSkipReason = revalidationReason
                                });
                            }
                            logAction?.Invoke($"Revalidation aborted delete for '{action.FileName}': {revalidationReason}", LogLevel.Warning);
                            LiveDiagnostics.Event("clean", "skip", new
                            {
                                file = action.FileName,
                                rule = action.MatchedRule,
                                reason = revalidationReason,
                                code = revalidationReasonCode.ToString()
                            });
                            return;
                        }

                        // DESTRUCTIVE EXECUTION
                        // Every destructive call below uses `validatedPath` - the exact string
                        // revalidation just canonicalized, root-checked and drift-checked.
                        // Using action.FilePath here meant a path containing an 8.3 short name,
                        // a "..\" segment or a trailing dot validated as one target and was
                        // deleted as another.
                        try
                        {
                            // Revalidation already read the size from the SAME FileInfo it
                            // used for existence, attributes, and drift checks. Re-stating
                            // the file here was one extra filesystem round-trip per file.
                            long actualBytes = currentSize;

                            bool success = false;

                            int permWin32Err = 0;
                            string? permFailDetail = null;

                            if (action.Action == IntendedCleanupAction.MoveToRecycleBin)
                            {
                                success = IFileOperationHelper.RecycleFile(validatedPath);
                                if (success)
                                {
                                    Interlocked.Increment(ref recycledCount);
                                    Interlocked.Add(ref recycledBytes, actualBytes);
                                }
                            }
                            else
                            {
                                success = DeletePermanently(validatedPath, alreadyValidated: true, out permWin32Err, out permFailDetail);
                                if (success)
                                {
                                    Interlocked.Increment(ref deletedCount);
                                    Interlocked.Add(ref deletedBytes, actualBytes);
                                }
                            }

                            if (success)
                            {
                                // PHASE 3: POST-DELETION VERIFICATION
                                if (!VerifyDeletion(validatedPath, action.Action == IntendedCleanupAction.MoveToRecycleBin))
                                {
                                    if (action.Action == IntendedCleanupAction.MoveToRecycleBin)
                                    {
                                        Interlocked.Decrement(ref recycledCount);
                                        Interlocked.Add(ref recycledBytes, -actualBytes);
                                    }
                                    else
                                    {
                                        Interlocked.Decrement(ref deletedCount);
                                        Interlocked.Add(ref deletedBytes, -actualBytes);
                                    }
                                    Interlocked.Increment(ref failedCount);
                                    Interlocked.Add(ref failedBytes, actualBytes);
                                    lock (syncLock)
                                    {
                                        if (result.ErrorMessages.Count < 50)
                                        {
                                            result.ErrorMessages.Add($"Post-deletion verification failed: {action.FilePath} still exists");
                                        }
                                        result.AuditRecords.Add(new DeletionAuditRecord
                                        {
                                            FilePath = action.FilePath,
                                            FileName = action.FileName,
                                            RiskTier = action.SafetyTier,
                                            MatchedRule = action.MatchedRule,
                                            IntendedAction = action.Action,
                                            Status = DeletionAuditStatus.VerificationFailed,
                                            ErrorCategory = CleanupErrorCategory.PostVerificationFailed,
                                            SizeBytes = actualBytes,
                                            TimestampUtc = DateTime.UtcNow,
                                            ErrorOrSkipReason = $"Post-deletion verification failed: {action.FilePath} still exists"
                                        });
                                    }
                                    logAction?.Invoke($"Post-deletion verification failed for '{action.FileName}'", LogLevel.Warning);
                                    LiveDiagnostics.Event("clean", "error", new
                                    {
                                        file = action.FileName,
                                        rule = action.MatchedRule,
                                        reason = "post-deletion verification failed"
                                    });
                                }
                                else
                                {
                                    string? parent = Path.GetDirectoryName(action.FilePath);
                                    if (!string.IsNullOrEmpty(parent))
                                        affectedParents.Enqueue(parent);

                                    successAudits.Enqueue(new DeletionAuditRecord
                                    {
                                        FilePath = action.FilePath,
                                        FileName = action.FileName,
                                        RiskTier = action.SafetyTier,
                                        MatchedRule = action.MatchedRule,
                                        IntendedAction = action.Action,
                                        Status = action.Action == IntendedCleanupAction.MoveToRecycleBin ? DeletionAuditStatus.Recycled : DeletionAuditStatus.Deleted,
                                        ErrorCategory = CleanupErrorCategory.None,
                                        SizeBytes = actualBytes,
                                        TimestampUtc = DateTime.UtcNow
                                    });
                                }
                            }
                            else
                            {
                                string failReason = !string.IsNullOrEmpty(permFailDetail) ? permFailDetail : $"Deletion failed ({action.Action}): {action.FilePath}";
                                var errorCategory = CleanupErrorCategory.AccessDenied;

                                // Query against the path revalidation validated, not the raw caller string.
                                var lockingProcesses = RestartManagerService.GetLockingProcesses(validatedPath);
                                bool isLockedOrInUse = lockingProcesses.Count > 0 ||
                                                       permWin32Err == 32 || permWin32Err == 33 ||
                                                       RestartManagerService.IsFileLocked(validatedPath);

                                // In Win32, loaded DLLs, EXEs, and memory-mapped files return Error 5 (Access Denied).
                                // When running elevated with DACL permissions granted, remaining Error 5 indicates active kernel/module lock.
                                //
                                // Error 5 is ALSO what an ACL denial returns, so treating it as
                                // proof of a lock mislabels a permission failure as "in use" and
                                // inflates InUseLockedCount. Only promote it when there is
                                // corroborating evidence of a holder; otherwise it stays a
                                // genuine access failure and is reported as one.
                                if (permWin32Err == 5 && !isLockedOrInUse && lockingProcesses.Count > 0)
                                {
                                    isLockedOrInUse = true;
                                }

                                Interlocked.Increment(ref failedCount);
                                Interlocked.Add(ref failedBytes, actualBytes);

                                // The holder is modelled on the record itself, so the
                                // In-Use inspector and the "close these apps" popup
                                // can name the application without re-parsing the
                                // human-readable sentence below.
                                string? holderName = lockingProcesses.Count > 0 ? lockingProcesses[0].ProcessName : null;
                                int holderPid = lockingProcesses.Count > 0 ? lockingProcesses[0].ProcessId : 0;

                                if (isLockedOrInUse)
                                {
                                    // Only claim a reboot deletion that actually registered.
                                    // ScheduleRebootDeletion is now guarded and can refuse -
                                    // and it is the only thing that makes the promise true.
                                    bool rebootScheduled =
                                        RestartManagerService.ScheduleRebootDeletion(validatedPath);

                                    errorCategory = CleanupErrorCategory.FileLocked;

                                    string lockerDetail = lockingProcesses.Count > 0
                                        ? $"In use by: {string.Join(", ", lockingProcesses.Select(p => $"{p.ProcessName} (PID {p.ProcessId})"))}"
                                        : "In use: active handle or loaded module held by running application";

                                    if (rebootScheduled)
                                    {
                                        failReason = $"{lockerDetail} (scheduled for reboot removal)";
                                        logAction?.Invoke($"Notice: '{action.FileName}' is in use - scheduled for reboot cleanup", LogLevel.Info);
                                    }
                                    else
                                    {
                                        // Previously reported as "(scheduled for reboot
                                        // removal)" regardless of whether MoveFileEx
                                        // succeeded, which told the user the file would
                                        // disappear at next boot when it would not.
                                        failReason = $"{lockerDetail} (not removed - close the application and retry)";
                                        logAction?.Invoke($"Notice: '{action.FileName}' is in use and could not be scheduled for reboot cleanup", LogLevel.Warning);
                                    }
                                }

                                lock (syncLock)
                                {
                                    if (result.ErrorMessages.Count < 50)
                                    {
                                        result.ErrorMessages.Add(failReason);
                                    }
                                    result.AuditRecords.Add(new DeletionAuditRecord
                                    {
                                        FilePath = action.FilePath,
                                        FileName = action.FileName,
                                        RiskTier = action.SafetyTier,
                                        MatchedRule = action.MatchedRule,
                                        IntendedAction = action.Action,
                                        Status = DeletionAuditStatus.Failed,
                                        ErrorCategory = errorCategory,
                                        SizeBytes = actualBytes,
                                        TimestampUtc = DateTime.UtcNow,
                                        ErrorOrSkipReason = failReason,
                                        LockingProcessName = holderName,
                                        LockingProcessId = holderPid
                                    });
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            Interlocked.Increment(ref failedCount);
                            Interlocked.Add(ref failedBytes, action.SizeBytes);

                            // Corroborate with the Restart Manager rather than trusting the exception type.
                            // Every IOException and every UnauthorizedAccessException was
                            // previously classified as "locked" outright, so a plain ACL
                            // denial was reported to the user as an application holding the
                            // file open, and armed a reboot deletion against it.
                            int hr = ex.HResult & 0xFFFF;
                            var lockingProcesses = RestartManagerService.GetLockingProcesses(validatedPath);

                            bool isLocked = lockingProcesses.Count > 0 ||
                                            hr == 32 || hr == 33 ||
                                            RestartManagerService.IsFileLocked(validatedPath);

                            string errReason = ex.Message;
                            var errCategory = isLocked ? CleanupErrorCategory.FileLocked : CleanupErrorCategory.Unknown;

                            if (lockingProcesses.Count > 0)
                            {
                                string procNames = string.Join(", ", lockingProcesses.Select(p => $"{p.ProcessName} (PID {p.ProcessId})"));

                                bool rebootScheduled =
                                    RestartManagerService.ScheduleRebootDeletion(validatedPath);

                                errReason = rebootScheduled
                                    ? $"Locked by {procNames}: {ex.Message} (scheduled for reboot removal)"
                                    : $"Locked by {procNames}: {ex.Message} (not removed - close the application and retry)";
                                errCategory = CleanupErrorCategory.FileLocked;

                                logAction?.Invoke(
                                    rebootScheduled
                                        ? $"Notice: '{action.FileName}' is in use by {procNames} - scheduled for reboot cleanup"
                                        : $"Notice: '{action.FileName}' is in use by {procNames} and could not be scheduled for reboot cleanup",
                                    rebootScheduled ? LogLevel.Info : LogLevel.Warning);
                            }
                            else if (isLocked)
                            {
                                bool rebootScheduled =
                                    RestartManagerService.ScheduleRebootDeletion(validatedPath);

                                errReason = rebootScheduled
                                    ? $"In use: {ex.Message} (scheduled for reboot removal)"
                                    : $"In use: {ex.Message} (not removed - close the application and retry)";
                                errCategory = CleanupErrorCategory.FileLocked;

                                logAction?.Invoke(
                                    rebootScheduled
                                        ? $"Notice: '{action.FileName}' is in use - scheduled for reboot cleanup"
                                        : $"Notice: '{action.FileName}' is in use and could not be scheduled for reboot cleanup",
                                    rebootScheduled ? LogLevel.Info : LogLevel.Warning);
                            }

                            lock (syncLock)
                            {
                                if (result.ErrorMessages.Count < 50)
                                {
                                    result.ErrorMessages.Add($"Notice for {action.FileName}: {errReason}");
                                }
                                result.AuditRecords.Add(new DeletionAuditRecord
                                {
                                    FilePath = action.FilePath,
                                    FileName = action.FileName,
                                    RiskTier = action.SafetyTier,
                                    MatchedRule = action.MatchedRule,
                                    IntendedAction = action.Action,
                                    Status = DeletionAuditStatus.Failed,
                                    ErrorCategory = errCategory,
                                    SizeBytes = action.SizeBytes,
                                    TimestampUtc = DateTime.UtcNow,
                                    ErrorOrSkipReason = errReason,
                                    LockingProcessName = lockingProcesses.Count > 0 ? lockingProcesses[0].ProcessName : null,
                                    LockingProcessId = lockingProcesses.Count > 0 ? lockingProcesses[0].ProcessId : 0
                                });
                            }
                        }
                    });
                }
                catch (OperationCanceledException)
                {
                    result.WasCancelled = true;
                }
                finally
                {
                    // Merge lock-free success bookkeeping even if a callback threw after
                    // some files were already deleted: those deletions must still be in the
                    // audit trail and the counters must reflect them. Totals and audit
                    // counts are still immutable here (the result memoizes them on first read).
                    foreach (var parent in affectedParents)
                        result.AffectedParentDirectories.Add(parent);
                    foreach (var audit in successAudits)
                        result.AuditRecords.Add(audit);

                    result.DeletedCount += deletedCount;
                    result.DeletedBytes += deletedBytes;
                    result.RecycledCount += recycledCount;
                    result.RecycledBytes += recycledBytes;
                    result.FailedCount += failedCount;
                    result.FailedBytes += failedBytes;
                    result.SkippedCount += skippedCount;
                    result.SkippedBytes += skippedBytes;
                }

                result.EndTimeUtc = DateTime.UtcNow;

                // AuditRecords is now complete. Its aggregate properties are memoized, and
                // nothing read them during the run, so the cache is valid from here - but
                // invalidate explicitly rather than relying on that having never changed.
                result.InvalidateAuditCounts();

                progressReport?.Invoke(1.0);
            }, ct);
        }
        catch (OperationCanceledException)
        {
            result.WasCancelled = true;
            result.EndTimeUtc = DateTime.UtcNow;
        }

        result.InvalidateAuditCounts();
        operation.SetOutcome(result.WasCancelled ? "cancelled" : $"deleted={result.DeletedCount}");
        return result;
    }

    // The convenience overloads below pass null for expectedSize, meaning "no size
    // expectation". A literal 0 is NOT equivalent: since the drift check was corrected to
    // treat a zero planned size as a real value, passing 0 here would fail every non-empty
    // file. Only overloads where the caller actually knows the planned size pass one.
    // Each delegates to the 7-argument nullable core explicitly; a 6-argument call would
    // bind to the long-taking overload and defeat the point.
    public static bool RevalidateBeforeDeletion(string filePath, string allowedRoot = "") =>
        RevalidateBeforeDeletion(filePath, ToRoots(allowedRoot), (long?)null, null, out _, out _, out _);

    public static bool RevalidateBeforeDeletion(string filePath, string allowedRoot, out string failureReason) =>
        RevalidateBeforeDeletion(filePath, ToRoots(allowedRoot), (long?)null, null, out _, out failureReason, out _);

    public static bool RevalidateBeforeDeletion(string filePath, string allowedRoot, long expectedSize, out string failureReason) =>
        RevalidateBeforeDeletion(filePath, ToRoots(allowedRoot), expectedSize, null, out _, out failureReason, out _);

    public static bool RevalidateBeforeDeletion(string filePath, IEnumerable<string>? allowedRoots, out string failureReason) =>
        RevalidateBeforeDeletion(filePath, allowedRoots, (long?)null, null, out _, out failureReason, out _);

    private static IEnumerable<string>? ToRoots(string allowedRoot) =>
        string.IsNullOrEmpty(allowedRoot) ? null : new[] { allowedRoot };

    public static bool RevalidateBeforeDeletion(string filePath, string allowedRoot, long expectedSize, DateTime? expectedTimestamp, out string failureReason, out FileCleanupFailureReason reasonCode)
    {
        var roots = string.IsNullOrEmpty(allowedRoot) ? null : new[] { allowedRoot };
        return RevalidateBeforeDeletion(filePath, roots, expectedSize, expectedTimestamp, out failureReason, out reasonCode);
    }

    /// <summary>
    /// Pre-deletion TOCTOU-resistant revalidation.
    /// Re-evaluates file identity, attributes, root containment, reparse-points, size consistency,
    /// timestamp consistency, and protection rules immediately before destructive action.
    /// </summary>
    public static bool RevalidateBeforeDeletion(string filePath, IEnumerable<string>? allowedRoots, long? expectedSize, DateTime? expectedTimestamp, out string failureReason, out FileCleanupFailureReason reasonCode)
    {
        return RevalidateBeforeDeletion(filePath, allowedRoots, expectedSize, expectedTimestamp, out _, out failureReason, out reasonCode);
    }

    /// <summary>
    /// Revalidates a planned deletion AND reports the exact path that was validated.
    /// </summary>
    /// <remarks>
    /// The <paramref name="validatedPath"/> out-parameter is not cosmetic. Revalidation
    /// canonicalizes the caller's path, and PathSecurity.NormalizeCanonicalPath rewrites
    /// "..\" segments, extended-length prefixes and trailing dots/spaces. It is lexical
    /// only — it does not resolve junction or 8.3 aliases; those are caught by the
    /// ancestor-reparse walk in RevalidateCore and final-path checks at validation
    /// sinks. The destructive call previously received the ORIGINAL string, so a path that
    /// validated as one thing could be deleted as another - while root containment was
    /// checked against the canonical form. Callers must delete <paramref name="validatedPath"/>,
    /// never the raw input.
    /// </remarks>
    public static bool RevalidateBeforeDeletion(string filePath, IEnumerable<string>? allowedRoots, long? expectedSize, DateTime? expectedTimestamp, out string validatedPath, out string failureReason, out FileCleanupFailureReason reasonCode)
    {
        // Public entry point: the caller's roots are raw strings, so canonicalize them here.
        // The hot executor path calls RevalidateCore directly with roots canonicalized once
        // per plan instead of once per file.
        List<string>? canonicalRoots = null;
        if (allowedRoots != null)
        {
            canonicalRoots = allowedRoots
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .Select(r => PathSecurity.NormalizeCanonicalPath(r))
                .Where(r => !string.IsNullOrEmpty(r))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        return RevalidateCore(filePath, canonicalRoots, expectedSize, expectedTimestamp, out validatedPath, out failureReason, out reasonCode);
    }

    /// <summary>
    /// Core revalidation. <paramref name="canonicalRoots"/> semantics: null = unrestricted
    /// (explicitly no roots designated by the caller), non-null = the designated root set,
    /// already canonical - an EMPTY list fails closed exactly like a caller-supplied root
    /// set whose members cannot be canonicalized.
    /// </summary>
    private static bool RevalidateCore(string filePath, List<string>? canonicalRoots, long? expectedSize, DateTime? expectedTimestamp, out string validatedPath, out string failureReason, out FileCleanupFailureReason reasonCode)
        => RevalidateCore(filePath, canonicalRoots, expectedSize, expectedTimestamp, out validatedPath, out failureReason, out reasonCode, out _);

    /// <summary>
    /// Same revalidation, with the file's current size handed back so the executor does not
    /// have to stat the file again before recording how many bytes it freed.
    /// </summary>
    private static bool RevalidateCore(string filePath, List<string>? canonicalRoots, long? expectedSize, DateTime? expectedTimestamp, out string validatedPath, out string failureReason, out FileCleanupFailureReason reasonCode, out long currentSize)
    {
        failureReason = string.Empty;
        reasonCode = FileCleanupFailureReason.Unknown;
        validatedPath = string.Empty;
        currentSize = 0;

        if (string.IsNullOrWhiteSpace(filePath))
        {
            failureReason = "Path is null or whitespace.";
            reasonCode = FileCleanupFailureReason.FileMissing;
            return false;
        }

        // Re-canonicalize path
        string canonicalPath = PathSecurity.NormalizeCanonicalPath(filePath);
        if (string.IsNullOrEmpty(canonicalPath))
        {
            failureReason = "Could not verify canonical path.";
            reasonCode = FileCleanupFailureReason.FileMissing;
            return false;
        }

        // Verify file still strictly resides inside designated cleanup roots.
        // Non-null but empty scope fails closed; null means explicitly unrestricted.
        string? matchedRoot = null;
        if (canonicalRoots != null)
        {
            if (canonicalRoots.Count == 0)
            {
                failureReason = "No cleanup root designated; deletion skipped.";
                reasonCode = FileCleanupFailureReason.PathEscapedRoot;
                return false;
            }

            bool contained = false;
            foreach (string root in canonicalRoots)
            {
                if (PathSecurity.IsSubpathOfCanonical(canonicalPath, root))
                {
                    matchedRoot = root;
                    contained = true;
                    break;
                }
            }

            if (!contained)
            {
                failureReason = "Path is not inside designated cleanup root.";
                reasonCode = FileCleanupFailureReason.PathEscapedRoot;
                return false;
            }
        }

        // Check file / directory existence with ONE filesystem round-trip: the FileInfo's
        // Exists/Attributes/Length are answered from a single GetFileAttributes + open,
        // and the previous File.Exists + new FileInfo + DirectoryInfo.Exists sequence
        // spent two to three round-trips asking for the same data.
        FileSystemInfo fsi;
        try
        {
            var candidate = new FileInfo(canonicalPath);
            if (candidate.Exists)
            {
                fsi = candidate;
            }
            else
            {
                var dirCandidate = new DirectoryInfo(canonicalPath);
                if (dirCandidate.Exists)
                {
                    fsi = dirCandidate;
                }
                else
                {
                    failureReason = "Target no longer exists on disk.";
                    reasonCode = FileCleanupFailureReason.FileMissing;
                    return false;
                }
            }
        }
        catch
        {
            failureReason = "Target inaccessible.";
            reasonCode = FileCleanupFailureReason.AccessDenied;
            return false;
        }

        // Detect newly created reparse points, symlinks, or junctions.
        // FILE_ATTRIBUTE_REPARSE_POINT is a superset of the old three-part test
        // (attribute || LinkTarget != null || IsReparsePointOrLink(fsi)): a name-surrogate
        // link always carries the attribute, and the attribute bit also catches dangling
        // links the LinkTarget check missed. The guard is stronger, never weaker - and it
        // no longer spends a second stat (LinkTarget) re-proving the first one.
        if ((fsi.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            failureReason = "Target is or became an NTFS Reparse Point / Link.";
            reasonCode = FileCleanupFailureReason.ReparsePointDetected;
            return false;
        }

        // Ancestor reparse check: containment above is lexical, and the leaf
        // check cannot see a junction swapped into a parent directory between
        // planning and deletion. Such a swap redirects this path outside the
        // approved root while the leaf itself shows no reparse attribute, so
        // walk every directory between the matched root (exclusive) and the
        // leaf. With no designated root, walk to the drive root.
        if (HasReparseAncestorComponent(canonicalPath, matchedRoot))
        {
            failureReason = "An ancestor directory is or became an NTFS Reparse Point / Link.";
            reasonCode = FileCleanupFailureReason.ReparsePointDetected;
            return false;
        }

        // Enforce that System files are NEVER deleted (unless verified Windows Explorer thumbnail cache database)
        bool isExplorerThumbcache = canonicalPath.Contains(@"\Microsoft\Windows\Explorer\", StringComparison.OrdinalIgnoreCase) &&
                                    (Path.GetFileName(canonicalPath).StartsWith("thumbcache_", StringComparison.OrdinalIgnoreCase) ||
                                     Path.GetFileName(canonicalPath).StartsWith("iconcache_", StringComparison.OrdinalIgnoreCase));

        if ((fsi.Attributes & FileAttributes.System) != 0 && !isExplorerThumbcache)
        {
            failureReason = "Target has System attribute set.";
            reasonCode = FileCleanupFailureReason.SystemAttributeSet;
            return false;
        }

        if (fsi is FileInfo fi)
        {
            // One read serves both the drift check and the executor's byte accounting.
            currentSize = fi.Length;

            // Size consistency check. A NULL expected size means the planner never learned
            // one and the check is genuinely unavailable. A ZERO expected size is a real
            // value - the old `if (expectedSize > 0)` guard conflated the two, so a 0-byte
            // temp file replaced by a large one between plan and delete was deleted with no
            // drift detection at all.
            if (expectedSize.HasValue)
            {
                if (currentSize != expectedSize.Value)
                {
                    failureReason = $"File size changed: expected {expectedSize.Value}, found {currentSize}.";
                    reasonCode = FileCleanupFailureReason.SizeChanged;
                    return false;
                }
            }

            // Timestamp consistency check (if planned timestamp was known)
            if (expectedTimestamp.HasValue && expectedTimestamp.Value != default)
            {
                TimeSpan drift = fi.LastWriteTimeUtc - expectedTimestamp.Value;
                if (Math.Abs(drift.TotalSeconds) > 5)
                {
                    failureReason = $"File timestamp changed: expected {expectedTimestamp.Value:O}, found {fi.LastWriteTimeUtc:O}.";
                    reasonCode = FileCleanupFailureReason.TimestampChanged;
                    return false;
                }
            }
        }

        // Re-evaluate Protection Policy immediately before deletion. The attributes just
        // read above are handed in, so the policy's reparse guard (its only filesystem
        // rule) costs no additional round-trip - and because the reparse test above
        // already rejected reparse points, the policy pass cannot resurrect a stale hit.
        if (ProtectionPolicy.IsProtected(canonicalPath, out string protectedReason, fsi.Attributes))
        {
            failureReason = $"Protected by policy: {protectedReason}";
            reasonCode = FileCleanupFailureReason.ProtectedByPolicy;
            return false;
        }

        // Hand back exactly what was validated. The caller must delete THIS string.
        validatedPath = canonicalPath;
        return true;
    }

    /// <summary>
    /// True when any directory strictly between <paramref name="canonicalPath"/>'s
    /// parent chain and the approved root (exclusive; to the drive root when no
    /// root is designated) is a reparse point. An inaccessible ancestor fails
    /// closed (treated as present) since the delete could not be verified safe.
    /// </summary>
    private static bool HasReparseAncestorComponent(string canonicalPath, string? stopAtRoot)
    {
        string? dir = Path.GetDirectoryName(canonicalPath);
        while (!string.IsNullOrEmpty(dir))
        {
            if (stopAtRoot != null && !PathSecurity.IsSubpathOfCanonical(dir, stopAtRoot))
            {
                break; // walked above the approved root
            }

            bool isApprovedRoot = stopAtRoot != null &&
                                  string.Equals(dir, stopAtRoot, StringComparison.OrdinalIgnoreCase);
            if (!isApprovedRoot)
            {
                try
                {
                    if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                    {
                        return true;
                    }
                }
                catch
                {
                    return true;
                }
            }

            string? parent = Path.GetDirectoryName(dir);
            if (string.IsNullOrEmpty(parent) ||
                string.Equals(parent, dir, StringComparison.Ordinal))
            {
                break;
            }
            dir = parent;
        }

        return false;
    }

    /// <summary>
    /// Verifies that a deletion actually occurred after the operation was reported as successful.
    /// For Recycle Bin operations, verifies the original location no longer contains the object.
    /// </summary>
    private static bool VerifyDeletion(string path, bool wasRecycleBinOperation)
    {
        try
        {
            if (wasRecycleBinOperation)
            {
                return !File.Exists(path) && !Directory.Exists(path);
            }
            else
            {
                return !File.Exists(path);
            }
        }
        catch (Exception ex)
        {
            // If we cannot verify, assume failure (conservative)
            Trace.WriteLine($"[Cleanup] Post-deletion verification threw for '{path}': {ex.Message}");
            return false;
        }
    }

    private static void ForceGrantPermissions(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var fi = new FileInfo(path);
                var fs = fi.GetAccessControl();
                using var identity = WindowsIdentity.GetCurrent();
                if (identity.User != null)
                {
                    fs.SetOwner(identity.User);
                    fs.AddAccessRule(new FileSystemAccessRule(
                        identity.User,
                        FileSystemRights.FullControl,
                        AccessControlType.Allow));
                    fi.SetAccessControl(fs);
                }
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Cleanup] ForceGrantPermissions failed for '{path}': {ex.Message}");
        }
    }

    // internal, not public: DeletePermanently unconditionally normalizes the System
    // attribute away (see below), which is exactly the condition
    // RevalidateBeforeDeletion refuses. Exposing it publicly let any caller - including
    // ForceDeleteEngine - delete a System-attribute file without ever passing the
    // revalidation guard. Callers inside Core must revalidate first.
    internal static bool DeletePermanently(string path) => DeletePermanently(path, out _, out _);

    internal static bool DeletePermanently(string path, out int win32Error, out string? failureDetail)
        => DeletePermanently(path, alreadyValidated: false, out win32Error, out failureDetail);

    /// <summary>
    /// Deletes a file whose existence, attributes, root containment and protection status
    /// were just verified by <see cref="RevalidateCore"/>. Skips the duplicate probes the
    /// caller has already paid for; the executor's post-deletion verification still proves
    /// the file is gone. Callers without a fresh validation must use the overload above.
    /// </summary>
    internal static bool DeletePermanently(string path, bool alreadyValidated, out int win32Error, out string? failureDetail)
    {
        win32Error = 0;
        failureDetail = null;

        try
        {
            if (!alreadyValidated && !File.Exists(path) && !Directory.Exists(path))
            {
                return true;
            }

            // Fast path for the overwhelmingly common case: revalidation just proved the
            // file exists, is in scope and is deletable, so one DeleteFileW is enough. The
            // escalated attribute-strip / POSIX-handle path below still handles read-only,
            // hidden, locked and ACL-denied targets - it just no longer runs for every
            // ordinary cache file.
            if (alreadyValidated && DeleteFileW(path))
            {
                return true;
            }

            // Normalize attributes natively: remove ReadOnly, Hidden, and System attributes.
            // The managed GetAttributes/SetAttributes retry used to run on EVERY file even
            // though a successful native call had already done the same job - two extra
            // round-trips per file in the hot path. Keep it only as a failure fallback.
            bool attributesNormalized = SetFileAttributesW(path, FILE_ATTRIBUTE_NORMAL);
            if (!attributesNormalized)
            {
                try
                {
                    var currentAttrs = File.GetAttributes(path);
                    if ((currentAttrs & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System)) != 0)
                    {
                        File.SetAttributes(path, FileAttributes.Normal);
                    }
                }
                catch (Exception ex)
                {
                    // The native path below re-strips attributes itself, so this is non-fatal.
                    Trace.WriteLine($"[Cleanup] Attribute normalization skipped for '{path}': {ex.GetType().Name}: {ex.Message}");
                }
            }

            // Primary: Attempt modern Win10+ POSIX semantics delete (atomic, ignores read-only attribute, unlinks in-use handles)
            try
            {
                using var hFile = CreateFileW(
                    path,
                    DELETE_ACCESS,
                    FILE_SHARE_ALL,
                    IntPtr.Zero,
                    OPEN_EXISTING,
                    FILE_FLAG_BACKUP_SEMANTICS,
                    IntPtr.Zero);

                if (!hFile.IsInvalid)
                {
                    var dispInfo = new FILE_DISPOSITION_INFO_EX
                    {
                        Flags = FILE_DISPOSITION_FLAG_DELETE |
                                FILE_DISPOSITION_FLAG_POSIX_SEMANTICS |
                                FILE_DISPOSITION_FLAG_IGNORE_READONLY_ATTRIBUTE
                    };

                    if (SetFileInformationByHandle(
                        hFile,
                        FileDispositionInfoEx,
                        ref dispInfo,
                        (uint)Marshal.SizeOf<FILE_DISPOSITION_INFO_EX>()))
                    {
                        hFile.Dispose();
                        // A prevalidated caller verifies deletion immediately afterwards, so
                        // this second stat would ask the same question twice.
                        if (alreadyValidated || !File.Exists(path)) return true;
                    }
                }
            }
            catch
            {
                // Fall back to standard Win32 DeleteFileW below
            }

            if (DeleteFileW(path))
            {
                return true;
            }

            win32Error = Marshal.GetLastWin32Error();

            // If Access Denied (Error 5), aggressively grant FullControl DACL, take ownership, reset attributes, and retry
            if (win32Error == 5)
            {
                ForceGrantPermissions(path);
                SetFileAttributesW(path, FILE_ATTRIBUTE_NORMAL);
                if (DeleteFileW(path)) return true;
            }

            // If still locked, attempt terminating disposable background helper processes (crashpad, updater)
            if (File.Exists(path))
            {
                if (RestartManagerService.TerminateLockingProcesses(path, backgroundHelpersOnly: true) > 0)
                {
                    SetFileAttributesW(path, FILE_ATTRIBUTE_NORMAL);
                    if (DeleteFileW(path)) return true;
                }
            }

            if (File.Exists(path))
            {
                try
                {
                    File.Delete(path);
                }
                catch (Exception ex)
                {
                    failureDetail = ex.Message;
                }
            }

            bool deleted = !File.Exists(path);
            if (!deleted && string.IsNullOrEmpty(failureDetail))
            {
                failureDetail = win32Error switch
                {
                    32 => "File is actively in use by another process (sharing violation).",
                    33 => "File range is locked by another process (lock violation).",
                    5 => "Access is denied (held by active application, loaded module, or system service).",
                    _ => $"Native delete returned Win32 error code {win32Error}."
                };
            }

            return deleted;
        }
        catch (Exception ex)
        {
            failureDetail = ex.Message;
            Trace.WriteLine($"[Cleanup] Permanent delete failed for '{path}': {ex.Message}");
            return false;
        }
    }

    public static bool SendFileToRecycleBin(string path)
    {
        return IFileOperationHelper.RecycleFile(path);
    }

    private static CleanupErrorCategory MapFailureReasonToCategory(FileCleanupFailureReason reason) => reason switch
    {
        FileCleanupFailureReason.SizeChanged => CleanupErrorCategory.SizeDriftDetected,
        FileCleanupFailureReason.TimestampChanged => CleanupErrorCategory.TimestampDriftDetected,
        FileCleanupFailureReason.ReparsePointDetected => CleanupErrorCategory.ReparsePointRejected,
        FileCleanupFailureReason.ProtectedByPolicy => CleanupErrorCategory.ProtectedPath,
        FileCleanupFailureReason.PathEscapedRoot => CleanupErrorCategory.InvalidPath,
        FileCleanupFailureReason.SystemAttributeSet => CleanupErrorCategory.SystemAttributeSet,
        FileCleanupFailureReason.AccessDenied => CleanupErrorCategory.AccessDenied,
        FileCleanupFailureReason.FileMissing => CleanupErrorCategory.InvalidPath,
        _ => CleanupErrorCategory.Unknown
    };
}
