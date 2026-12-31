using System;
using System.IO;
using System.Runtime.CompilerServices;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Redirects SettingsService to a per-process temp file before any test runs, so the
/// suite never reads or mutates the developer's real %LOCALAPPDATA%\Deltempo\settings.json.
/// </summary>
internal static class TestSettingsBootstrap
{
    private static readonly string TempDirectory = Path.Combine(
        Path.GetTempPath(),
        "Deltempo_TestSettings_" + Guid.NewGuid().ToString("N"));

    internal static string SettingsFilePath => Path.Combine(TempDirectory, "settings.json");

    [ModuleInitializer]
    internal static void Initialize()
    {
        Directory.CreateDirectory(TempDirectory);
        SettingsService.InitializeForTests(SettingsFilePath);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => TryDeleteTempDirectory();
    }

    private static void TryDeleteTempDirectory()
    {
        try
        {
            if (Directory.Exists(TempDirectory))
            {
                Directory.Delete(TempDirectory, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup; the directory lives under %TEMP%.
        }
    }
}

public class SettingsServiceIsolationTests
{
    [Fact]
    public void TestProcess_SettingsStoreUsesTempFileOutsideProductionPath()
    {
        string productionPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Deltempo",
            "settings.json");
        string active = SettingsService.ActiveSettingsFilePath;

        Assert.Equal(
            Path.GetFullPath(TestSettingsBootstrap.SettingsFilePath),
            Path.GetFullPath(active));
        Assert.NotEqual(Path.GetFullPath(productionPath), Path.GetFullPath(active));
        Assert.StartsWith(
            Path.GetFullPath(Path.GetTempPath()),
            Path.GetFullPath(active),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TestProcess_SettingsRoundTripWritesOnlyTempFile()
    {
        bool original = SettingsService.Current.AiCleanConsentGranted;

        try
        {
            SettingsService.Update(s => s.AiCleanConsentGranted = true);
            Assert.True(File.Exists(SettingsService.ActiveSettingsFilePath));

            SettingsService.Current.AiCleanConsentGranted = false;
            SettingsService.LoadSettings();
            Assert.True(SettingsService.Current.AiCleanConsentGranted);
        }
        finally
        {
            SettingsService.Update(s => s.AiCleanConsentGranted = original);
        }
    }
}
