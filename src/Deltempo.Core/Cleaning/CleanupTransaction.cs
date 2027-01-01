using WinTempCleaner.Models;

namespace WinTempCleaner.Core.Cleaning;

/// <summary>
/// Outcome of the cleanup operation for reporting and auditing.
/// </summary>
public enum CleanupCompletionStatus
{
    Clean,
    CompletedWithWarnings,
    PartiallyCompleted,
    Failed,
    Cancelled
}

/// <summary>
/// Structured category of error or safety abort reason.
/// </summary>
public enum CleanupErrorCategory
{
    None,
    AccessDenied,
    FileLocked,
    InvalidPath,
    ReparsePointRejected,
    ProtectedPath,
    NativeApiFailure,
    SizeDriftDetected,
    TimestampDriftDetected,
    SystemAttributeSet,
    PostVerificationFailed,
    Cancelled,
    Unknown
}

/// <summary>
/// Execution status of an individual file within the cleanup transaction audit log.
/// </summary>
public enum DeletionAuditStatus
{
    Deleted,
    Recycled,
    SkippedPolicy,
    SkippedRevalidation,
    Failed,
    VerificationFailed
}

/// <summary>
/// Fine-grained, immutable audit entry for every evaluated or executed file in the cleanup transaction.
/// </summary>
public record DeletionAuditRecord
{
    public string FilePath { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
    public WinTempCleaner.Core.Safety.SafetyRiskTier RiskTier { get; init; } = WinTempCleaner.Core.Safety.SafetyRiskTier.Unknown;
    public string MatchedRule { get; init; } = string.Empty;
    public IntendedCleanupAction IntendedAction { get; init; }
    public DeletionAuditStatus Status { get; init; }
    public CleanupErrorCategory ErrorCategory { get; init; } = CleanupErrorCategory.None;
    public long SizeBytes { get; init; }
    public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;
    public string? ErrorOrSkipReason { get; init; }

    /// <summary>
    /// The application that held this file open, when the failure was a sharing
    /// violation. Modelled as a field rather than folded into
    /// <see cref="ErrorOrSkipReason"/>: the reason string is a human sentence, and
    /// the In-Use inspector used to parse the process name back out of it with a regex
    /// that no longer matched the format the executor writes - so the app names never
    /// reached the screen.
    /// </summary>
    public string? LockingProcessName { get; init; }

    /// <summary>Process id of the holder, when known.</summary>
    public int LockingProcessId { get; init; }
}

/// <summary>
/// Structured verification transaction summarizing the precise outcome of a cleanup operation.
/// Enforces the rule: "Do not report '18 GB cleaned' unless the application actually verified what happened."
/// </summary>
public class CleanupTransactionResult
{
    public string ScopeId { get; set; } = string.Empty;
    public string ScopeName { get; set; } = string.Empty;

    public List<DeletionAuditRecord> AuditRecords { get; set; } = new();

    public int DiscoveredCount { get; set; }
    public long DiscoveredBytes { get; set; }

    public int EligibleCount { get; set; }
    public long EligibleBytes { get; set; }

    public int ProtectedCount { get; set; }
    public long ProtectedBytes { get; set; }

    public int ReviewRequiredCount { get; set; }
    public long ReviewRequiredBytes { get; set; }

    public int UnknownCount { get; set; }
    public long UnknownBytes { get; set; }

    public int SkippedCount { get; set; }
    public long SkippedBytes { get; set; }

    public int FailedCount { get; set; }
    public long FailedBytes { get; set; }

    public int DeletedCount { get; set; }
    public long DeletedBytes { get; set; }

    public int RecycledCount { get; set; }
    public long RecycledBytes { get; set; }

    public DateTime StartTimeUtc { get; set; } = DateTime.UtcNow;
    public DateTime EndTimeUtc { get; set; } = DateTime.UtcNow;
    public TimeSpan Duration => EndTimeUtc - StartTimeUtc;

    public List<string> ErrorMessages { get; set; } = new();
    public List<string> SkippedReasons { get; set; } = new();
    public HashSet<string> AffectedParentDirectories { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // Deleted only. Recycled files still occupy disk inside the Recycle Bin until
    // the user empties it, so counting them as freed made the summary claim space
    // the volume never received. RecycledBytes remains on the result for honest
    // "moved to Recycle Bin" reporting.
    public long TotalFreedBytes => DeletedBytes;
    public int TotalItemsFreed => DeletedCount + RecycledCount;
    public bool WasCancelled { get; set; }

    public string FormattedFreed => TargetFolderInfo.FormatBytes(TotalFreedBytes);
    public string FormattedEligible => TargetFolderInfo.FormatBytes(EligibleBytes);
    public string FormattedDiscovered => TargetFolderInfo.FormatBytes(DiscoveredBytes);

    public CleanupCompletionStatus CompletionStatus
    {
        get
        {
            if (WasCancelled)
            {
                // A cancelled run is never "Clean", even if some items were already
                // deleted before the cancellation landed.
                return TotalItemsFreed == 0
                    ? CleanupCompletionStatus.Cancelled
                    : CleanupCompletionStatus.PartiallyCompleted;
            }

            if (FailedCount == 0 && ErrorMessages.Count == 0) return CleanupCompletionStatus.Clean;
            if (TotalItemsFreed > 0 && FailedCount > 0) return CleanupCompletionStatus.CompletedWithWarnings;
            if (TotalItemsFreed > 0 && FailedCount == 0) return CleanupCompletionStatus.Clean;
            if (FailedCount > 0 && TotalItemsFreed == 0) return CleanupCompletionStatus.Failed;
            return CleanupCompletionStatus.CompletedWithWarnings;
        }
    }

    public bool Success => CompletionStatus is CleanupCompletionStatus.Clean or CleanupCompletionStatus.CompletedWithWarnings;

    // These four were four more O(n) LINQ passes over AuditRecords, recomputed on every
    // property read - and AuditRecords grows to one entry per file across a 16-way parallel
    // loop, so this is O(files) per read on the largest list in the pipeline. MainWindow
    // reads all four while rendering the result. One memoized pass instead.
    private AuditCountSummary? _auditCounts;

    private AuditCountSummary AuditCounts
    {
        get
        {
            if (_auditCounts is not null) return _auditCounts;

            var counts = new AuditCountSummary();
            foreach (var record in AuditRecords)
            {
                if (record.ErrorCategory == CleanupErrorCategory.FileLocked)
                {
                    counts.InUseLocked++;
                }

                bool recentShield = record.MatchedRule == "RecentModificationShield";
                if (recentShield)
                {
                    counts.RecentShielded++;
                }

                // Review-required skips are their own class (ReviewRequiredCount), not
                // policy protection - counting them here double-labelled one file.
                if (record.Status == DeletionAuditStatus.SkippedPolicy && !recentShield &&
                    record.IntendedAction != IntendedCleanupAction.SkipReviewRequired)
                {
                    counts.PolicyProtected++;
                }

                if (record.Status == DeletionAuditStatus.Failed &&
                    record.ErrorCategory != CleanupErrorCategory.FileLocked)
                {
                    counts.FailedExecution++;
                }
            }

            return _auditCounts = counts;
        }
    }

    /// <summary>
    /// Invalidates the memoized audit counts. The executor populates AuditRecords while
    /// building the result, so anything that adds records after the counts have been read
    /// must call this.
    /// </summary>
    public void InvalidateAuditCounts() => _auditCounts = null;

    private sealed class AuditCountSummary
    {
        public int InUseLocked;
        public int RecentShielded;
        public int PolicyProtected;
        public int FailedExecution;
    }

    /// <summary>
    /// Total count of items that could not be deleted because an active process held a lock or sharing violation occurred.
    /// </summary>
    public int InUseLockedCount => AuditCounts.InUseLocked;

    /// <summary>
    /// Total count of items safely preserved because they were created/modified within the 24-hour protection window.
    /// </summary>
    public int RecentShieldedCount => AuditCounts.RecentShielded;

    /// <summary>
    /// Total count of items preserved because they matched safety protection policies (sensitive files, exclusions).
    /// </summary>
    public int PolicyProtectedCount => AuditCounts.PolicyProtected;

    /// <summary>
    /// Total count of items that failed during deletion due to permission, system, or unexpected errors (excluding in-use locks).
    /// </summary>
    public int FailedExecutionCount => AuditCounts.FailedExecution;
}
