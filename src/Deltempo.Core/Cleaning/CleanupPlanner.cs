using System.IO;
using WinTempCleaner.Core.Diagnostics;
using WinTempCleaner.Core.Safety;
using WinTempCleaner.Core.Scanning;

namespace WinTempCleaner.Core.Cleaning;

/// <summary>
/// Deterministic planning engine that scans filesystem locations and produces a CleanupPlan.
/// Both Dry-Run simulation and Live execution share this exact planner to guarantee zero discrepancy.
/// </summary>
public static class CleanupPlanner
{
    public static CleanupPlan CreatePlan(
        string scopeId,
        string scopeName,
        IEnumerable<string> directories,
        string category = "General",
        bool apply24HourShield = true,
        bool sendToRecycleBin = false,
        CancellationToken ct = default,
        string? volumeRoot = null,
        IReadOnlySet<string>? allowedFilePaths = null,
        IReadOnlyDictionary<string, PlannedFileAction>? confirmedActions = null)
    {
        ArgumentNullException.ThrowIfNull(directories);

        // Optional drive-volume containment for volume-scoped runs (AI Clean). An invalid
        // root fails closed: the planner emits an empty plan instead of scanning any path.
        string? scopedVolumeRoot = null;
        if (volumeRoot is not null)
        {
            if (!VolumeScopePolicy.TryNormalizeVolumeRoot(volumeRoot, out scopedVolumeRoot))
            {
                return new CleanupPlan
                {
                    ScopeId = scopeId,
                    ScopeName = scopeName,
                    Actions = new List<PlannedFileAction>()
                };
            }
        }

        using var operation = LiveDiagnostics.BeginOperation("plan");

        // Actions are accumulated into a local List and handed to the plan at the end. Writing
        // them one at a time through the public Actions list is the same cost, but doing it
        // directly also means no opportunity to pre-size. More importantly, this keeps the
        // plan's memoized totals valid: the list is never mutated after assignment.
        var actions = new List<PlannedFileAction>();

        // Canonicalize the scope roots ONCE so both the scanner and the per-file safety
        // engine work with canonical paths. The raw `directories` strings previously went
        // into Analyze as allowedRoots, where every file re-canonicalized every root.
        var canonicalDirectories = new List<string>();
        foreach (var dir in directories)
        {
            if (ct.IsCancellationRequested) break;
            if (string.IsNullOrWhiteSpace(dir) || (!Directory.Exists(dir) && !File.Exists(dir))) continue;

            string canonicalDir = PathSecurity.NormalizeCanonicalPath(dir);
            if (string.IsNullOrEmpty(canonicalDir)) continue;

            if (scopedVolumeRoot is not null &&
                !VolumeScopePolicy.IsPathOnVolume(canonicalDir, scopedVolumeRoot))
            {
                continue;
            }

            // A reparse check on the whole path only sees the leaf: a real
            // subfolder reached through an intermediate junction carries no
            // ReparsePoint bit. Check every component so aliased roots are
            // skipped instead of enumerated through the link.
            if (PathSecurity.IsReparsePointOrLink(canonicalDir) ||
                PathSecurity.HasReparsePointComponent(canonicalDir))
            {
                continue;
            }

            canonicalDirectories.Add(canonicalDir);
        }

        foreach (var canonicalDir in canonicalDirectories)
        {
            try
            {
                NativeFileScanner.ScanDirectory(canonicalDir, file =>
                {
                    if (ct.IsCancellationRequested) return;

                    try
                    {
                        string? canonicalFile = null;
                        if (allowedFilePaths is not null || confirmedActions is not null)
                        {
                            canonicalFile = PathSecurity.NormalizeCanonicalPath(file.FullPath);
                            if (string.IsNullOrEmpty(canonicalFile))
                            {
                                return;
                            }
                        }

                        if (allowedFilePaths is not null && !allowedFilePaths.Contains(canonicalFile!))
                        {
                            return;
                        }

                        if (confirmedActions is not null)
                        {
                            // A plan the user already confirmed is executed as confirmed:
                            // time-sensitive reclassification (e.g. a ReviewRequired file
                            // whose 24h shield elapsed) must not turn a skipped file into a
                            // deletion. Only files present in the confirmed plan are acted on.
                            if (confirmedActions.TryGetValue(canonicalFile!, out PlannedFileAction? confirmed))
                            {
                                actions.Add(new PlannedFileAction
                                {
                                    FilePath = file.FullPath,
                                    FileName = file.FileName,
                                    SizeBytes = confirmed.SizeBytes,
                                    Category = category,
                                    SafetyTier = confirmed.SafetyTier,
                                    Reason = confirmed.Reason,
                                    MatchedRule = confirmed.MatchedRule,
                                    Action = confirmed.Action,
                                    LastModified = confirmed.LastModified,
                                    PlannedSizeBytes = confirmed.PlannedSizeBytes
                                });
                            }

                            return;
                        }

                        var safetyResult = FileSafetyEngine.Analyze(
                            filePath: file.FullPath,
                            fileName: file.FileName,
                            category: category,
                            sizeBytes: file.SizeBytes,
                            lastModified: file.LastWriteTimeUtc,
                            allowedRoot: canonicalDir,
                            apply24HourThreshold: apply24HourShield,
                            allowedRoots: canonicalDirectories,
                            knownAttributes: file.Attributes);

                        var intendedAction = DetermineAction(safetyResult.Tier, sendToRecycleBin, apply24HourShield);

                        actions.Add(new PlannedFileAction
                        {
                            FilePath = file.FullPath,
                            FileName = file.FileName,
                            SizeBytes = file.SizeBytes,
                            Category = category,
                            SafetyTier = safetyResult.Tier,
                            Reason = safetyResult.Explanation,
                            MatchedRule = safetyResult.MatchedRule,
                            Action = intendedAction,
                            LastModified = file.LastWriteTimeUtc,
                            PlannedSizeBytes = file.SizeBytes
                        });
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Trace.WriteLine($"[Deltempo Planner] File skipped: {ex.Message}");
                        LiveDiagnostics.Event("planner", "skip", new { scope = scopeId, dir = canonicalDir, reason = ex.Message });
                    }
                }, ct, recurse: true);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"[Deltempo Planner] Dir skipped: {ex.Message}");
                LiveDiagnostics.Event("planner", "skip", new { scope = scopeId, dir = canonicalDir, reason = ex.Message });
            }
        }

        var plan = new CleanupPlan
        {
            ScopeId = scopeId,
            ScopeName = scopeName,
            Actions = actions
        };

        return plan;
    }

    private static IntendedCleanupAction DetermineAction(SafetyRiskTier tier, bool sendToRecycleBin, bool apply24HourShield) => tier switch
    {
        SafetyRiskTier.Safe => sendToRecycleBin
            ? IntendedCleanupAction.MoveToRecycleBin
            : IntendedCleanupAction.DeletePermanently,

        SafetyRiskTier.LowRisk => sendToRecycleBin
            ? IntendedCleanupAction.MoveToRecycleBin
            : IntendedCleanupAction.DeletePermanently,

        SafetyRiskTier.ReviewRequired => IntendedCleanupAction.SkipReviewRequired,

        // Non-negotiable invariant: PROTECTED is strictly never deletable under any circumstance
        SafetyRiskTier.Protected => IntendedCleanupAction.SkipProtected,

        // When 24-hour shield is disabled (e.g. pure cache scope or explicit --unsafe flag),
        // unclassified non-protected files in the target scope are eligible for cleaning.
        // When the shield IS active (default safe mode), UNKNOWN files are strictly protected.
        SafetyRiskTier.Unknown when !apply24HourShield => sendToRecycleBin
            ? IntendedCleanupAction.MoveToRecycleBin
            : IntendedCleanupAction.DeletePermanently,

        _ => IntendedCleanupAction.SkipProtected
    };
}
