using CommunityToolkit.Mvvm.ComponentModel;
using WinTempCleaner.Models;

namespace WinTempCleaner.ViewModels;

/// <summary>
/// Presentation logic for the cleaning pipeline, extracted from MainWindow
/// code-behind (MVVM Phase 1) so selection aggregation, confirmation copy,
/// and elevation requirements are unit-testable without a WPF Application
/// context. Phase 2 will surface these results through INotifyPropertyChanged
/// properties instead of code-behind control assignment.
/// </summary>
public sealed class CleaningPipelineViewModel : ObservableObject
{
    /// <summary>
    /// Aggregated hero/button state for the currently selected categories.
    /// </summary>
    public sealed record SelectionSummary(
        long SelectedBytes,
        long SelectedFiles,
        int SafeCategories,
        int ReviewCategories,
        int SelectedCategoryCount,
        string HeroSizeText,
        string CleanButtonText,
        string HeroSubtext);

    /// <summary>
    /// Confirmation modal content derived from the pending cleanup request.
    /// </summary>
    public sealed record ConfirmationPreview(
        string EstimatedSizeText,
        string ShieldText,
        bool IsShieldActive,
        bool IsRecycleBinMode,
        string DeletionModeTitle,
        string DeletionModeDescription,
        long EstimatedFileCount,
        string CategorySummary);

    /// <summary>
    /// Selected categories that cannot be cleaned with the current process token.
    /// </summary>
    public sealed record ElevationRequirement(bool RequiresElevation, IReadOnlyList<string> BlockedCategoryNames);

    /// <summary>
    /// Aggregates the selected categories into the hero size, action button
    /// label, and breakdown subtext. Mirrors the original RecalculateTotals
    /// semantics exactly (review classification is driven by the SafetyBadge text).
    /// </summary>
    public static SelectionSummary ComputeSelectionSummary(IEnumerable<TargetFolderInfo> targets)
    {
        var selected = targets.Where(t => t.IsSelected).ToList();

        long selectedBytes = 0;
        long selectedFiles = 0;

        foreach (var target in selected)
        {
            selectedBytes += target.SizeBytes;
            selectedFiles += target.FileCount;
        }

        // The subtext makes three claims the old version got wrong:
        //  - "across N categories" counted every selected category, including
        //    zero-byte and unscanned ones the clean would never touch. Only
        //    categories that actually contribute bytes belong in that number.
        //  - "(100% verified safe)" came from the static SafetyBadge text alone,
        //    ignoring what the scan actually found in those categories. A
        //    category whose scan held files back (ReviewRequiredBytes or
        //    ProtectedBytes > 0) is not "100% verified safe" no matter what its
        //    badge says.
        //  - DISM (WinUpdateCleanup) and driver-store (DeviceDriverPackages)
        //    sizes are provider estimates, not measured file bytes, so an
        //    aggregate containing them must say so instead of presenting an
        //    exact-looking total.
        var contributing = selected.Where(t => t.SizeBytes > 0).ToList();

        int reviewCount = contributing.Count(t =>
            t.SafetyBadge.Contains("REVIEW", StringComparison.OrdinalIgnoreCase) ||
            t.ReviewRequiredBytes > 0);
        int safeCount = contributing.Count - reviewCount;
        bool hasHeldBack = contributing.Any(t => t.ProtectedBytes > 0);
        bool hasEstimates = contributing.Any(t =>
            string.Equals(t.Id, "WinUpdateCleanup", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(t.Id, "DeviceDriverPackages", StringComparison.OrdinalIgnoreCase));

        string formattedSize = TargetFolderInfo.FormatBytes(selectedBytes);
        string cleanButtonText = $"Clean Selected ({formattedSize})";

        string heroSubtext;
        if (selectedBytes == 0)
        {
            heroSubtext = "Selected categories are clean or ready for scan";
        }
        else
        {
            string breakdown = reviewCount > 0
                ? $" ({safeCount} safe, {reviewCount} review required)"
                : hasHeldBack
                    ? " (held-back files excluded)"
                    : " (100% verified safe)";
            string estimateNote = hasEstimates ? " · includes DISM/driver estimates" : string.Empty;
            heroSubtext = $"{selectedFiles:N0} junk items selected across {contributing.Count} categories{breakdown}{estimateNote}";
        }

        return new SelectionSummary(
            selectedBytes,
            selectedFiles,
            safeCount,
            reviewCount,
            selected.Count,
            formattedSize,
            cleanButtonText,
            heroSubtext);
    }

    /// <summary>
    /// Ticks exactly the scopes Smart Clean / Select Safe may run without further
    /// consent: safe-mode eligible, not an orphaned app folder, and not an irreversible
    /// special scope. &#34;Safe&#34; must not mean &#34;everything that is not an orphan&#34; — the
    /// irreversible DISM component-store scope reports
    /// <see cref="TargetFolderInfo.IsSafeModeEligible"/> = false, and a one-click Smart
    /// Clean must never opt the user into it. The Recycle Bin and restore-point scopes
    /// keep the default eligible=true because that flag describes the 24-hour shield,
    /// not unattended safety, so they are excluded here explicitly: emptying the
    /// Recycle Bin and deleting the oldest shadow copy are irreversible actions a
    /// one-click path must not decide on the user's behalf.
    /// </summary>
    public static void SelectSafeTargets(IEnumerable<TargetFolderInfo> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);

        foreach (var target in targets)
        {
            target.IsSelected = !target.IsOrphanedAppFolder && target.IsSafeModeEligible
                                && !target.IsSpecialShellTarget && target.Id != "SystemRestorePoints";
        }
    }

    /// <summary>
    /// Builds the confirmation modal content: estimated size, safety-shield state,
    /// deletion mode (Recycle Bin vs permanent), and the category summary sentence.
    /// </summary>
    public static ConfirmationPreview BuildConfirmationPreview(
        IReadOnlyList<TargetFolderInfo> selectedTargets,
        bool safeMode,
        bool recycleBin)
    {
        ArgumentNullException.ThrowIfNull(selectedTargets);

        long totalEstimatedBytes = selectedTargets.Sum(t => t.SizeBytes);
        long totalEstimatedFiles = selectedTargets.Sum(t => (long)t.FileCount);

        var categoryNames = selectedTargets.Select(t => t.Name).ToList();
        string categoryList = categoryNames.Count <= 5
            ? string.Join(", ", categoryNames)
            : string.Join(", ", categoryNames.Take(5)) + $" and {categoryNames.Count - 5} more";

        string categorySummary =
            $"Cleaning {selectedTargets.Count} selected categories ({totalEstimatedFiles:N0} estimated files). " +
            $"Categories: {categoryList}. System integrity, user credentials, and personal files remain 100% protected.";

        // Irreversible scopes state their consequence in the same dialog the user confirms,
        // rather than only in a tooltip they may never open.
        var irreversibleWarnings = selectedTargets
            .Select(t => t.IrreversibleWarning)
            .OfType<string>()
            .Where(w => !string.IsNullOrWhiteSpace(w))
            .Select(w => w.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (irreversibleWarnings.Count > 0)
        {
            categorySummary += " " + string.Join(" ", irreversibleWarnings);
        }

        return new ConfirmationPreview(
            TargetFolderInfo.FormatBytes(totalEstimatedBytes),
            safeMode ? "Safety Shield: Active" : "Safety Shield: Disabled",
            safeMode,
            recycleBin,
            recycleBin ? "Recycle Bin Protection: Active" : "Permanent Deletion: Active",
            recycleBin
                ? "Files will be moved to the Windows Recycle Bin and can be restored if needed."
                : "Files will be permanently deleted from disk to maximize free space and cannot be restored.",
            totalEstimatedFiles,
            categorySummary);
    }

    /// <summary>
    /// Detects selected categories that require an elevated token but are not
    /// accessible in the current session (RequiresAdmin and access was denied
    /// at target initialization). Drives the UAC re-launch prompt before cleanup.
    /// </summary>
    public static ElevationRequirement GetElevationRequirement(IEnumerable<TargetFolderInfo> selectedTargets)
    {
        var blocked = selectedTargets
            .Where(t => t.RequiresAdmin && !t.HasAccess)
            .Select(t => t.Name)
            .ToList();

        return new ElevationRequirement(blocked.Count > 0, blocked);
    }

    /// <summary>
    /// Determines whether a target passes the active filter chip and search term.
    /// Mirrors the original FilterTargetPredicate semantics exactly: unknown or
    /// "ALL" tags apply no category filtering; search matches name, description,
    /// category, and folder path (OrdinalIgnoreCase); whitespace search passes all.
    /// </summary>
    public static bool MatchesFilter(TargetFolderInfo target, string? filterTag, string? searchText)
    {
        ArgumentNullException.ThrowIfNull(target);

        // 1. Tag filter
        if (filterTag == "SAFE" && !target.IsSafeModeEligible) return false;
        if (filterTag == "SYSTEM" &&
            !target.Category.Contains("System", StringComparison.OrdinalIgnoreCase) &&
            !target.Category.Contains("Driver", StringComparison.OrdinalIgnoreCase) &&
            !target.Category.Contains("Diagnostics", StringComparison.OrdinalIgnoreCase) &&
            !target.Category.Contains("Security", StringComparison.OrdinalIgnoreCase) &&
            !target.Category.Contains("Storage", StringComparison.OrdinalIgnoreCase) &&
            !target.Category.Contains("SO", StringComparison.OrdinalIgnoreCase)) return false;
        if (filterTag == "GAMING" &&
            !target.Category.Contains("Gaming", StringComparison.OrdinalIgnoreCase) &&
            !target.Category.Contains("Shader", StringComparison.OrdinalIgnoreCase) &&
            !target.Category.Contains("GPU", StringComparison.OrdinalIgnoreCase)) return false;
        if (filterTag == "MEDIA" &&
            !target.Category.Contains("Media", StringComparison.OrdinalIgnoreCase) &&
            !target.Category.Contains("App", StringComparison.OrdinalIgnoreCase) &&
            !target.Category.Contains("Browser", StringComparison.OrdinalIgnoreCase) &&
            !target.Category.Contains("Store", StringComparison.OrdinalIgnoreCase) &&
            !target.Category.Contains("Dev", StringComparison.OrdinalIgnoreCase) &&
            !target.Category.Contains("User", StringComparison.OrdinalIgnoreCase) &&
            !target.Category.Contains("Creator", StringComparison.OrdinalIgnoreCase)) return false;

        if (filterTag == "DEV" &&
            !target.Category.Contains("Dev", StringComparison.OrdinalIgnoreCase) &&
            !target.Category.Contains("Package", StringComparison.OrdinalIgnoreCase) &&
            !target.Name.Contains("JetBrains", StringComparison.OrdinalIgnoreCase)) return false;
        if (filterTag == "RULEPACK" &&
            !string.Equals(target.DiscoveryTag, "[Rulepack]", StringComparison.OrdinalIgnoreCase)) return false;

        // 2. Search text filter
        if (string.IsNullOrWhiteSpace(searchText)) return true;

        var term = searchText.Trim();
        return target.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
            || target.Description.Contains(term, StringComparison.OrdinalIgnoreCase)
            || target.Category.Contains(term, StringComparison.OrdinalIgnoreCase)
            || target.FolderPath.Contains(term, StringComparison.OrdinalIgnoreCase)
            || (!string.IsNullOrEmpty(target.DiscoveryTag) && target.DiscoveryTag.Contains(term, StringComparison.OrdinalIgnoreCase));
    }
}
