using System;
using System.Collections.Generic;
using System.Linq;
using WinTempCleaner.Services;
using WinTempCleaner.ViewModels;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Tests for logic extracted from WPF code-behind into Core. These run without any
/// WPF Application context, which was the whole point of the extraction.
/// </summary>
public class WorkspacePresentationTests
{
    [Fact]
    public void LargeFileFilter_AppliesSafeRiskAndCategoryTags()
    {
        var safe = new LargeFileInfo { FileName = "a.dat", Category = "Video", IsAiSafe = true };
        var risky = new LargeFileInfo { FileName = "b.dat", Category = "Installer", IsAiSafe = false };

        Assert.True(WorkspacePresentation.MatchesLargeFileFilter(safe, null));
        Assert.True(WorkspacePresentation.MatchesLargeFileFilter(safe, "ALL"));
        Assert.True(WorkspacePresentation.MatchesLargeFileFilter(safe, "SAFE"));
        Assert.False(WorkspacePresentation.MatchesLargeFileFilter(safe, "RISK"));
        Assert.True(WorkspacePresentation.MatchesLargeFileFilter(risky, "RISK"));
        Assert.True(WorkspacePresentation.MatchesLargeFileFilter(risky, "INSTALLER"));
        Assert.False(WorkspacePresentation.MatchesLargeFileFilter(risky, "Video"));
    }

    [Fact]
    public void LargeFileSelectionSummary_ReflectsOnlySelectedFiles()
    {
        var files = new[]
        {
            new LargeFileInfo { FileName = "a", SizeBytes = 1024, IsSelected = true },
            new LargeFileInfo { FileName = "b", SizeBytes = 2048, IsSelected = false },
            new LargeFileInfo { FileName = "c", SizeBytes = 4096, IsSelected = true }
        };

        var summary = WorkspacePresentation.ComputeLargeFileSelectionSummary(files);

        Assert.Equal(2, summary.SelectedCount);
        Assert.Equal(5120, summary.SelectedBytes);
        Assert.Equal("Selected: 2 files (5.0 KB)", summary.SummaryText);
        Assert.Equal("Recycle Selected (5.0 KB)", summary.ButtonText);
        Assert.True(summary.CanRecycle);

        Assert.False(WorkspacePresentation.ComputeLargeFileSelectionSummary(files.Skip(1).Take(1)).CanRecycle);
    }

    [Fact]
    public void FootprintRows_ReportHonestBadgesAndLargestRelativeShare()
    {
        var entries = new[]
        {
            new AppDataFootprintEntry("c:\\a", "A", "Local", 100, DateTime.UtcNow, true, false),
            new AppDataFootprintEntry("c:\\b", "B", "Roaming", 50, DateTime.UtcNow, false, true),
            new AppDataFootprintEntry("c:\\c", "C", "Local", 25, DateTime.UtcNow, false, false)
        };

        var rows = WorkspacePresentation.BuildFootprintRows(entries);

        Assert.Equal(3, rows.Count);
        Assert.Equal("Protected state", rows[0].BadgeText);
        Assert.Equal("#F59E0B", rows[0].BarColor);
        Assert.Equal(100.0, rows[0].SharePercent, 3);
        Assert.Equal("Covered by a scope", rows[1].BadgeText);
        Assert.Equal(50.0, rows[1].SharePercent, 3);
        Assert.Equal("Not currently cleaned", rows[2].BadgeText);
        Assert.Equal(25.0, rows[2].SharePercent, 3);
        Assert.Contains("A  ·  Local", rows[0].Name);
    }
}
