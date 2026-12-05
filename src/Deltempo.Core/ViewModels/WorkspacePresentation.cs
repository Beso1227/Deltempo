using WinTempCleaner.Models;
using WinTempCleaner.Services;

namespace WinTempCleaner.ViewModels;

/// <summary>
/// Pure presentation logic extracted from WPF code-behind so it can be unit-tested
/// without a WPF Application context. The shells keep only control manipulation.
/// </summary>
public static class WorkspacePresentation
{
    /// <summary>
    /// Mirrors MainWindow.LargeFiles.FilterLargeFileItem: an ALL tag applies no filter,
    /// SAFE/RISK split on the AI verdict, anything else matches the category name.
    /// </summary>
    public static bool MatchesLargeFileFilter(LargeFileInfo item, string? categoryTag)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (string.IsNullOrWhiteSpace(categoryTag) ||
            string.Equals(categoryTag, "ALL", StringComparison.OrdinalIgnoreCase))
            return true;

        if (string.Equals(categoryTag, "SAFE", StringComparison.OrdinalIgnoreCase)) return item.IsAiSafe;
        if (string.Equals(categoryTag, "RISK", StringComparison.OrdinalIgnoreCase)) return !item.IsAiSafe;

        return string.Equals(categoryTag, item.Category, StringComparison.OrdinalIgnoreCase);
    }

    public sealed record LargeFileSelectionSummary(
        int SelectedCount,
        long SelectedBytes,
        string SummaryText,
        string ButtonText,
        bool CanRecycle);

    /// <summary>
    /// Aggregates the large-file selection into the two labels and the button state.
    /// </summary>
    public static LargeFileSelectionSummary ComputeLargeFileSelectionSummary(IEnumerable<LargeFileInfo> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        var selected = files.Where(f => f.IsSelected).ToList();
        long bytes = selected.Sum(f => f.SizeBytes);
        string formatted = TargetFolderInfo.FormatBytes(bytes);

        return new LargeFileSelectionSummary(
            selected.Count,
            bytes,
            $"Selected: {selected.Count} files ({formatted})",
            $"Recycle Selected ({formatted})",
            selected.Count > 0);
    }

    /// <summary>
    /// AppData footprint row data. Colours stay as hex strings so Core never takes a
    /// dependency on WPF brushes; the shell resolves them at bind time.
    /// </summary>
    public sealed record FootprintRowData(
        string Name,
        string Path,
        string FormattedSize,
        double SharePercent,
        string BadgeText,
        string BadgeForeground,
        string BadgeBackground,
        string BarColor);

    /// <summary>
    /// Largest-relative share and honest badge for each measured AppData folder.
    /// </summary>
    public static IReadOnlyList<FootprintRowData> BuildFootprintRows(IReadOnlyCollection<AppDataFootprintEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        long largest = entries.Count > 0 ? entries.Max(e => e.SizeBytes) : 0;
        var rows = new List<FootprintRowData>(entries.Count);

        foreach (var e in entries)
        {
            double share = largest > 0 ? (double)e.SizeBytes / largest * 100.0 : 0;

            string badgeText;
            string badgeForeground;
            string badgeBackground;
            string barColor;

            if (e.IsProtectedState)
            {
                badgeText = "Protected state";
                badgeForeground = "#F59E0B";
                badgeBackground = "#2A1E16";
                barColor = "#F59E0B";
            }
            else if (e.CoveredByExistingScope)
            {
                badgeText = "Covered by a scope";
                badgeForeground = "#10B981";
                badgeBackground = "#12241C";
                barColor = "#10B981";
            }
            else
            {
                badgeText = "Not currently cleaned";
                badgeForeground = "#94A3B8";
                badgeBackground = "#1B232C";
                barColor = "#64748B";
            }

            rows.Add(new FootprintRowData(
                $"{e.Name}  ·  {e.RootLabel}",
                e.Path,
                TargetFolderInfo.FormatBytes(e.SizeBytes),
                share,
                badgeText,
                badgeForeground,
                badgeBackground,
                barColor));
        }

        return rows;
    }
}
