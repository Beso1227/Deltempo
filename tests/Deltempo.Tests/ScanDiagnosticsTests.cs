using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Pins the breadcrumbs that make a future "scan is slow" report actionable: the core
/// scanner reports slow directories, the coordinator can report slow partition resolution,
/// and the WPF shell wires that sink into its activity log.
/// </summary>
public class ScanDiagnosticsTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "deltempo.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir.FullName;
    }

    private static string Read(params string[] parts)
        => File.ReadAllText(Path.Combine(new[] { RepoRoot() }.Concat(parts).ToArray()));

    [Fact]
    public void ScanPipeline_ReportsSlowDirectoriesAndVolumeResolution()
    {
        // The scanner moved to the Scanning partial during the file split; pin the
        // behaviour across the partial family, not one particular file.
        string core = Read("src", "Deltempo.Core", "Services", "CleanerService.cs")
            + Read("src", "Deltempo.Core", "Services", "CleanerService.Scanning.cs");
        Assert.Contains("[Scan timing]", core);

        string coordinator = Read("src", "Deltempo.Core", "Scanning", "VolumeScanCoordinator.cs");
        Assert.Contains("Action<string, TimeSpan>? diagnostics = null", coordinator);
        Assert.Contains("diagnostics?.Invoke(key, Stopwatch.GetElapsedTime(start))", coordinator);

        string wpf = Read("src", "Deltempo.App.Wpf", "MainWindow.Cleaning.cs");
        Assert.Contains("diagnostics: (volume, elapsed)", wpf);
    }
}
