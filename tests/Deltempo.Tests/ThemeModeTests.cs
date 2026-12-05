using System;
using System.IO;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class ThemeModeTests
{
    [Fact]
    public void Defaults_ToDarkMode()
    {
        var settings = new AppSettings();

        Assert.Equal(AppThemeMode.Dark, settings.ThemeMode);
        Assert.True(settings.IsDarkMode);
    }

    [Theory]
    [InlineData(AppThemeMode.Dark, true)]
    [InlineData(AppThemeMode.Light, false)]
    public void ExplicitModes_ResolveWithoutReadingTheSystem(AppThemeMode mode, bool expected)
    {
        Assert.Equal(expected, ThemeService.IsDarkForMode(mode));
    }

    [Fact]
    public void WpfExposesTheThreeWayThemeSetting()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "deltempo.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        string root = dir!.FullName;

        string wpf = File.ReadAllText(Path.Combine(root, "src", "Deltempo.App.Wpf", "MainWindow.xaml"));

        Assert.Contains("SettingsThemeModeComboBox", wpf);
        Assert.Contains("Follow system", wpf);
    }
}
