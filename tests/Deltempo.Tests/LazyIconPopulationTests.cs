using System.IO;
using WinTempCleaner.Models;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Pins the background icon fill: enumeration no longer extracts icons inline;
/// PopulateAppIcons (the synchronous core of the background pass) fills them in
/// parallel and leaves unresolvable items icon-less without throwing.
/// </summary>
public class LazyIconPopulationTests
{
    [Fact]
    public void PopulateAppIcons_FillsRealIconAndToleratesMissingPaths()
    {
        string notepad = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            @"System32\notepad.exe");
        var real = new InstalledAppItem
        {
            DisplayName = "Notepad",
            DisplayIcon = notepad + ",0",
        };
        var missing = new InstalledAppItem
        {
            DisplayName = "NoSuchApp",
            DisplayIcon = @"C:\definitely\not\here\app.exe,0",
            InstallLocation = @"C:\definitely\not\here",
        };

        InstalledAppService.PopulateAppIcons(new[] { real, missing });

        Assert.True(real.HasAppIcon);
        Assert.False(missing.HasAppIcon);
    }

    [Fact]
    public void GetInstalledApps_ReturnsItemsWithoutWaitingForIcons()
    {
        var apps = InstalledAppService.GetInstalledApps();

        Assert.NotEmpty(apps);
        Assert.All(apps, a => Assert.False(string.IsNullOrWhiteSpace(a.DisplayName)));
    }
}
