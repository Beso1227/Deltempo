using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;
using WinTempCleaner.Core.Cleaning;
using WinTempCleaner.Models;
using WinTempCleaner.Services;

namespace WinTempCleaner.Core.AiClean;

public enum AiCleanStage
{
    Welcome,
    Drive,
    Agent,
    Plan,
    Clean,
    Report
}

public enum AiCleanProvenance
{
    Local,
    Ai
}

public enum AiCleanFallbackReason
{
    None,
    Disabled,
    ConsentRequired,
    BuiltInProvider,
    InvalidSettings,
    Timeout,
    ProviderFailure,
    MalformedResponse,
    Cancelled,
    CleanupRunning
}

public enum AiCleanReportStatus
{
    Completed,
    CompletedWithWarnings,
    Cancelled,
    Failed
}

public enum AiCleanScopeStatus
{
    NotStarted,
    Completed,
    CompletedWithWarnings,
    Cancelled,
    Stopped,
    Failed
}

public enum AiCleanAiAvailability
{
    Available,
    Disabled,
    ConsentRequired,
    BuiltInProvider,
    InvalidSettings
}

/// <summary>
/// Measured facts for one ready drive. Every byte value is read from DriveInfo or supplied
/// by a test fake; the UI never derives or estimates capacity figures.
/// </summary>
public sealed record AiCleanDriveInfo(
    string RootPath,
    string DisplayName,
    string VolumeLabel,
    string FileSystem,
    DriveType DriveType,
    bool IsReady,
    long TotalBytes,
    long FreeBytes,
    long UsedBytes,
    bool IsSystemDrive,
    string? UnavailableReason)
{
    public bool IsAvailable => IsReady && string.IsNullOrEmpty(UnavailableReason);
}

/// <summary>A registered scope that was deliberately not scanned, with a truthful reason.</summary>
public sealed record AiCleanSkippedScope(string ScopeId, string Name, string Reason);

/// <summary>
/// One deterministic scan result for a registered scope on the selected volume. The plan
/// and target stay in memory only; the persisted report contains aggregates, not paths.
/// </summary>
public sealed class AiCleanScanScope
{
    public TargetFolderInfo Target { get; init; } = new();
    public CleanupPlan Plan { get; init; } = new();

    public string ScopeId => Target.Id;
    public string Name => Target.Name;
    public string Category => Target.Category;
    public string Description => Target.Description;
    public IReadOnlyList<string> ResolvedDirectories =>
        Target.ResolvedDirectoriesOverride is { Count: > 0 } dirs
            ? dirs.ToArray()
            : Array.Empty<string>();

    public long DiscoveredBytes => Plan.DiscoveredBytes;
    public int DiscoveredCount => Plan.DiscoveredCount;
    public long EligibleBytes => Plan.EligibleBytes;
    public int EligibleCount => Plan.EligibleCount;
    public long ProtectedBytes => Plan.ProtectedBytes;
    public int ProtectedCount => Plan.ProtectedCount;
    public long ReviewRequiredBytes => Plan.ReviewRequiredBytes;
    public int ReviewRequiredCount => Plan.ReviewRequiredCount;
    public long UnknownBytes => Plan.UnknownBytes;
    public int UnknownCount => Plan.UnknownCount;
    public int RequiresAdmin => Target.RequiresAdmin ? 1 : 0;
}

/// <summary>
/// Complete read-only scan output. Constructed only by <see cref="AiCleanService"/>; scopes
/// are snapshots from deterministic planning and carry no AI-supplied paths.
/// </summary>
public sealed class AiCleanScanResult
{
    public string VolumeRoot { get; init; } = string.Empty;
    public AiCleanDriveInfo Drive { get; init; } = new(
        string.Empty, string.Empty, string.Empty, string.Empty, DriveType.Unknown,
        false, 0, 0, 0, false, LocalizationService.Get("AiCleanDriveNoSelection"));
    public DateTime ScannedUtc { get; init; } = DateTime.UtcNow;
    public bool SafetyShieldEnabled { get; init; } = true;
    public bool SendToRecycleBin { get; init; }
    public IReadOnlyList<AiCleanScanScope> Scopes { get; init; } = Array.Empty<AiCleanScanScope>();
    public IReadOnlyList<AiCleanSkippedScope> SkippedScopes { get; init; } = Array.Empty<AiCleanSkippedScope>();

    /// <summary>Advisory AI or local narration attached by <see cref="AiCleanService"/>.</summary>
    public AiCleanNarration? Narration { get; internal set; }

    public long DiscoveredBytes => Scopes.Sum(s => s.DiscoveredBytes);
    public int DiscoveredCount => Scopes.Sum(s => s.DiscoveredCount);
    public long EligibleBytes => Scopes.Sum(s => s.EligibleBytes);
    public int EligibleCount => Scopes.Sum(s => s.EligibleCount);
    public long ProtectedBytes => Scopes.Sum(s => s.ProtectedBytes);
    public int ProtectedCount => Scopes.Sum(s => s.ProtectedCount);
    public long ReviewRequiredBytes => Scopes.Sum(s => s.ReviewRequiredBytes);
    public int ReviewRequiredCount => Scopes.Sum(s => s.ReviewRequiredCount);
    public long UnknownBytes => Scopes.Sum(s => s.UnknownBytes);
    public int UnknownCount => Scopes.Sum(s => s.UnknownCount);
}

public sealed record AiCleanPlanPriority(string ScopeId, int Rank, string Reason);

public sealed class AiCleanNarration
{
    public string Headline { get; init; } = string.Empty;
    public string Narration { get; init; } = string.Empty;
    public IReadOnlyList<AiCleanPlanPriority> Priorities { get; init; } = Array.Empty<AiCleanPlanPriority>();
    public AiCleanProvenance Provenance { get; init; } = AiCleanProvenance.Local;
    public string ProviderUsed { get; init; } = string.Empty;
    public AiCleanFallbackReason FallbackReason { get; init; } = AiCleanFallbackReason.None;
}

public sealed record AiCleanGreeting(
    string Text,
    AiCleanProvenance Provenance,
    string ProviderUsed,
    AiCleanFallbackReason FallbackReason);

public sealed record AiCleanGreetingContext(
    string VolumeRoot,
    string DriveDisplayName,
    bool HasDrive);

public sealed record AiCleanProgress(
    AiCleanStage Stage,
    int Completed,
    int Total,
    string ScopeName,
    string Message,
    double Fraction);

/// <summary>
/// Immutable, validated plan that passed explicit user confirmation. The constructor is
/// internal so no UI or AI path can instantiate an executable plan directly.
/// </summary>
public sealed class AiCleanConfirmedPlan
{
    internal AiCleanConfirmedPlan(
        string volumeRoot,
        AiCleanDriveInfo drive,
        DateTime confirmedUtc,
        IReadOnlyList<AiCleanScanScope> scopes,
        IReadOnlyList<string> allowedRoots,
        string fingerprint,
        bool safetyShieldEnabled,
        bool sendToRecycleBin,
        AiCleanNarration? narration,
        long scannedDiscoveredBytes,
        int scannedDiscoveredCount,
        long scannedEligibleBytes,
        int scannedEligibleCount,
        long scannedProtectedBytes,
        long scannedReviewRequiredBytes,
        long scannedUnknownBytes)
    {
        VolumeRoot = volumeRoot;
        Drive = drive;
        ConfirmedUtc = confirmedUtc;
        Scopes = scopes;
        AllowedRoots = allowedRoots;
        Fingerprint = fingerprint;
        SafetyShieldEnabled = safetyShieldEnabled;
        SendToRecycleBin = sendToRecycleBin;
        Narration = narration;
        ScannedDiscoveredBytes = scannedDiscoveredBytes;
        ScannedDiscoveredCount = scannedDiscoveredCount;
        ScannedEligibleBytes = scannedEligibleBytes;
        ScannedEligibleCount = scannedEligibleCount;
        ScannedProtectedBytes = scannedProtectedBytes;
        ScannedReviewRequiredBytes = scannedReviewRequiredBytes;
        ScannedUnknownBytes = scannedUnknownBytes;
    }

    public string VolumeRoot { get; }
    public AiCleanDriveInfo Drive { get; }
    public DateTime ConfirmedUtc { get; }
    public IReadOnlyList<AiCleanScanScope> Scopes { get; }
    public IReadOnlyList<string> AllowedRoots { get; }
    public string Fingerprint { get; }
    public bool SafetyShieldEnabled { get; }
    public bool SendToRecycleBin { get; }
    public AiCleanNarration? Narration { get; }

    public long ScannedDiscoveredBytes { get; }
    public int ScannedDiscoveredCount { get; }
    public long ScannedEligibleBytes { get; }
    public int ScannedEligibleCount { get; }
    public long ScannedProtectedBytes { get; }
    public long ScannedReviewRequiredBytes { get; }
    public long ScannedUnknownBytes { get; }

    public long SelectedEligibleBytes => Scopes.Sum(s => s.EligibleBytes);
    public int SelectedEligibleCount => Scopes.Sum(s => s.EligibleCount);
    public long SelectedProtectedBytes => Scopes.Sum(s => s.ProtectedBytes);
    public long SelectedReviewRequiredBytes => Scopes.Sum(s => s.ReviewRequiredBytes);
}

public sealed class AiCleanScopeOutcome
{
    public string ScopeId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public bool Attempted { get; init; }
    public bool Completed { get; init; }
    public long PlannedEligibleBytes { get; init; }
    public int PlannedEligibleCount { get; init; }
    public long VerifiedReclaimedBytes { get; init; }
    public long RecycledBytes { get; init; }
    public int FilesDeleted { get; init; }
    public int FilesRecycled { get; init; }
    public int FilesSkipped { get; init; }
    public int FilesFailed { get; init; }
    public int FilesInUseLocked { get; init; }
    public int FilesRecentShielded { get; init; }
    public int FilesPolicyProtected { get; init; }
    public AiCleanScopeStatus Status { get; init; }
    public string StatusMessage { get; init; } = string.Empty;
    public string? ErrorMessage { get; init; }
}

/// <summary>
/// Persisted report. Verified reclaim (successful permanent deletions reported by the
/// transaction) is intentionally separate from RecycledBytes and from the measured
/// volume free-space delta, which can include unrelated system activity.
/// </summary>
public sealed class AiCleanReport
{
    public string ReportId { get; init; } = Guid.NewGuid().ToString("N");
    public string VolumeRoot { get; init; } = string.Empty;
    public string DriveDisplayName { get; init; } = string.Empty;
    public string DriveVolumeLabel { get; init; } = string.Empty;
    public string DriveFileSystem { get; init; } = string.Empty;
    public DateTime StartedUtc { get; init; }
    public DateTime CompletedUtc { get; init; }
    public AiCleanReportStatus Status { get; init; }
    public bool WasCancelled { get; init; }
    public bool SafetyShieldEnabled { get; init; }
    public bool SendToRecycleBin { get; init; }
    public long ScannedDiscoveredBytes { get; init; }
    public int ScannedDiscoveredCount { get; init; }
    public long ScannedEligibleBytes { get; init; }
    public int ScannedEligibleCount { get; init; }
    public long ScannedProtectedBytes { get; init; }
    public long ScannedReviewRequiredBytes { get; init; }
    public long ScannedUnknownBytes { get; init; }
    public long SelectedEligibleBytes { get; init; }
    public int SelectedEligibleCount { get; init; }
    public long SelectedProtectedBytes { get; init; }
    public long SelectedReviewRequiredBytes { get; init; }
    public long VerifiedReclaimedBytes { get; init; }
    public long RecycledBytes { get; init; }
    public int FilesDeleted { get; init; }
    public int FilesRecycled { get; init; }
    public int FilesSkipped { get; init; }
    public int FilesFailed { get; init; }
    public int TotalFilesInUse { get; init; }
    public int TotalFilesRecentShielded { get; init; }
    public int TotalFilesPolicyProtected { get; init; }
    public long? VolumeFreeSpaceBeforeBytes { get; init; }
    public long? VolumeFreeSpaceAfterBytes { get; init; }
    public long? VolumeFreeSpaceDeltaBytes { get; init; }
    public string? VolumeFreeSpaceError { get; init; }
    public long ElapsedMilliseconds { get; init; }
    public List<AiCleanScopeOutcome> Scopes { get; init; } = new();
    public AiCleanProvenance AiProvenance { get; init; } = AiCleanProvenance.Local;
    public string AiProviderUsed { get; init; } = string.Empty;
    public AiCleanFallbackReason AiFallbackReason { get; init; } = AiCleanFallbackReason.None;
    public string? AiHeadline { get; init; }
    public string? AiNarration { get; init; }
    public string? ErrorMessage { get; init; }

    [JsonIgnore]
    public string? PersistedPath { get; internal set; }

    [JsonIgnore]
    public string? PersistenceError { get; internal set; }
}

public sealed record AiCleanReportSaveResult(bool Success, string Path, string? Error);

public sealed record AiCleanPlanValidationResult(bool IsValid, AiCleanConfirmedPlan? Plan, string? Error)
{
    public static AiCleanPlanValidationResult Invalid(string error) => new(false, null, error);
}
