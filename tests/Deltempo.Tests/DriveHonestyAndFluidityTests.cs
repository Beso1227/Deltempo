using System;
using System.IO;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// The three surfaces must show measured facts and must not block the UI thread while
/// producing them. These are source-level guards for the WPF shipped shell.
/// </summary>
public class DriveHonestyAndFluidityTests
{
    [Fact]
    public void DriveTelemetry_DoesNotFabricateSizes()
    {
        string service = Read("src", "Deltempo.Core", "Services", "DriveTelemetryService.cs");
        Assert.DoesNotContain("500L * 1024", service);
        Assert.Contains("MeasurementSucceeded = false", service);

        string tray = Read("src", "Deltempo.Core", "Services", "TrayService.cs");
        Assert.Contains("if (!telemetry.MeasurementSucceeded) return;", tray);
    }

    [Fact]
    public void DriveHealthRow_ReportsWindowsVerdictNotDerivedScoreAsStatus()
    {
        string code = Read("src", "Deltempo.App.Wpf", "Views", "Modals", "DrivesModal.xaml.cs");
        Assert.Contains("drive.HealthStatus,", code);
        Assert.Contains("Health score {drive.HealthScore.Value}% (derived)", code);
    }

    [Fact]
    public void LongOperations_DoNotMarshalEveryLineSynchronously()
    {
        string repair = Read("src", "Deltempo.App.Wpf", "Views", "Modals", "SystemRepairModal.xaml.cs");
        Assert.Contains("ConcurrentQueue<string>", repair);
        Assert.Contains("Dispatcher.BeginInvoke", repair);

        string clean = Read("src", "Deltempo.App.Wpf", "MainWindow.Cleaning.cs");
        Assert.Contains("logAction: (msg, lvl) => AddLog(msg, lvl)", clean);
    }

    [Fact]
    public void ForceDeleteList_IsVirtualizedAndUsesPlainLabels()
    {
        string xaml = Read("src", "Deltempo.App.Wpf", "Views", "Modals", "ForceDeleteModal.xaml");
        Assert.Contains("VirtualizingStackPanel", xaml);
        Assert.Contains("Content=\"Delete permanently\"", xaml);
        Assert.Contains("Content=\"Close apps using the file\"", xaml);

        string shell = Read("src", "Deltempo.App.Wpf", "MainWindow.xaml.cs");
        Assert.Contains("DriveHealthService.GetAllDriveHealth()", shell.Replace("Task.Run", string.Empty));
    }

    private static string Read(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "deltempo.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(new[] { dir!.FullName }.Concat(parts).ToArray()));
    }
}
