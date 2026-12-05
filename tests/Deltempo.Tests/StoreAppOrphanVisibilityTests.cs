using System;
using System.IO;
using WinTempCleaner.Services;
using WinTempCleaner.Services.Providers.CacheResolvers;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// An empty orphan list is not evidence of a clean machine when the AppModel repository
/// could not be read. These tests pin that the resolver reports the difference and that
/// the CLI surfaces it instead of silently claiming zero orphans.
/// </summary>
public class StoreAppOrphanVisibilityTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "deltempo.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir.FullName;
    }

    [Fact]
    public void Resolve_ReportsWhetherEvidenceWasReadable()
    {
        var targets = StoreAppOrphanResolver.Resolve(out var status);

        Assert.NotNull(targets);
        Assert.NotEqual(StoreAppOrphanDetectionStatus.NotChecked, status);
        Assert.Equal(status, StoreAppOrphanResolver.LastDetectionStatus);
        Assert.Equal(status, CleanerService.StoreOrphanDetectionStatus);
    }

    [Fact]
    public void CliScan_ExposesOrphanDetectionStatus()
    {
        string path = Path.Combine(RepoRoot(), "src", "Deltempo.Core", "Services", "CliRunner.Cleaning.cs");
        string text = File.ReadAllText(path);

        int start = text.IndexOf("HandleScanAsync", StringComparison.Ordinal);
        Assert.True(start >= 0, "HandleScanAsync was not found.");
        string method = text[start..];
        int end = method.IndexOf("// ─── SMART CLEAN", StringComparison.Ordinal);
        if (end > 0) method = method[..end];

        Assert.Contains("StoreAppOrphanResolver.Resolve(out var orphanDetectionStatus)", method);
        Assert.Contains("storeAppOrphanDetection = orphanDetectionStatus.ToString()", method);
        Assert.Contains("StoreAppOrphanDetectionStatus.EvidenceUnavailable", method);

        string wpf = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Deltempo.App.Wpf", "MainWindow.xaml.cs"));
        Assert.Contains("StoreAppOrphanDetectionStatus.EvidenceUnavailable", wpf);
    }
}
